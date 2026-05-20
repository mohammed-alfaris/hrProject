import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/error_view.dart';
import '../../shared/widgets/num_text.dart';
import '../../shared/widgets/status_pill.dart';
import '../auth/auth_provider.dart';
import '../early_leaves/early_leave_repository.dart';
import '../early_leaves/early_leave_request_sheet.dart';
import '../early_leaves/early_leave_review_sheet.dart';
import 'leaves_repository.dart';
import 'leave_request_sheet.dart';
import 'leave_review_sheet.dart';

final myBalanceProvider = FutureProvider.family<List<Map<String, dynamic>>, int>((ref, year) {
  ref.watch(sessionProvider);
  return ref.watch(leavesRepoProvider).myBalance(year: year);
});
final myRequestsProvider = FutureProvider<List<Map<String, dynamic>>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(leavesRepoProvider).myRequests();
});

class LeavesScreen extends ConsumerStatefulWidget {
  const LeavesScreen({super.key});
  @override
  ConsumerState<LeavesScreen> createState() => _LeavesScreenState();
}

class _LeavesScreenState extends ConsumerState<LeavesScreen> {
  String _segment = 'leaves';   // 'leaves' | 'early'

  @override
  Widget build(BuildContext context) {
    final l = L(ref.watch(localeProvider));
    final year = DateTime.now().year;
    return Scaffold(
      backgroundColor: T.canvas,
      body: SafeArea(
        bottom: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(20, 16, 20, 0),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(l.leavesTitle, style: Theme.of(context).textTheme.headlineMedium),
              const SizedBox(height: 14),
              _Segments(value: _segment, options: [
                ('leaves', l.earlyLeaveTabLeaves),
                ('early', l.earlyLeaveTabEarly),
              ], onChanged: (v) => setState(() => _segment = v)),
              const SizedBox(height: 14),
              Expanded(child: _segment == 'leaves'
                  ? _LeavesPane(year: year, l: l)
                  : _EarlyLeavesPane(l: l)),
            ],
          ),
        ),
      ),
      floatingActionButton: _segment == 'leaves'
          ? FloatingActionButton.extended(
              onPressed: () async {
                await showModalBottomSheet(context: context, isScrollControlled: true, builder: (_) => const LeaveRequestSheet());
                ref.invalidate(myBalanceProvider(year));
                ref.invalidate(myRequestsProvider);
              },
              backgroundColor: T.pulseBlue, foregroundColor: Colors.white,
              icon: const Icon(Icons.add), label: Text(l.requestLeave),
            )
          : FloatingActionButton.extended(
              onPressed: () async {
                final ok = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, builder: (_) => const EarlyLeaveRequestSheet());
                if (ok == true) {
                  ref.invalidate(earlyLeaveMineProvider);
                  ref.invalidate(myBalanceProvider(year));
                }
              },
              backgroundColor: T.pulseOrange, foregroundColor: Colors.white,
              icon: const Icon(Icons.timer_outlined), label: Text(l.earlyLeaveSubmit),
            ),
    );
  }
}

class _Segments extends StatelessWidget {
  final String value;
  final List<(String, String)> options;
  final void Function(String) onChanged;
  const _Segments({required this.value, required this.options, required this.onChanged});

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Container(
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
                child: Text(o.$2, style: TextStyle(color: active ? T.ink900 : T.ink500, fontWeight: FontWeight.w700, fontSize: 13)),
              ),
            );
          }).toList(),
        ),
      ),
    );
  }
}

