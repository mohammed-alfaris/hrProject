import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/num_text.dart';
import '../../shared/widgets/status_pill.dart';
import '../auth/auth_provider.dart';
import '../attendance/attendance_repository.dart';
import '../attendance/qr_scan_screen.dart';
import '../early_leaves/early_leave_repository.dart';
import '../employees/employee_repository.dart';
import '../leaves/leaves_repository.dart';
import '../notifications/notifications_repository.dart';

final homeMeProvider = FutureProvider<Map<String, dynamic>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(employeeRepoProvider).me();
});

/// Notification inbox for the home page. Returns every notification — read +
/// unread — so the panel can show recent context, with unread ones highlighted.
final homeNotificationsProvider = FutureProvider<List<Map<String, dynamic>>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(notificationsRepoProvider).list();
});
final homeBalanceProvider = FutureProvider.family<List<Map<String, dynamic>>, int>((ref, year) {
  ref.watch(sessionProvider);
  return ref.watch(leavesRepoProvider).myBalance(year: year);
});
/// Phase 15: today's state machine — replaces homeTodayAttProvider (multi-segment legacy).
/// Returns the server's authoritative state ('NotCheckedIn' / 'Working' / 'OnLeave' / 'Done')
/// plus the day's record + approved leaves (each with their scanState).
final homeTodayContextProvider = FutureProvider<Map<String, dynamic>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(attendanceRepoProvider).todayContext();
});

/// Home-screen summary of the current user's recent leave activity — last 5
/// annual + مغادرة rows combined, newest first. Each row carries a `kind`
/// of 'annual' or 'early' so the renderer can pick the right icon/label.
final homeMyLeavesProvider = FutureProvider<List<Map<String, dynamic>>>((ref) async {
  ref.watch(sessionProvider);
  final annual = await ref.watch(leavesRepoProvider).myRequests(pageSize: 20);
  final early = await ref.watch(earlyLeaveRepoProvider).mine();
  final out = <Map<String, dynamic>>[];
  for (final a in annual) {
    out.add({...a, '_kind': 'annual', '_sortKey': (a['startDate'] ?? a['createdAt'] ?? '') as String});
  }
  for (final e in early) {
    out.add({...e, '_kind': 'early', '_sortKey': (e['date'] ?? e['createdAt'] ?? '') as String});
  }
  out.sort((a, b) => (b['_sortKey'] as String).compareTo(a['_sortKey'] as String));
  return out.take(5).toList();
});

/// Home-screen "Pending your approval" inbox. Combines:
///   - مغادرات where the server says I'm the next approver (/early-leaves/pending-for-me)
///   - Annual leaves filtered client-side from /leaves/requests: status
///     PendingManager AND managerId == my employeeId, OR (PendingHr / Pending)
///     when the current role is HR/SuperAdmin.
/// Returns an empty list when the user is a plain employee with no inbox.
final homePendingApprovalsProvider = FutureProvider<List<Map<String, dynamic>>>((ref) async {
  ref.watch(sessionProvider);
  final auth = ref.watch(authProvider);
  final user = auth.user;
  if (user == null) return const [];
  final myEmpId = user['employeeId'] as String?;
  final role = (user['role'] as String?) ?? '';
  final isHr = role == 'SuperAdmin' || role == 'HRAdmin';
  final isManager = myEmpId != null; // anyone with an employee profile can be a manager

  final results = <Map<String, dynamic>>[];

  // Annual side — client-side filter of the visible list.
  if (isHr || isManager) {
    try {
      final all = await ref.watch(leavesRepoProvider).listAll();
      for (final r in all) {
        final st = r['status'] as String?;
        if (st == 'PendingManager' && myEmpId != null && r['managerId'] == myEmpId) {
          results.add({...r, '_kind': 'annual'});
        } else if ((st == 'PendingHr' || st == 'Pending') && isHr) {
          results.add({...r, '_kind': 'annual'});
        }
      }
    } catch (_) {/* ignore — home tolerates partial failure */}
  }

  // مغادرة side — the server already filters to "pending for me".
  try {
    final earlyPending = await ref.watch(earlyLeaveRepoProvider).pendingForMe();
    for (final r in earlyPending) {
      results.add({...r, '_kind': 'early'});
    }
  } catch (_) {/* ignore */}

  results.sort((a, b) {
    final ak = (a['_kind'] == 'early' ? a['date'] : a['startDate']) as String? ?? '';
    final bk = (b['_kind'] == 'early' ? b['date'] : b['startDate']) as String? ?? '';
    return bk.compareTo(ak);
  });
  return results;
});

