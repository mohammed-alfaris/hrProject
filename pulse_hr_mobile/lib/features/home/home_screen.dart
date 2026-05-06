import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/num_text.dart';
import '../auth/auth_provider.dart';
import '../attendance/attendance_repository.dart';
import '../attendance/qr_scan_screen.dart';
import '../employees/employee_repository.dart';
import '../leaves/leaves_repository.dart';

final homeMeProvider = FutureProvider<Map<String, dynamic>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(employeeRepoProvider).me();
});
final homeBalanceProvider = FutureProvider.family<List<Map<String, dynamic>>, int>((ref, year) {
  ref.watch(sessionProvider);
  return ref.watch(leavesRepoProvider).myBalance(year: year);
});
final homeTodayAttProvider = FutureProvider<Map<String, dynamic>?>((ref) async {
  ref.watch(sessionProvider);
  final today = DateFormat('yyyy-MM-dd').format(DateTime.now());
  final list = await ref.watch(attendanceRepoProvider).myRecords(from: today, to: today);
  if (list.isEmpty) return null;
  // Multi-segment: pick the LATEST segment by checkInAt. The card asks Check In if it's
  // closed (and you can start a new segment) or Check Out if it's still open.
  list.sort((a, b) => (b['checkInAt'] ?? '').toString().compareTo((a['checkInAt'] ?? '').toString()));
  return list.first;
});

class HomeScreen extends ConsumerWidget {
  const HomeScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = L(ref.watch(localeProvider));
    final me = ref.watch(homeMeProvider);
    final today = ref.watch(homeTodayAttProvider);
    final balance = ref.watch(homeBalanceProvider(DateTime.now().year));

    return SingleChildScrollView(
      padding: const EdgeInsets.fromLTRB(20, 20, 20, 20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          // Header — greeting + avatar
          Row(
            children: [
              Expanded(
                child: me.when(
                  data: (u) {
                    final first = (u['firstNameEn'] ?? '').toString().split(' ').first;
                    final firstAr = (u['firstNameAr'] ?? '').toString();
                    final name = l.isAr ? firstAr : first;
                    return Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(l.greeting(name), style: Theme.of(context).textTheme.headlineMedium),
                        const SizedBox(height: 2),
                        Text(_today(l), style: const TextStyle(color: T.ink500)),
                      ],
                    );
                  },
                  loading: () => const SizedBox(height: 40),
                  error: (_, __) => Text(l.greeting('—'), style: Theme.of(context).textTheme.headlineMedium),
                ),
              ),
              CircleAvatar(
                backgroundColor: T.pulseBlue,
                radius: 22,
                child: me.when(
                  data: (u) => Text(_initial(u, l.isAr), style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700)),
                  loading: () => const SizedBox.shrink(),
                  error: (_, __) => const Text('U'),
                ),
              ),
            ],
          ),
          const SizedBox(height: 20),

          // Check-in card
          _CheckInCard(today: today.value, l: l, onChanged: () {
            ref.invalidate(homeTodayAttProvider);
          }),

          const SizedBox(height: 16),

          // Balances
          balance.when(
            data: (bs) {
              final annual = bs.firstWhere((b) => b['leaveType']['code'] == 'ANNUAL', orElse: () => <String, dynamic>{});
              final sick = bs.firstWhere((b) => b['leaveType']['code'] == 'SICK', orElse: () => <String, dynamic>{});
              return Row(
                children: [
                  Expanded(child: _BalanceTile(label: l.annualLeave, used: (annual['usedDays'] ?? 0).toDouble(), entitled: (annual['entitledDays'] ?? 0).toDouble(), color: T.pulseBlue, l: l)),
                  const SizedBox(width: 12),
                  Expanded(child: _BalanceTile(label: l.sickLeave, used: (sick['usedDays'] ?? 0).toDouble(), entitled: (sick['entitledDays'] ?? 0).toDouble(), color: T.pulseOrange, l: l)),
                ],
              );
            },
            loading: () => const SizedBox(height: 100, child: Center(child: CircularProgressIndicator())),
            error: (_, __) => const SizedBox.shrink(),
          ),
        ],
      ),
    );
  }

  String _today(L l) {
    final f = DateFormat(l.isAr ? 'EEEE، d MMMM yyyy' : 'EEEE, d MMMM yyyy', l.code);
    return f.format(DateTime.now());
  }

  String _initial(Map<String, dynamic> u, bool isAr) {
    final n = (isAr ? u['firstNameAr'] : u['firstNameEn']) as String?;
    if (n == null || n.isEmpty) return 'U';
    return n[0];
  }
}

