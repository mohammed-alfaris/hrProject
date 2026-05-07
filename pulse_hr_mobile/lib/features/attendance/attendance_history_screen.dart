import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/num_text.dart';
import '../../shared/widgets/status_pill.dart';
import '../auth/auth_provider.dart';
import 'attendance_repository.dart';

const int _DAILY_GRACE = 5;
const int _MIN_LATE_DAYS_RULE4 = 7;

class _Period { final String from, to; const _Period(this.from, this.to); }

_Period _monthRange(int year, int month) {
  final last = DateTime(year, month + 1, 0).day;
  String pad(int n) => n.toString().padLeft(2, '0');
  return _Period('$year-${pad(month)}-01', '$year-${pad(month)}-${pad(last)}');
}

_Period _yearRange(int year) => _Period('$year-01-01', '$year-12-31');

final attMonthRecords = FutureProvider.family<List<Map<String, dynamic>>, ({int year, int month})>(
  (ref, p) {
    ref.watch(sessionProvider);
    final r = _monthRange(p.year, p.month);
    return ref.watch(attendanceRepoProvider).myRecords(from: r.from, to: r.to);
  },
);

final attYearRecords = FutureProvider.family<List<Map<String, dynamic>>, int>(
  (ref, year) {
    ref.watch(sessionProvider);
    final r = _yearRange(year);
    return ref.watch(attendanceRepoProvider).myRecords(from: r.from, to: r.to);
  },
);

final attCredits = FutureProvider.family<List<Map<String, dynamic>>, int>(
  (ref, year) {
    ref.watch(sessionProvider);
    final r = _yearRange(year);
    return ref.watch(attendanceRepoProvider).myCredits(from: r.from, to: r.to);
  },
);

int _missing(Map<String, dynamic> r) {
  final l = (r['lateMinutes'] ?? 0) as int;
  final co = (r['checkOutLateMinutes'] ?? 0) as int;
  // Mid-day gap between segments — covered by AttendanceCredits when an
  // approved مغادرة exists, charged as missing minutes when it doesn't.
  final gap = (r['gapMinutes'] ?? 0) as int;
  return (l > 0 ? l : 0) + (co < 0 ? -co : 0) + gap;
}

int _effective(Map<String, dynamic> r, Map<String, int> creditsByDate) {
  final raw = _missing(r);
  final c = creditsByDate[r['date']] ?? 0;
  return (raw - c).clamp(0, raw);
}

/// Sum of inter-segment gaps for a single day. For consecutive sorted segments
/// (segN.checkOutAt → segN+1.checkInAt) every non-negative interval is added.
/// Trailing open segments contribute nothing — there's no checkOutAt to anchor
/// a gap from. Uses Duration.inMinutes which truncates toward zero — a 2:45
/// wall-clock delta floors to 2 min, matching the admin web's diffMinutes.
int _gapMinutesForDay(List<Map<String, dynamic>> sortedSegs) {
  if (sortedSegs.length <= 1) return 0;
  var total = 0;
  for (var i = 1; i < sortedSegs.length; i++) {
    final prevOut = sortedSegs[i - 1]['checkOutAt'] as String?;
    final currIn = sortedSegs[i]['checkInAt'] as String?;
    if (prevOut == null || currIn == null) continue;
    final mins = DateTime.parse(currIn).difference(DateTime.parse(prevOut)).inMinutes;
    if (mins > 0) total += mins;
  }
  return total;
}

/// Multi-segment: collapse N rows per (employee, date) into one synthetic row whose
/// lateMinutes comes from the FIRST check-in, checkOutLateMinutes from the LAST
/// closed check-out, and gapMinutes from the sum of inter-segment intervals. A
/// 1-segment day collapses to itself with gap=0.
List<Map<String, dynamic>> _collapseByDate(List<Map<String, dynamic>> rows) {
  final byDate = <String, List<Map<String, dynamic>>>{};
  for (final r in rows) {
    final d = r['date'] as String;
    byDate.putIfAbsent(d, () => []).add(r);
  }
  return byDate.entries.map((e) {
    final segs = [...e.value]..sort((a, b) =>
        ((a['checkInAt'] ?? '') as String).compareTo((b['checkInAt'] ?? '') as String));
    final firstWithIn = segs.firstWhere(
      (s) => s['checkInAt'] != null,
      orElse: () => segs.first,
    );
    // Use the LATEST segment (by checkInAt) — if it's open, the employee is currently
    // at work and no early-checkout penalty should apply yet.
    final lastSeg = segs.last;
    final isCurrentlyOpen = lastSeg['checkOutAt'] == null;
    return <String, dynamic>{
      'date': e.key,
      'checkInAt': firstWithIn['checkInAt'],
      'checkOutAt': isCurrentlyOpen ? null : lastSeg['checkOutAt'],
      // lateness only from the first segment of the day
      'lateMinutes': firstWithIn['lateMinutes'],
      // If still on the clock, don't penalize for "early checkout" yet.
      'checkOutLateMinutes': isCurrentlyOpen ? null : lastSeg['checkOutLateMinutes'],
      'gapMinutes': _gapMinutesForDay(segs),
      'segmentCount': segs.length,
    };
  }).toList();
}