class HomeScreen extends ConsumerWidget {
  const HomeScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = L(ref.watch(localeProvider));
    final me = ref.watch(homeMeProvider);
    final ctx = ref.watch(homeTodayContextProvider);
    final balance = ref.watch(homeBalanceProvider(DateTime.now().year));

    // Pull-to-refresh: re-fetch the three home providers. RefreshIndicator
    // requires a scrollable child whose physics let it report drag-down at the
    // top → AlwaysScrollable so the indicator works even when the column is
    // shorter than the viewport.
    return RefreshIndicator(
      onRefresh: () async {
        ref.invalidate(homeMeProvider);
        ref.invalidate(homeTodayContextProvider);
        ref.invalidate(homeBalanceProvider(DateTime.now().year));
        ref.invalidate(homeMyLeavesProvider);
        ref.invalidate(homePendingApprovalsProvider);
        ref.invalidate(homeNotificationsProvider);
        // Wait for the triggered fetches to settle before dismissing the spinner.
        // Errors are intentionally swallowed — the page's .when() blocks render
        // the error state when the AsyncValue resolves to error.
        try {
          await Future.wait([
            ref.read(homeMeProvider.future),
            ref.read(homeTodayContextProvider.future),
            ref.read(homeBalanceProvider(DateTime.now().year).future),
            ref.read(homeMyLeavesProvider.future),
            ref.read(homePendingApprovalsProvider.future),
            ref.read(homeNotificationsProvider.future),
          ]);
        } catch (_) { /* shown by .when error branch */ }
      },
      child: SingleChildScrollView(
      physics: const AlwaysScrollableScrollPhysics(),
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

          // Notifications inbox — at the top so HR/leave/payroll alerts are
          // visible as soon as the user opens the app. Hidden when empty.
          _NotificationsSection(l: l),

          // Check-in card — state machine driven by /attendance/me/today-context.
          ctx.when(
            data: (context) => _CheckInCard(context: context, l: l, onChanged: () {
              ref.invalidate(homeTodayContextProvider);
            }),
            loading: () => const SizedBox(height: 200, child: Center(child: CircularProgressIndicator())),
            error: (_, __) => const SizedBox.shrink(),
          ),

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

          const SizedBox(height: 16),
          // Pending-your-approval inbox — only renders when non-empty (manager/HR).
          _PendingApprovalsSection(l: l),

          const SizedBox(height: 16),
          // The user's own recent leaves + مغادرات — always shown if any exist.
          _MyLeavesSection(l: l),
        ],
      ),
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
  /// today-context payload from the server. Shape:
  ///   { state, record, leaves: [{ id, startTime, endTime, scanState, ... }], now }
  final Map<String, dynamic>? context;
  final L l;
  final VoidCallback onChanged;
  const _CheckInCard({required this.context, required this.l, required this.onChanged});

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

    // Phase 17: if the check-in cancelled (or shrunk) an annual leave that
    // covered today, surface a popup so the user can't miss it. One message
    // covers both cases — "المتبقي" reads correctly whether it's today only
    // or today + future days. Balance is invalidated so the refund shows.
    final annualCancel = res['annualLeaveCancelled'];
    if (annualCancel is Map && mounted) {
      ref.invalidate(homeBalanceProvider(DateTime.now().year));
      await showDialog<void>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(
            l.isAr ? 'تم إلغاء الإجازة' : 'Leave cancelled',
            style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w700),
            textAlign: TextAlign.center,
          ),
          content: Text(
            l.annualLeaveAutoCancelled,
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

    final ext = res['extension'];
    if (ext is Map && mounted) {
      await showExtensionDialog(context, ref, ext.cast<String, dynamic>());
    }
  }