class _CheckInCard extends ConsumerStatefulWidget {
  final Map<String, dynamic>? today;
  final L l;
  final VoidCallback onChanged;
  const _CheckInCard({required this.today, required this.l, required this.onChanged});

  @override
  ConsumerState<_CheckInCard> createState() => _CheckInCardState();
}

class _CheckInCardState extends ConsumerState<_CheckInCard> {
  /// Open the QR scan screen. Server returns one of six action verbs (Phase 15)
  /// — checkIn, checkOut, leaveOut, leaveReturn, checkInAndLeaveReturn,
  /// checkOutAndLeaveOut — and we surface a context-appropriate snackbar.
  Future<void> _scanQr() async {
    final res = await Navigator.of(context).push<Map<String, dynamic>?>(
      MaterialPageRoute(builder: (_) => const QrScanScreen()),
    );
    if (!mounted || res == null) return;

    widget.onChanged();

    final l = widget.l;
    final action = (res['action'] as String?) ?? 'checkIn';
    final record = (res['record'] as Map?)?.cast<String, dynamic>();
    final leave = (res['leave'] as Map?)?.cast<String, dynamic>();

    String? toast;
    switch (action) {
      case 'checkIn':
        final iso = record?['checkInAt'] as String?;
        if (iso != null) toast = l.checkedInAt(_fmt(iso));
        break;
      case 'checkOut':
        final iso = record?['checkOutAt'] as String?;
        if (iso != null) toast = l.checkedOutAt(_fmt(iso));
        break;
      case 'leaveOut':
        final endIso = leave?['endTime'] as String?;
        toast = l.isAr
            ? 'بدأت المغادرة — عُد قبل ${endIso ?? ''}'
            : 'Leave started — return by ${endIso ?? ''}';
        break;
      case 'leaveReturn':
        toast = l.isAr ? 'أهلاً بعودتك' : 'Welcome back';
        break;
      case 'checkInAndLeaveReturn':
        final iso = record?['checkInAt'] as String?;
        toast = l.isAr
            ? 'تم تسجيل الحضور${iso != null ? ' ${_fmt(iso)}' : ''} وانتهت المغادرة الصباحية'
            : 'Checked in${iso != null ? ' at ${_fmt(iso)}' : ''} (morning leave ended)';
        break;
      case 'checkOutAndLeaveOut':
        final iso = record?['checkOutAt'] as String?;
        toast = l.isAr
            ? 'تم تسجيل الانصراف${iso != null ? ' ${_fmt(iso)}' : ''} وبدأت المغادرة'
            : 'Checked out${iso != null ? ' at ${_fmt(iso)}' : ''} (afternoon leave started)';
        break;
    }
    if (toast != null) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(toast)));
    }

    final ext = res['extension'];
    if (ext is Map && mounted) {
      await showExtensionDialog(context, ref, ext.cast<String, dynamic>());
    }
  }

  @override
  Widget build(BuildContext context) {
    final l = widget.l;
    final today = widget.today;
    final hasIn = today?['checkInAt'] != null;
    final hasOut = today?['checkOutAt'] != null;

    // Multi-segment: latest segment closed (hasOut) → allow a NEW check-in.
    // Latest segment open (hasIn, no out) → next action is check-out.
    final isOpen = hasIn && !hasOut;
    String headline;
    String? subline;
    if (isOpen) {
      headline = l.tapToCheckOut;
      subline = l.checkedInAt(_fmt(today!['checkInAt']));
    } else if (hasOut) {
      headline = l.tapToCheckIn;
      subline = l.checkedOutAt(_fmt(today!['checkOutAt']));
    } else {
      headline = l.tapToCheckIn;
      subline = null;
    }

    return Container(
      decoration: BoxDecoration(
        gradient: const LinearGradient(begin: Alignment.topLeft, end: Alignment.bottomRight, colors: [T.pulseBlue, T.pulseBlueDeep]),
        borderRadius: BorderRadius.circular(T.rCard),
        boxShadow: T.sh3,
      ),
      padding: const EdgeInsets.fromLTRB(20, 22, 20, 20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Container(
                width: 40, height: 40,
                decoration: BoxDecoration(color: Colors.white.withValues(alpha: 0.18), borderRadius: BorderRadius.circular(12)),
                child: const Icon(Icons.access_time, color: Colors.white),
              ),
              const SizedBox(width: 12),
              Expanded(child: Text(headline, style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: 18))),
            ],
          ),
          if (subline != null) ...[
            const SizedBox(height: 6),
            Text(subline, style: const TextStyle(color: Colors.white70, fontSize: 13)),
          ],
          const SizedBox(height: 18),

          // Sole check-in/out path — opens the QR scanner. The kiosk QR + the
          // employee's GPS together prove physical presence; both are validated
          // server-side before a segment is opened/closed.
          SizedBox(
            width: double.infinity,
            child: ElevatedButton.icon(
              onPressed: _scanQr,
              icon: const Icon(Icons.qr_code_scanner),
              label: Text(isOpen ? l.tapToCheckOut : l.tapToCheckIn),
              style: ElevatedButton.styleFrom(
                backgroundColor: T.pulseOrange,
                foregroundColor: Colors.white,
                shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(T.rBtn)),
                padding: const EdgeInsets.symmetric(vertical: 14),
              ),
            ),
          ),
        ],
      ),
    );
  }

  String _fmt(String iso) {
    final d = DateTime.parse(iso).toLocal();
    return DateFormat('HH:mm').format(d);
  }
}