class _LeavesPane extends ConsumerWidget {
  final int year;
  final L l;
  const _LeavesPane({required this.year, required this.l});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final balance = ref.watch(myBalanceProvider(year));
    final requests = ref.watch(myRequestsProvider);
    final allRequests = ref.watch(allLeaveRequestsProvider);
    final auth = ref.watch(authProvider);
    final myEmployeeId = auth.user?['employeeId'] as String?;
    final role = auth.user?['role'] as String?;
    final isHr = role == 'SuperAdmin' || role == 'HRAdmin';
    final pendingForMe = (allRequests.valueOrNull ?? []).where((r) {
      final s = r['status'];
      if (s == 'PendingManager') return myEmployeeId != null && r['managerId'] == myEmployeeId;
      if (s == 'PendingHr' || s == 'Pending') return isHr;
      return false;
    }).toList();
    return RefreshIndicator(
      onRefresh: () async {
        ref.invalidate(myBalanceProvider(year));
        ref.invalidate(myRequestsProvider);
        ref.invalidate(allLeaveRequestsProvider);
      },
      child: ListView(
        padding: const EdgeInsets.only(bottom: 100),
        children: [
          // Manager/HR inbox — only renders when there are requests this user can act on.
          if (pendingForMe.isNotEmpty) ...[
            Padding(
              padding: const EdgeInsets.fromLTRB(4, 4, 4, 8),
              child: Row(children: [
                Container(width: 22, height: 22, decoration: const BoxDecoration(color: T.pulseOrange, shape: BoxShape.circle), alignment: Alignment.center, child: Text('${pendingForMe.length}', style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w800, fontSize: 12))),
                const SizedBox(width: 8),
                Text(l.earlyLeaveAwaiting, style: const TextStyle(fontWeight: FontWeight.w800, color: T.ink900)),
              ]),
            ),
            Container(
              decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
              child: Column(children: [
                for (var i = 0; i < pendingForMe.length; i++) ...[
                  _ApprovalRow(req: pendingForMe[i], l: l, year: year),
                  if (i < pendingForMe.length - 1) const Divider(height: 1, color: T.ink100),
                ],
              ]),
            ),
            const SizedBox(height: 18),
          ],
          balance.when(
            data: (bs) {
              final annual = bs.firstWhere((b) => b['leaveType']['code'] == 'ANNUAL', orElse: () => <String, dynamic>{});
              final sick = bs.firstWhere((b) => b['leaveType']['code'] == 'SICK', orElse: () => <String, dynamic>{});
              return Column(children: [
                _GaugeCard(label: l.annualLeave, used: (annual['usedDays'] ?? 0).toDouble(), entitled: (annual['entitledDays'] ?? 0).toDouble(), color: T.pulseBlue, l: l),
                const SizedBox(height: 12),
                _GaugeCard(label: l.sickLeave, used: (sick['usedDays'] ?? 0).toDouble(), entitled: (sick['entitledDays'] ?? 0).toDouble(), color: T.pulseOrange, l: l),
              ]);
            },
            loading: () => const SizedBox(height: 200, child: Center(child: CircularProgressIndicator())),
            error: (e, _) => ErrorView(
              error: e,
              compact: true,
              onRetry: () => ref.invalidate(myBalanceProvider(year)),
            ),
          ),
          const SizedBox(height: 18),
          requests.when(
            data: (rs) {
              if (rs.isEmpty) return const SizedBox.shrink();
              return Container(
                decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
                child: Column(
                  children: [
                    for (var i = 0; i < rs.length; i++) ...[
                      _RequestRow(req: rs[i], l: l),
                      if (i < rs.length - 1) const Divider(height: 1, color: T.ink100),
                    ],
                  ],
                ),
              );
            },
            loading: () => const Padding(padding: EdgeInsets.all(20), child: CircularProgressIndicator()),
            error: (e, _) => ErrorView(
              error: e,
              compact: true,
              onRetry: () => ref.invalidate(myRequestsProvider),
            ),
          ),
        ],
      ),
    );
  }
}