  /// Cancel an Approved مغادرة that hasn't been scanned yet.
  Future<void> _cancelLeave(String id) async {
    final l = widget.l;
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text(l.isAr ? 'إلغاء المغادرة' : 'Cancel leave'),
        content: Text(l.isAr
            ? 'هل تريد إلغاء طلب المغادرة؟ سيتم إعادة الرصيد المخصوم.'
            : 'Cancel this مغادرة? The deducted balance will be refunded.'),
        actions: [
          TextButton(onPressed: () => Navigator.of(c).pop(false), child: Text(l.isAr ? 'تراجع' : 'Back')),
          ElevatedButton(onPressed: () => Navigator.of(c).pop(true), child: Text(l.isAr ? 'نعم' : 'Yes')),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    try {
      await ref.read(earlyLeaveRepoProvider).cancel(id);
      widget.onChanged();
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(l.isAr ? 'تم إلغاء المغادرة' : 'Leave cancelled'),
      ));
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(e.toString().replaceAll('Exception: ', '')),
      ));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l = widget.l;
    final ctx = widget.context;

    // Phase 15: server-driven state machine. Fall back to NotCheckedIn if context
    // hasn't loaded yet (first paint).
    final state = (ctx?['state'] as String?) ?? 'NotCheckedIn';
    final record = (ctx?['record'] as Map?)?.cast<String, dynamic>();
    final leaves = ((ctx?['leaves'] as List?) ?? const [])
        .cast<Map<String, dynamic>>()
        .where((l) => l['status'] == 'Approved' || l['scanState'] == 'ScannedOut')
        .toList();

    // Decide which leave to surface in the OnLeave / Working banner cases.
    Map<String, dynamic>? activeLeave;
    Map<String, dynamic>? upcomingLeave;
    for (final lv in leaves) {
      final scan = lv['scanState'] as String?;
      if (scan == 'ScannedOut') { activeLeave = lv; break; }
    }
    if (state == 'Working' && activeLeave == null) {
      // Pick the next NotScanned approved leave today (any time).
      for (final lv in leaves) {
        if (lv['scanState'] == 'NotScanned') { upcomingLeave = lv; break; }
      }
    }

    // Phase 15.1: server tells us whether scanning is currently allowed.
    // In Working state, false until we're within 5 min of WorkEnd or a leave is starting.
    final canScanNow = (ctx?['canScanNow'] as bool?) ?? true;
    final scanAllowedAt = ctx?['scanAllowedAt'] as String?;

    // Render four distinct cards based on state.
    return _StateCard(
      state: state,
      l: l,
      record: record,
      activeLeave: activeLeave,
      upcomingLeave: upcomingLeave,
      canScanNow: canScanNow,
      scanAllowedAt: scanAllowedAt,
      onScan: _scanQr,
      onCancelLeave: _cancelLeave,
    );
  }

  /// Inner helper: format ISO timestamp as HH:mm in local time. Used by the
  /// QR-scan toast routing earlier in the class.
  String _fmt(String iso) {
    final d = DateTime.parse(iso).toLocal();
    return DateFormat('HH:mm').format(d);
  }
}

/// Top-level format helper — used by both _StateCard and the snackbar
/// switch above. Identical formatter; lives at file scope so the stateless
/// presentational card can reach it.
String _t(String iso) {
  final d = DateTime.parse(iso).toLocal();
  return DateFormat('HH:mm').format(d);
}

/// Pure-presentational card. Branches on state name; keeps colors + CTAs distinct
/// so the user can tell at a glance whether they're at work, on leave, etc.
class _StateCard extends StatelessWidget {
  final String state;
  final L l;
  final Map<String, dynamic>? record;
  final Map<String, dynamic>? activeLeave;
  final Map<String, dynamic>? upcomingLeave;
  /// Phase 15.1: server-side gate for the scan button. False during Working hours
  /// when the user is too far from WorkEnd / no leave is starting → button hidden.
  final bool canScanNow;
  final String? scanAllowedAt;
  final VoidCallback onScan;
  final Future<void> Function(String id) onCancelLeave;
  const _StateCard({
    required this.state,
    required this.l,
    required this.record,
    required this.activeLeave,
    required this.upcomingLeave,
    required this.canScanNow,
    required this.scanAllowedAt,
    required this.onScan,
    required this.onCancelLeave,
  });