class _BalanceTile extends StatelessWidget {
  final String label;
  final double used;
  final double entitled;
  final Color color;
  final L l;
  const _BalanceTile({required this.label, required this.used, required this.entitled, required this.color, required this.l});

  @override
  Widget build(BuildContext context) {
    final remaining = (entitled - used).clamp(0, entitled);
    final pct = entitled == 0 ? 0.0 : (used / entitled).clamp(0.0, 1.0);
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: T.paper,
        borderRadius: BorderRadius.circular(T.rCard),
        boxShadow: T.sh1,
        border: Border.all(color: T.ink100),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(label, style: const TextStyle(color: T.ink700, fontWeight: FontWeight.w600, fontSize: 13)),
          const SizedBox(height: 8),
          NumText('${_fmt(remaining as double)}', style: TextStyle(color: color, fontWeight: FontWeight.w800, fontSize: 24)),
          Text(l.remaining, style: const TextStyle(color: T.ink500, fontSize: 12)),
          const SizedBox(height: 8),
          ClipRRect(
            borderRadius: BorderRadius.circular(999),
            child: LinearProgressIndicator(value: pct, backgroundColor: T.ink100, color: color, minHeight: 6),
          ),
          const SizedBox(height: 4),
          NumText('${_fmt(used)} / ${_fmt(entitled)} ${l.days(0).split(' ').last}', style: const TextStyle(color: T.ink500, fontSize: 11)),
        ],
      ),
    );
  }

  String _fmt(double n) {
    final s = n.toStringAsFixed(2);
    if (s.endsWith('.00')) return s.substring(0, s.length - 3);
    if (s.endsWith('0')) return s.substring(0, s.length - 1);
    return s;
  }
}