class _EarlyLeavesPane extends ConsumerWidget {
  final L l;
  const _EarlyLeavesPane({required this.l});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final mine = ref.watch(earlyLeaveMineProvider);
    final pending = ref.watch(earlyLeavePendingProvider);
    return RefreshIndicator(
      onRefresh: () async {
        ref.invalidate(earlyLeaveMineProvider);
        ref.invalidate(earlyLeavePendingProvider);
      },
      child: ListView(
        padding: const EdgeInsets.only(bottom: 100),
        children: [
          // Approver inbox
          pending.when(
            data: (ps) {
              if (ps.isEmpty) return const SizedBox.shrink();
              return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Padding(
                  padding: const EdgeInsets.fromLTRB(4, 4, 4, 8),
                  child: Row(children: [
                    Container(width: 22, height: 22, decoration: const BoxDecoration(color: T.pulseOrange, shape: BoxShape.circle), alignment: Alignment.center, child: Text('${ps.length}', style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w800, fontSize: 12))),
                    const SizedBox(width: 8),
                    Text(l.earlyLeaveAwaiting, style: const TextStyle(fontWeight: FontWeight.w800, color: T.ink900)),
                  ]),
                ),
                Container(
                  decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
                  child: Column(children: [
                    for (var i = 0; i < ps.length; i++) ...[
                      _EarlyRow(req: ps[i], l: l, isApproverView: true),
                      if (i < ps.length - 1) const Divider(height: 1, color: T.ink100),
                    ],
                  ]),
                ),
                const SizedBox(height: 18),
              ]);
            },
            loading: () => const SizedBox.shrink(),
            error: (_, __) => const SizedBox.shrink(),
          ),

          // Own requests
          Padding(
            padding: const EdgeInsets.fromLTRB(4, 4, 4, 8),
            child: Text(l.earlyLeaveMine, style: const TextStyle(fontWeight: FontWeight.w800, color: T.ink900)),
          ),
          mine.when(
            data: (rs) {
              if (rs.isEmpty) return Padding(
                padding: const EdgeInsets.symmetric(vertical: 30),
                child: Center(child: Text(l.earlyLeaveNoRequests, style: const TextStyle(color: T.ink500))),
              );
              return Container(
                decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
                child: Column(children: [
                  for (var i = 0; i < rs.length; i++) ...[
                    _EarlyRow(req: rs[i], l: l, isApproverView: false),
                    if (i < rs.length - 1) const Divider(height: 1, color: T.ink100),
                  ],
                ]),
              );
            },
            loading: () => const Padding(padding: EdgeInsets.all(20), child: Center(child: CircularProgressIndicator())),
            error: (e, _) => ErrorView(
              error: e,
              compact: true,
              onRetry: () => ref.invalidate(earlyLeaveMineProvider),
            ),
          ),
        ],
      ),
    );
  }
}

/// Popup showing the rejection reason for a rejected leave/مغادرة. If no note
/// is set the dialog still appears but says "no reason given" — better than a
/// dead tap. Matches the Phase 17 centered-alert visual style.
Future<void> _showRejectionDialog(BuildContext context, L l, Map<String, dynamic> req) {
  final note = (req['rejectionNote'] as String?)?.trim();
  final hasNote = note != null && note.isNotEmpty;
  final body = hasNote
      ? note
      : (l.isAr ? 'لم يتم تقديم سبب الرفض.' : 'No reason was given.');
  return showDialog<void>(
    context: context,
    builder: (ctx) => AlertDialog(
      title: Text(
        l.isAr ? 'سبب الرفض' : 'Rejection reason',
        style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w700),
        textAlign: TextAlign.center,
      ),
      content: Text(
        body,
        style: const TextStyle(fontSize: 17, height: 1.45),
        textAlign: TextAlign.center,
      ),
      actionsAlignment: MainAxisAlignment.center,
      actionsPadding: const EdgeInsets.only(bottom: 16),
      actions: [
        TextButton(
          style: TextButton.styleFrom(
            padding: const EdgeInsets.symmetric(horizontal: 36, vertical: 10),
            textStyle: const TextStyle(fontSize: 16, fontWeight: FontWeight.w600),
          ),
          onPressed: () => Navigator.of(ctx).pop(),
          child: Text(l.isAr ? 'حسناً' : 'OK'),
        ),
      ],
    ),
  );
}