  @override
  Widget build(BuildContext context) {
    final isOnLeave = state == 'OnLeave';
    final isDone = state == 'Done';

    // Color scheme per state — orange for actionable, blue for informational, green for done.
    final gradient = isDone
        ? const LinearGradient(begin: Alignment.topLeft, end: Alignment.bottomRight,
            colors: [Color(0xFF2E7D32), Color(0xFF1B5E20)])
        : isOnLeave
            ? const LinearGradient(begin: Alignment.topLeft, end: Alignment.bottomRight,
                colors: [T.pulseBlue, T.pulseBlueDeep])
            : const LinearGradient(begin: Alignment.topLeft, end: Alignment.bottomRight,
                colors: [T.pulseBlue, T.pulseBlueDeep]);

    final IconData headIcon = isOnLeave
        ? Icons.coffee
        : isDone
            ? Icons.check_circle
            : Icons.access_time;

    String headline;
    String? subline;
    String? cta;
    switch (state) {
      case 'NotCheckedIn':
        headline = l.tapToCheckIn;
        subline = null;
        cta = l.tapToCheckIn;
        break;
      case 'Working':
        // Phase 15.1: server gates the scan button. If canScanNow is false we're
        // mid-day with no leave starting and not near WorkEnd → render a locked
        // card with the time the button will appear.
        if (!canScanNow) {
          headline = l.isAr ? 'في الدوام' : 'At work';
          final iso = record?['checkInAt'] as String?;
          final inTime = iso != null ? _t(iso) : null;
          final allowedTime = scanAllowedAt != null ? _t(scanAllowedAt!) : null;
          subline = l.isAr
              ? 'سجلت الحضور${inTime != null ? ' $inTime' : ''}.'
                  '${allowedTime != null ? ' يمكنك تسجيل الانصراف من $allowedTime.' : ''}'
              : 'Checked in${inTime != null ? ' at $inTime' : ''}.'
                  '${allowedTime != null ? ' Check-out opens at $allowedTime.' : ''}';
          cta = null;  // hide the button
        } else {
          headline = l.tapToCheckOut;
          final iso = record?['checkInAt'] as String?;
          subline = iso != null ? l.checkedInAt(_t(iso)) : null;
          cta = l.tapToCheckOut;
        }
        break;
      case 'OnLeave':
        final end = activeLeave?['endTime'] as String?;
        headline = l.isAr
            ? 'في مغادرة حتى ${end ?? ''}'
            : 'On leave until ${end ?? ''}';
        subline = l.isAr ? 'امسح الـ QR عند العودة' : 'Scan QR when you return';
        cta = l.isAr ? 'مسح للعودة' : 'Scan to return';
        break;
      case 'Done':
        final inIso = record?['checkInAt'] as String?;
        final outIso = record?['checkOutAt'] as String?;
        headline = l.isAr ? 'تم إنهاء اليوم' : 'Day complete';
        subline = (inIso != null && outIso != null)
            ? '${_t(inIso)} → ${_t(outIso)}'
            : null;
        cta = null;   // No action when done
        break;
      default:
        headline = l.tapToCheckIn;
        cta = l.tapToCheckIn;
    }

    return Container(
      decoration: BoxDecoration(
        gradient: gradient,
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
                child: Icon(headIcon, color: Colors.white),
              ),
              const SizedBox(width: 12),
              Expanded(child: Text(headline, style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: 18))),
            ],
          ),
          if (subline != null) ...[
            const SizedBox(height: 6),
            Text(subline, style: const TextStyle(color: Colors.white70, fontSize: 13)),
          ],

          // Working state with an upcoming leave → small banner.
          if (upcomingLeave != null) ...[
            const SizedBox(height: 10),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
              decoration: BoxDecoration(
                color: Colors.white.withValues(alpha: 0.14),
                borderRadius: BorderRadius.circular(10),
              ),
              child: Row(children: [
                const Icon(Icons.event_available, color: Colors.white70, size: 16),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    l.isAr
                        ? 'مغادرة قادمة ${upcomingLeave!['startTime']} → ${upcomingLeave!['endTime']}'
                        : 'Upcoming مغادرة ${upcomingLeave!['startTime']} → ${upcomingLeave!['endTime']}',
                    style: const TextStyle(color: Colors.white, fontSize: 12.5),
                  ),
                ),
                TextButton(
                  onPressed: () => onCancelLeave(upcomingLeave!['id'] as String),
                  child: Text(
                    l.isAr ? 'إلغاء' : 'Cancel',
                    style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700),
                  ),
                ),
              ]),
            ),
          ],

          if (cta != null) ...[
            const SizedBox(height: 18),
            SizedBox(
              width: double.infinity,
              child: ElevatedButton.icon(
                onPressed: onScan,
                icon: const Icon(Icons.qr_code_scanner),
                label: Text(cta),
                style: ElevatedButton.styleFrom(
                  backgroundColor: T.pulseOrange,
                  foregroundColor: Colors.white,
                  shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(T.rBtn)),
                  padding: const EdgeInsets.symmetric(vertical: 14),
                ),
              ),
            ),
          ],
        ],
      ),
    );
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