class AttendanceHistoryScreen extends ConsumerStatefulWidget {
  const AttendanceHistoryScreen({super.key});

  @override
  ConsumerState<AttendanceHistoryScreen> createState() => _AttendanceHistoryScreenState();
}

class _AttendanceHistoryScreenState extends ConsumerState<AttendanceHistoryScreen> {
  String _gran = 'daily';
  late int _year;
  late int _month;

  @override
  void initState() {
    super.initState();
    final now = DateTime.now();
    _year = now.year;
    _month = now.month;
  }

  @override
  Widget build(BuildContext context) {
    final l = L(ref.watch(localeProvider));
    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 16, 20, 0),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(l.navAttendance, style: Theme.of(context).textTheme.headlineMedium),
          const SizedBox(height: 14),

          // Granularity pill
          _PillSegments(
            value: _gran,
            options: [('daily', l.daily), ('monthly', l.monthly)],
            onChanged: (v) => setState(() => _gran = v),
          ),
          const SizedBox(height: 12),

          // Filters
          Row(
            children: [
              if (_gran == 'daily')
                Expanded(child: _DropdownInt(
                  value: _month,
                  items: List.generate(12, (i) => i + 1),
                  display: (m) => DateFormat('MMMM', l.code).format(DateTime(2000, m)),
                  onChanged: (v) => setState(() => _month = v),
                )),
              if (_gran == 'daily') const SizedBox(width: 10),
              SizedBox(
                width: 110,
                child: _DropdownInt(
                  value: _year,
                  items: const [2024, 2025, 2026, 2027],
                  display: (y) => '$y',
                  onChanged: (v) => setState(() => _year = v),
                ),
              ),
            ],
          ),
          const SizedBox(height: 14),

          Expanded(child: _gran == 'daily' ? _DailyTable(year: _year, month: _month, l: l) : _MonthlyTable(year: _year, l: l)),
        ],
      ),
    );
  }
}

class _PillSegments extends StatelessWidget {
  final String value;
  final List<(String, String)> options;
  final void Function(String) onChanged;
  const _PillSegments({required this.value, required this.options, required this.onChanged});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(4),
      decoration: BoxDecoration(color: T.ink100, borderRadius: BorderRadius.circular(T.rPill)),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: options.map((o) {
          final active = o.$1 == value;
          return GestureDetector(
            onTap: () => onChanged(o.$1),
            child: Container(
              padding: const EdgeInsets.symmetric(horizontal: 18, vertical: 8),
              decoration: BoxDecoration(
                color: active ? T.paper : Colors.transparent,
                borderRadius: BorderRadius.circular(T.rPill),
                boxShadow: active ? T.sh1 : null,
              ),
              child: Text(o.$2, style: TextStyle(color: active ? T.ink900 : T.ink500, fontWeight: FontWeight.w600, fontSize: 13)),
            ),
          );
        }).toList(),
      ),
    );
  }
}

class _DropdownInt extends StatelessWidget {
  final int value;
  final List<int> items;
  final String Function(int) display;
  final void Function(int) onChanged;
  const _DropdownInt({required this.value, required this.items, required this.display, required this.onChanged});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12),
      decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rInput), border: Border.all(color: T.ink200)),
      child: DropdownButton<int>(
        value: value,
        isExpanded: true,
        underline: const SizedBox(),
        icon: const Icon(Icons.expand_more, size: 18),
        items: items.map((i) => DropdownMenuItem(value: i, child: Text(display(i)))).toList(),
        onChanged: (v) { if (v != null) onChanged(v); },
      ),
    );
  }
}

class _DailyTable extends ConsumerWidget {
  final int year, month;
  final L l;
  const _DailyTable({required this.year, required this.month, required this.l});