class _EarlyRow extends ConsumerWidget {
  final Map<String, dynamic> req;
  final L l;
  final bool isApproverView;
  const _EarlyRow({required this.req, required this.l, required this.isApproverView});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final status = req['status'] as String;
    PillKind kind;
    String text;
    switch (status) {
      case 'Approved':       kind = PillKind.present; text = l.earlyLeaveStatusApproved; break;
      case 'Rejected':       kind = PillKind.exceeded; text = l.earlyLeaveStatusRejected; break;
      case 'Cancelled':      kind = PillKind.absent; text = l.earlyLeaveStatusCancelled; break;
      case 'PendingHr':      kind = PillKind.late; text = l.earlyLeaveStatusPendingHr; break;
      default:               kind = PillKind.withinGrace; text = l.earlyLeaveStatusPendingManager;
    }
    final name = (l.isAr ? req['employeeName'] : req['employeeNameEn']) as String? ?? '';
    // Requester view + Rejected row → tap shows the rejection reason popup.
    // Approver view → tap opens the review sheet (existing behaviour).
    final isRejected = status == 'Rejected';
    return InkWell(
      onTap: isApproverView
          ? () async {
              final ok = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, builder: (_) => EarlyLeaveReviewSheet(request: req));
              if (ok == true) {
                ref.invalidate(earlyLeaveMineProvider);
                ref.invalidate(earlyLeavePendingProvider);
                ref.invalidate(myBalanceProvider(DateTime.now().year));
              }
            }
          : isRejected
              ? () => _showRejectionDialog(context, l, req)
              : null,
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(
          children: [
            Container(
              width: 38, height: 38,
              decoration: BoxDecoration(color: T.pulseOrange50, borderRadius: BorderRadius.circular(10)),
              alignment: Alignment.center,
              child: const Icon(Icons.timer_outlined, color: T.pulseOrange, size: 18),
            ),
            const SizedBox(width: 12),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  if (isApproverView)
                    Text(name, style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900, fontSize: 14)),
                  NumText('${req['date']} · ${(req['startTime'] as String).substring(0, 5)} → ${(req['endTime'] as String).substring(0, 5)}',
                      style: const TextStyle(color: T.ink700, fontSize: 12.5)),
                  const SizedBox(height: 2),
                  NumText(l.minutes(req['minutes'] as int), style: const TextStyle(color: T.ink500, fontSize: 11.5)),
                ],
              ),
            ),
            StatusPill(kind: kind, text: text),
            if (isApproverView) ...[
              const SizedBox(width: 6),
              const Icon(Icons.chevron_right, color: T.ink300),
            ],
          ],
        ),
      ),
    );
  }
}

class _GaugeCard extends StatelessWidget {
  final String label;
  final double used, entitled;
  final Color color;
  final L l;
  const _GaugeCard({required this.label, required this.used, required this.entitled, required this.color, required this.l});

  @override
  Widget build(BuildContext context) {
    final remaining = (entitled - used).clamp(0, entitled).toDouble();
    final pct = entitled == 0 ? 0.0 : (used / entitled).clamp(0.0, 1.0);
    final remainingHours = (remaining * 8).round();
    return Container(
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
      child: Row(
        children: [
          SizedBox(
            width: 80, height: 80,
            child: Stack(alignment: Alignment.center, children: [
              SizedBox(width: 80, height: 80, child: CircularProgressIndicator(value: pct, strokeWidth: 8, color: color, backgroundColor: T.ink100)),
              NumText('${_fmt(remaining)}', style: TextStyle(fontWeight: FontWeight.w800, fontSize: 22, color: color)),
            ]),
          ),
          const SizedBox(width: 16),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(label, style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900, fontSize: 15)),
                const SizedBox(height: 6),
                Text('${l.remaining}: ${_fmt(remaining)} ${l.days(0).split(' ').last} (${remainingHours}h)', style: const TextStyle(color: T.ink500, fontSize: 12)),
                const SizedBox(height: 4),
                Text('${l.used}: ${_fmt(used)} / ${l.entitled}: ${_fmt(entitled)}', style: const TextStyle(color: T.ink400, fontSize: 11)),
              ],
            ),
          ),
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

class _RequestRow extends StatelessWidget {
  final Map<String, dynamic> req;
  final L l;
  const _RequestRow({required this.req, required this.l});