/// "Pending your approval" — manager/HR inbox preview on the home screen.
/// Hidden entirely when the user has nothing to review.
class _PendingApprovalsSection extends ConsumerWidget {
  final L l;
  const _PendingApprovalsSection({required this.l});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(homePendingApprovalsProvider);
    return async.when(
      data: (items) {
        if (items.isEmpty) return const SizedBox.shrink();
        return _LeavesListCard(
          title: l.isAr ? 'بانتظار موافقتك' : 'Pending your approval',
          subtitle: l.isAr
              ? '${items.length} طلب يحتاج إجراءً'
              : '${items.length} request${items.length == 1 ? '' : 's'} need action',
          accent: T.pulseOrange,
          items: items,
          l: l,
          onTap: () => context.go('/leaves'),
        );
      },
      loading: () => const SizedBox.shrink(),
      error: (_, __) => const SizedBox.shrink(),
    );
  }
}

/// The user's own recent leaves — annual + مغادرة combined. Hidden when empty.
class _MyLeavesSection extends ConsumerWidget {
  final L l;
  const _MyLeavesSection({required this.l});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(homeMyLeavesProvider);
    return async.when(
      data: (items) {
        if (items.isEmpty) return const SizedBox.shrink();
        return _LeavesListCard(
          title: l.isAr ? 'إجازاتي الأخيرة' : 'My recent leaves',
          subtitle: null,
          accent: T.pulseBlue,
          items: items,
          l: l,
          onTap: () => context.go('/leaves'),
        );
      },
      loading: () => const SizedBox.shrink(),
      error: (_, __) => const SizedBox.shrink(),
    );
  }
}