  Future<void> _refresh(WidgetRef ref) async {
    ref.invalidate(attMonthRecords((year: year, month: month)));
    ref.invalidate(attCredits(year));
    try {
      await Future.wait([
        ref.read(attMonthRecords((year: year, month: month)).future),
        ref.read(attCredits(year).future),
      ]);
    } catch (_) { /* AsyncValue surfaces the error inside .when */ }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final recs = ref.watch(attMonthRecords((year: year, month: month)));
    final credits = ref.watch(attCredits(year));
    return RefreshIndicator(
      onRefresh: () => _refresh(ref),
      child: recs.when(
      data: (rawRows) {
        if (rawRows.isEmpty) {
          // Empty list still needs an AlwaysScrollable so the swipe gesture works.
          return ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            children: [SizedBox(height: 300, child: _empty(l))],
          );
        }
        final cMap = <String, int>{};
        for (final c in credits.value ?? []) {
          cMap[c['date']] = (cMap[c['date']] ?? 0) + (c['minutes'] as int);
        }
        // Multi-segment: collapse N segments per day into one row before rendering.
        final rows = _collapseByDate(rawRows);
        rows.sort((a, b) => (b['date'] as String).compareTo(a['date'] as String));
        return ListView.separated(
          physics: const AlwaysScrollableScrollPhysics(),
          itemCount: rows.length,
          separatorBuilder: (_, __) => const SizedBox(height: 8),
          itemBuilder: (_, i) {
            final r = rows[i];
            final eff = _effective(r, cMap);
            final segs = (r['segmentCount'] as int?) ?? 1;
            final gap = (r['gapMinutes'] as int?) ?? 0;
            final missingCol = eff < _DAILY_GRACE ? T.stGreenFg : eff == _DAILY_GRACE ? T.stYellowFg : T.stRedFg;
            final pillKind = eff > _DAILY_GRACE ? PillKind.dailyLate : eff > 0 ? PillKind.withinGrace : PillKind.present;
            final pillText = eff > _DAILY_GRACE ? l.pillDailyLate : eff > 0 ? l.pillWithinGrace : l.pillPresent;
            return Container(
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
              child: Row(
                children: [
                  Container(
                    width: 44, height: 44,
                    decoration: BoxDecoration(color: T.ink50, borderRadius: BorderRadius.circular(10)),
                    alignment: Alignment.center,
                    child: NumText(_dayShort(r['date']), style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900)),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(children: [
                          NumText(_time(r['checkInAt']), style: const TextStyle(fontWeight: FontWeight.w600, color: T.ink900, fontSize: 14)),
                          const SizedBox(width: 6),
                          const Icon(Icons.arrow_forward, size: 12, color: T.ink400),
                          const SizedBox(width: 6),
                          NumText(_time(r['checkOutAt']), style: const TextStyle(fontWeight: FontWeight.w600, color: T.ink900, fontSize: 14)),
                          if (segs > 1) ...[
                            const SizedBox(width: 8),
                            Container(
                              padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
                              decoration: BoxDecoration(color: T.pulseBlue50, borderRadius: BorderRadius.circular(8)),
                              child: NumText('$segs', style: const TextStyle(color: T.pulseBlue, fontWeight: FontWeight.w700, fontSize: 11)),
                            ),
                          ],
                        ]),
                        const SizedBox(height: 4),
                        Row(children: [
                          NumText('$eff ${l.minutes(0).split(' ').last}', style: TextStyle(color: missingCol, fontWeight: FontWeight.w700, fontSize: 12.5)),
                          if (gap > 0) ...[
                            const SizedBox(width: 8),
                            // Inter-segment gap. The credit-aware effective missing on the
                            // left already reflects whatever the مغادرة covers; this badge
                            // just exposes the raw mid-day absence so the user sees WHY.
                            Container(
                              padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
                              decoration: BoxDecoration(color: T.stYellowBg, borderRadius: BorderRadius.circular(8)),
                              child: NumText('${l.attGap} $gap', style: const TextStyle(color: T.stYellowFg, fontWeight: FontWeight.w700, fontSize: 11)),
                            ),
                          ],
                        ]),
                      ],
                    ),
                  ),
                  StatusPill(kind: pillKind, text: pillText),
                ],
              ),
            );
          },
        );
      },
      loading: () => const Center(child: CircularProgressIndicator()),
      error: (e, _) => Center(child: Text('$e', style: const TextStyle(color: T.stRedFg))),
      ),
    );
  }

  Widget _empty(L l) => Center(
    child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
      const Icon(Icons.fingerprint, size: 56, color: T.ink300),
      const SizedBox(height: 8),
      Text(l.noRecords, style: const TextStyle(color: T.ink500)),
    ]),
  );

  String _dayShort(String iso) {
    final d = DateTime.parse(iso);
    return d.day.toString().padLeft(2, '0');
  }

  String _time(String? iso) {
    if (iso == null) return '—';
    return DateFormat('HH:mm').format(DateTime.parse(iso).toLocal());
  }
}

class _MonthlyTable extends ConsumerWidget {
  final int year;
  final L l;
  const _MonthlyTable({required this.year, required this.l});