  @override
  Widget build(BuildContext context) {
    final status = req['status'] as String;
    final PillKind kind;
    final String text;
    switch (status) {
      case 'Approved':  kind = PillKind.present;  text = l.approved; break;
      case 'Rejected':  kind = PillKind.exceeded; text = l.rejected; break;
      case 'Cancelled': kind = PillKind.absent;   text = l.cancelled; break;
      default:          kind = PillKind.withinGrace; text = l.pending;
    }
    final type = req['leaveType']?['name'] ?? '';
    final start = req['startDate'] as String;
    final end = req['endDate'] as String;
    final isRejected = status == 'Rejected';
    final body = Padding(
      padding: const EdgeInsets.all(14),
      child: Row(
        children: [
          Container(
            width: 38, height: 38,
            decoration: BoxDecoration(color: T.pulseBlue50, borderRadius: BorderRadius.circular(10)),
            alignment: Alignment.center,
            child: const Icon(Icons.event_available, color: T.pulseBlue, size: 18),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(type, style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900, fontSize: 14)),
                const SizedBox(height: 2),
                NumText('$start → $end', style: const TextStyle(color: T.ink500, fontSize: 12)),
              ],
            ),
          ),
          Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
            StatusPill(kind: kind, text: text),
            const SizedBox(height: 4),
            NumText(l.days(req['daysRequested'] ?? 0), style: const TextStyle(color: T.ink400, fontSize: 11)),
          ]),
        ],
      ),
    );
    // Rejected rows are tappable so the user can see why.
    if (!isRejected) return body;
    return InkWell(
      onTap: () => _showRejectionDialog(context, l, req),
      child: body,
    );
  }
}

/// Approver inbox row — tap to open the approve/reject sheet.
class _ApprovalRow extends ConsumerWidget {
  final Map<String, dynamic> req;
  final L l;
  final int year;
  const _ApprovalRow({required this.req, required this.l, required this.year});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final status = req['status'] as String;
    final kind = status == 'PendingHr' ? PillKind.late : PillKind.withinGrace;
    final text = status == 'PendingHr' ? l.earlyLeaveStatusPendingHr : l.earlyLeaveStatusPendingManager;
    final type = req['leaveType']?['name'] as String? ?? '';
    final name = (req['employeeName'] as String?) ?? '';
    return InkWell(
      onTap: () async {
        final ok = await showModalBottomSheet<bool>(context: context, isScrollControlled: true, builder: (_) => LeaveReviewSheet(request: req));
        if (ok == true) {
          ref.invalidate(allLeaveRequestsProvider);
          ref.invalidate(myBalanceProvider(year));
          ref.invalidate(myRequestsProvider);
        }
      },
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(
          children: [
            Container(
              width: 38, height: 38,
              decoration: BoxDecoration(color: T.pulseBlue50, borderRadius: BorderRadius.circular(10)),
              alignment: Alignment.center,
              child: const Icon(Icons.event_available, color: T.pulseBlue, size: 18),
            ),
            const SizedBox(width: 12),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(name, style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900, fontSize: 14)),
                  const SizedBox(height: 2),
                  NumText('$type · ${req['startDate']} → ${req['endDate']}', style: const TextStyle(color: T.ink500, fontSize: 12)),
                ],
              ),
            ),
            Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
              StatusPill(kind: kind, text: text),
              const SizedBox(height: 4),
              NumText(l.days(req['daysRequested'] ?? 0), style: const TextStyle(color: T.ink400, fontSize: 11)),
            ]),
            const SizedBox(width: 6),
            const Icon(Icons.chevron_right, color: T.ink300),
          ],
        ),
      ),
    );
  }
}