/// Shared list-card visual for both home leave sections. Each row shows the
/// kind icon (annual / مغادرة), a one-line summary, and a status pill.
/// Whole card is tappable → navigates to /leaves where the user can act.
class _LeavesListCard extends StatelessWidget {
  final String title;
  final String? subtitle;
  final Color accent;
  final List<Map<String, dynamic>> items;
  final L l;
  final VoidCallback onTap;
  const _LeavesListCard({
    required this.title,
    required this.subtitle,
    required this.accent,
    required this.items,
    required this.l,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(T.rCard),
      child: Container(
        padding: const EdgeInsets.fromLTRB(14, 14, 14, 6),
        decoration: BoxDecoration(
          color: T.paper,
          borderRadius: BorderRadius.circular(T.rCard),
          boxShadow: T.sh1,
          border: Border.all(color: T.ink100),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(children: [
              Container(
                width: 4, height: 18,
                decoration: BoxDecoration(color: accent, borderRadius: BorderRadius.circular(2)),
              ),
              const SizedBox(width: 10),
              Expanded(child: Text(title, style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900, fontSize: 14))),
              const Icon(Icons.chevron_right, color: T.ink300),
            ]),
            if (subtitle != null) ...[
              const SizedBox(height: 4),
              Padding(
                padding: const EdgeInsetsDirectional.only(start: 14, end: 14),
                child: Text(subtitle!, style: const TextStyle(color: T.ink500, fontSize: 12)),
              ),
            ],
            const SizedBox(height: 8),
            for (final item in items.take(4)) ...[
              _LeaveRow(item: item, l: l),
              if (item != items.take(4).last) Divider(height: 1, color: T.ink100),
            ],
            if (items.length > 4)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 6, horizontal: 12),
                child: Text(
                  l.isAr ? 'و ${items.length - 4} أخرى…' : 'and ${items.length - 4} more…',
                  style: const TextStyle(color: T.ink500, fontSize: 11.5),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class _LeaveRow extends StatelessWidget {
  final Map<String, dynamic> item;
  final L l;
  const _LeaveRow({required this.item, required this.l});

  @override
  Widget build(BuildContext context) {
    final isEarly = item['_kind'] == 'early';
    final status = (item['status'] as String?) ?? '';
    final PillKind pillKind;
    final String pillText;
    switch (status) {
      case 'Approved':   pillKind = PillKind.present;  pillText = l.approved; break;
      case 'Rejected':   pillKind = PillKind.exceeded; pillText = l.rejected; break;
      case 'Cancelled':  pillKind = PillKind.absent;   pillText = l.cancelled; break;
      case 'PendingHr':  pillKind = PillKind.late;     pillText = l.isAr ? 'بانتظار HR' : 'Pending HR'; break;
      case 'PendingManager': pillKind = PillKind.withinGrace; pillText = l.isAr ? 'بانتظار المدير' : 'Pending mgr'; break;
      default:           pillKind = PillKind.withinGrace; pillText = l.pending;
    }

    final String line1;
    final String line2;
    if (isEarly) {
      final date = (item['date'] as String?) ?? '';
      final s = ((item['startTime'] as String?) ?? '').padRight(5).substring(0, 5);
      final e = ((item['endTime'] as String?) ?? '').padRight(5).substring(0, 5);
      line1 = l.isAr ? 'مغادرة' : 'مغادرة';
      line2 = '$date · $s → $e';
    } else {
      final type = (item['leaveType']?['name'] ?? (l.isAr ? 'إجازة' : 'Leave')) as String;
      final start = (item['startDate'] as String?) ?? '';
      final end = (item['endDate'] as String?) ?? '';
      line1 = type;
      line2 = '$start → $end';
    }

    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 10, horizontal: 2),
      child: Row(
        children: [
          Container(
            width: 30, height: 30,
            decoration: BoxDecoration(
              color: isEarly ? T.pulseOrange50 : T.pulseBlue50,
              borderRadius: BorderRadius.circular(8),
            ),
            alignment: Alignment.center,
            child: Icon(
              isEarly ? Icons.timer_outlined : Icons.event_available,
              color: isEarly ? T.pulseOrange : T.pulseBlue,
              size: 16,
            ),
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(line1, style: const TextStyle(fontWeight: FontWeight.w600, color: T.ink900, fontSize: 13)),
                const SizedBox(height: 1),
                NumText(line2, style: const TextStyle(color: T.ink500, fontSize: 11.5)),
              ],
            ),
          ),
          StatusPill(kind: pillKind, text: pillText),
        ],
      ),
    );
  }
}