  Future<void> _refresh(WidgetRef ref) async {
    ref.invalidate(attYearRecords(year));
    ref.invalidate(attCredits(year));
    try {
      await Future.wait([
        ref.read(attYearRecords(year).future),
        ref.read(attCredits(year).future),
      ]);
    } catch (_) { /* AsyncValue surfaces the error inside .when */ }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final recs = ref.watch(attYearRecords(year));
    final credits = ref.watch(attCredits(year));
    return RefreshIndicator(
      onRefresh: () => _refresh(ref),
      child: recs.when(
      data: (rawRows) {
        final cMap = <String, int>{};
        for (final c in credits.value ?? []) {
          cMap[c['date']] = (cMap[c['date']] ?? 0) + (c['minutes'] as int);
        }
        // Multi-segment: collapse N segments per date into one row before aggregating,
        // otherwise late minutes get counted per-segment instead of per-day.
        final rows = _collapseByDate(rawRows);
        // Aggregate per month
        final byMonth = List.generate(12, (_) => {'days': 0, 'missing': 0, 'lateDays': 0});
        for (final r in rows) {
          final m = int.parse((r['date'] as String).substring(5, 7)) - 1;
          final eff = _effective(r, cMap);
          byMonth[m]['days'] = (byMonth[m]['days'] as int) + 1;
          byMonth[m]['missing'] = (byMonth[m]['missing'] as int) + eff;
          if (eff > _DAILY_GRACE) byMonth[m]['lateDays'] = (byMonth[m]['lateDays'] as int) + 1;
        }
        return ListView.separated(
          physics: const AlwaysScrollableScrollPhysics(),
          itemCount: 12,
          separatorBuilder: (_, __) => const SizedBox(height: 8),
          itemBuilder: (_, i) {
            final agg = byMonth[i];
            final monthName = DateFormat('MMMM', l.code).format(DateTime(year, i + 1));
            final days = agg['days'] as int;
            if (days == 0) {
              return Container(
                padding: const EdgeInsets.all(14),
                decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
                child: Row(children: [
                  Expanded(child: Text(monthName, style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900))),
                  const Text('—', style: TextStyle(color: T.ink400)),
                ]),
              );
            }
            final missing = agg['missing'] as int;
            final lateDays = agg['lateDays'] as int;
            final workingDays = _workingDays(year, i + 1, 31);
            final cap = _DAILY_GRACE * workingDays;
            final lateOver = lateDays > _MIN_LATE_DAYS_RULE4 - 1;
            final excessOver = missing > cap;
            final kind = lateOver && excessOver ? PillKind.lateAndExceeded
                : excessOver ? PillKind.exceeded
                : lateOver ? PillKind.late
                : missing > 0 ? PillKind.withinGrace
                : PillKind.present;
            final kindText = lateOver && excessOver ? l.pillLateAndExceeded
                : excessOver ? l.pillExceeded
                : lateOver ? l.pillLate
                : missing > 0 ? l.pillWithinGrace
                : l.pillPresent;
            return Container(
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(children: [
                    Expanded(child: Text(monthName, style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900, fontSize: 15))),
                    StatusPill(kind: kind, text: kindText),
                  ]),
                  const SizedBox(height: 8),
                  Row(children: [
                    _Stat(label: l.daily, value: '$days'),
                    const SizedBox(width: 12),
                    _Stat(label: l.attMissing, value: l.minutes(missing), color: missing > 0 ? T.stRedFg : null),
                  ]),
                ],
              ),
            );
          },
        );
      },
      loading: () => const Center(child: CircularProgressIndicator()),
      error: (e, _) => Center(child: Text('$e', style: const TextStyle(color: T.stRedFg))),
      ),
    );
  }

  int _workingDays(int year, int month, int bitmask) {
    final last = DateTime(year, month + 1, 0).day;
    var n = 0;
    for (int i = 1; i <= last; i++) {
      final dow = DateTime(year, month, i).weekday % 7;  // Mon=1..Sun=7 → Sun=0,Mon=1...Sat=6
      if (bitmask & (1 << dow) != 0) n++;
    }
    return n;
  }
}

class _Stat extends StatelessWidget {
  final String label, value;
  final Color? color;
  const _Stat({required this.label, required this.value, this.color});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      decoration: BoxDecoration(color: T.ink50, borderRadius: BorderRadius.circular(8)),
      child: Row(mainAxisSize: MainAxisSize.min, children: [
        Text(label, style: const TextStyle(color: T.ink500, fontSize: 11)),
        const SizedBox(width: 6),
        NumText(value, style: TextStyle(color: color ?? T.ink900, fontWeight: FontWeight.w700, fontSize: 13)),
      ]),
    );
  }
}