// ─────────────────────────────────────────────────────────────────────────
// Notifications section — top-of-home inbox card. Pulls from the server-side
// notification history (DB-backed; the push transport is best-effort and a
// missed push must not lose the alert). Shows the most recent 5 by default;
// taps mark read and optionally deep-link via the message `url` field.
// ─────────────────────────────────────────────────────────────────────────
class _NotificationsSection extends ConsumerWidget {
  final L l;
  const _NotificationsSection({required this.l});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final notifs = ref.watch(homeNotificationsProvider);
    return notifs.when(
      data: (rows) {
        if (rows.isEmpty) return const SizedBox.shrink();
        final unread = rows.where((n) => n['isRead'] == false).length;
        final preview = rows.take(5).toList();
        return Padding(
          padding: const EdgeInsets.only(bottom: 16),
          child: Container(
            decoration: BoxDecoration(
              color: Colors.white,
              borderRadius: BorderRadius.circular(16),
              border: Border.all(color: T.ink100),
            ),
            child: Column(
              children: [
                Padding(
                  padding: const EdgeInsetsDirectional.fromSTEB(16, 14, 16, 8),
                  child: Row(
                    children: [
                      const Icon(Icons.notifications_outlined, size: 20, color: T.pulseBlue),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Text(
                          l.notifications,
                          style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700, color: T.ink900),
                        ),
                      ),
                      if (unread > 0) ...[
                        Container(
                          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                          decoration: BoxDecoration(
                            color: T.pulseBlue,
                            borderRadius: BorderRadius.circular(10),
                          ),
                          child: Text(
                            l.unreadCount(unread),
                            style: const TextStyle(color: Colors.white, fontSize: 11, fontWeight: FontWeight.w600),
                          ),
                        ),
                        const SizedBox(width: 4),
                        TextButton(
                          style: TextButton.styleFrom(
                            padding: const EdgeInsets.symmetric(horizontal: 8),
                            minimumSize: const Size(0, 32),
                            tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                          ),
                          onPressed: () async {
                            try {
                              await ref.read(notificationsRepoProvider).markAllRead();
                              ref.invalidate(homeNotificationsProvider);
                            } catch (_) {/* swallow — pull-to-refresh is the recovery */}
                          },
                          child: Text(l.markAllRead, style: const TextStyle(fontSize: 12)),
                        ),
                      ],
                    ],
                  ),
                ),
                const Divider(height: 1, color: T.ink100),
                ...preview.map((n) => _NotificationRow(notif: n, l: l, ref: ref)),
              ],
            ),
          ),
        );
      },
      loading: () => const SizedBox.shrink(),
      error: (_, __) => const SizedBox.shrink(),
    );
  }
}

class _NotificationRow extends StatelessWidget {
  final Map<String, dynamic> notif;
  final L l;
  final WidgetRef ref;
  const _NotificationRow({required this.notif, required this.l, required this.ref});

  @override
  Widget build(BuildContext context) {
    final isRead = notif['isRead'] == true;
    final title = (l.isAr ? notif['titleAr'] : notif['titleEn']) as String? ?? '';
    final body = (l.isAr ? notif['bodyAr'] : notif['bodyEn']) as String? ?? '';
    final createdAt = notif['createdAt'] as String?;
    final url = notif['url'] as String?;
    return InkWell(
      onTap: () async {
        if (!isRead) {
          try {
            await ref.read(notificationsRepoProvider).markRead(notif['id'] as String);
            ref.invalidate(homeNotificationsProvider);
          } catch (_) {/* ignore */}
        }
        if (url != null && url.isNotEmpty && url.startsWith('/') && context.mounted) {
          context.go(url);
        }
      },
      child: Container(
        color: isRead ? null : T.pulseBlue.withValues(alpha: 0.04),
        padding: const EdgeInsetsDirectional.fromSTEB(16, 12, 16, 12),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Container(
              width: 8, height: 8, margin: const EdgeInsetsDirectional.only(top: 6, end: 10),
              decoration: BoxDecoration(
                color: isRead ? Colors.transparent : T.pulseBlue,
                shape: BoxShape.circle,
              ),
            ),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  if (title.isNotEmpty)
                    Text(
                      title,
                      style: TextStyle(
                        fontWeight: isRead ? FontWeight.w500 : FontWeight.w700,
                        color: T.ink900,
                        fontSize: 14,
                      ),
                    ),
                  if (body.isNotEmpty) ...[
                    const SizedBox(height: 2),
                    Text(body, style: const TextStyle(color: T.ink700, fontSize: 13)),
                  ],
                  if (createdAt != null) ...[
                    const SizedBox(height: 4),
                    Text(_relative(createdAt, l), style: const TextStyle(color: T.ink500, fontSize: 11)),
                  ],
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }

  static String _relative(String iso, L l) {
    try {
      final t = DateTime.parse(iso).toLocal();
      final diff = DateTime.now().difference(t);
      if (diff.inMinutes < 1) return l.justNow;
      if (diff.inMinutes < 60) return l.minutesAgo(diff.inMinutes);
      if (diff.inHours < 24) return l.hoursAgo(diff.inHours);
      return l.daysAgo(diff.inDays);
    } catch (_) {
      return '';
    }
  }
}
