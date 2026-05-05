import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/num_text.dart';
import '../auth/auth_provider.dart';
import '../attendance/attendance_repository.dart';
import '../attendance/qr_scan_screen.dart';
import '../early_leaves/early_leave_repository.dart';
import '../employees/employee_repository.dart';
import '../leaves/leaves_repository.dart';

final homeMeProvider = FutureProvider<Map<String, dynamic>>((ref) => ref.watch(employeeRepoProvider).me());
final homeBalanceProvider = FutureProvider.family<List<Map<String, dynamic>>, int>((ref, year) => ref.watch(leavesRepoProvider).myBalance(year: year));
final homeTodayAttProvider = FutureProvider<Map<String, dynamic>?>((ref) async {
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
  bool _busy = false;
  String? _error;
  String? _geofence;  // 'within' | 'outside' | 'mock' | null

  Future<void> _act() async {
    setState(() { _busy = true; _error = null; });
    try {
      // Permissions
      final perm = await Geolocator.checkPermission();
      if (perm == LocationPermission.denied) {
        final asked = await Geolocator.requestPermission();
        if (asked == LocationPermission.denied || asked == LocationPermission.deniedForever) {
          throw Exception(widget.l.permissionNeeded);
        }
      }
      if (!await Geolocator.isLocationServiceEnabled()) {
        throw Exception(widget.l.permissionNeeded);
      }
      final pos = await Geolocator.getCurrentPosition(desiredAccuracy: LocationAccuracy.high);

      final repo = ref.read(attendanceRepoProvider);
      final today = widget.today;
      // Multi-segment: if the latest segment is still open (no checkOutAt) → check out;
      // otherwise → check in (creates a new segment).
      final isOpen = today != null && today['checkInAt'] != null && today['checkOutAt'] == null;
      final res = isOpen
          ? await repo.checkOut(lat: pos.latitude, lng: pos.longitude)
          : await repo.checkIn(lat: pos.latitude, lng: pos.longitude);

      if (res['mockGpsFlag'] == true) _geofence = 'mock';
      else if (res['isWithinGeo'] == false) _geofence = 'outside';
      else _geofence = 'within';

      // Smart مغادرة reconciliation: if check-in returned an `extension` payload, the
      // employee returned LATE from an approved مغادرة. Prompt them to file an
      // extension request so the extra minutes don't count as missing.
      final ext = res['extension'];
      if (!isOpen && ext is Map && mounted) {
        await _promptExtension(ext.cast<String, dynamic>());
      }

      widget.onChanged();
    } catch (e) {
      setState(() => _error = e.toString().replaceAll('Exception: ', ''));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _promptExtension(Map<String, dynamic> ext) async {
    final l = widget.l;
    final extra = ext['extraMinutes'] as int;
    final start = ext['suggestedStartTime'] as String;
    final end = ext['suggestedEndTime'] as String;
    final kind = (ext['kind'] as String?) ?? 'Personal';
    final src = ext['sourceRequestId']?.toString();

    final accepted = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text(l.isAr ? 'تأخرت $extra دقيقة على المغادرة' : 'You returned $extra min late'),
        content: Text(l.isAr
            ? 'بدون طلب إضافي ستُحسب هذه الدقائق كتأخّر. هل تريد تقديم طلب مغادرة إضافي ($start → $end)؟'
            : "Without an extension request, these minutes count as late. Submit a new مغادرة ($start → $end)?"),
        actions: [
          TextButton(onPressed: () => Navigator.of(c).pop(false), child: Text(l.isAr ? 'تجاهل' : 'Ignore')),
          ElevatedButton(onPressed: () => Navigator.of(c).pop(true), child: Text(l.isAr ? 'إرسال طلب' : 'Submit')),
        ],
      ),
    );

    if (accepted == true) {
      try {
        final today = DateFormat('yyyy-MM-dd').format(DateTime.now());
        await ref.read(earlyLeaveRepoProvider).submit(
          date: today,
          startTime: '$start:00',
          endTime: '$end:00',
          kind: kind,
          reason: src == null ? 'Auto-extension' : 'Auto-extension from $src',
        );
        if (mounted) {
          ScaffoldMessenger.of(context).showSnackBar(SnackBar(
            content: Text(l.isAr ? 'تم إرسال طلب الإضافة' : 'Extension request submitted'),
          ));
        }
      } catch (e) {
        if (mounted) {
          ScaffoldMessenger.of(context).showSnackBar(SnackBar(
            content: Text(e.toString().replaceAll('Exception: ', '')),
          ));
        }
      }
    }
  }

  /// Open the QR scan screen. On success the screen pops with the server's
  /// scan response (action / record / extension). We refresh today's segment
  /// and surface the same extension dialog used by the GPS-only path.
  Future<void> _scanQr() async {
    final res = await Navigator.of(context).push<Map<String, dynamic>?>(
      MaterialPageRoute(builder: (_) => const QrScanScreen()),
    );
    if (!mounted || res == null) return;

    widget.onChanged();

    final l = widget.l;
    final action = (res['action'] as String?) ?? 'checkIn';
    final record = (res['record'] as Map?)?.cast<String, dynamic>();
    final iso = action == 'checkOut'
        ? (record?['checkOutAt'] as String?)
        : (record?['checkInAt'] as String?);
    final timeStr = iso == null
        ? null
        : (action == 'checkOut' ? l.checkedOutAt(_fmt(iso)) : l.checkedInAt(_fmt(iso)));
    if (timeStr != null) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(timeStr)));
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

          if (_geofence != null) Padding(
            padding: const EdgeInsets.only(bottom: 10),
            child: Row(children: [
              Icon(_geofence == 'within' ? Icons.gps_fixed : (_geofence == 'mock' ? Icons.gps_off : Icons.location_off),
                color: _geofence == 'within' ? Colors.white : T.pulsePeach, size: 18),
              const SizedBox(width: 6),
              Text(_geofence == 'within' ? l.geofenceWithin : (_geofence == 'mock' ? l.geofenceMock : l.geofenceOutside),
                style: TextStyle(color: _geofence == 'within' ? Colors.white : T.pulsePeach, fontSize: 12.5, fontWeight: FontWeight.w600)),
            ]),
          ),

          if (_error != null) Padding(
            padding: const EdgeInsets.only(bottom: 10),
            child: Text(_error!, style: const TextStyle(color: T.pulsePeach, fontSize: 12.5)),
          ),

          // Multi-segment: button is always shown — Check Out when a segment is open,
          // Check In otherwise (start a new segment, or first segment of the day).
          SizedBox(
            width: double.infinity,
            child: ElevatedButton(
              onPressed: _busy ? null : _act,
              style: ElevatedButton.styleFrom(
                backgroundColor: T.pulseOrange,
                foregroundColor: Colors.white,
                shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(T.rBtn)),
              ),
              child: _busy
                  ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(color: Colors.white, strokeWidth: 2.4))
                  : Text(isOpen ? l.tapToCheckOut : l.tapToCheckIn),
            ),
          ),
          const SizedBox(height: 10),
          // Secondary path — kiosk QR scan. Both this and the primary button hit the same
          // attendance code on the server; QR scan additionally requires a valid kiosk token.
          SizedBox(
            width: double.infinity,
            child: OutlinedButton.icon(
              onPressed: _busy ? null : _scanQr,
              icon: const Icon(Icons.qr_code_scanner),
              label: Text(l.scanQr),
              style: OutlinedButton.styleFrom(
                foregroundColor: Colors.white,
                side: BorderSide(color: Colors.white.withValues(alpha: 0.7)),
                shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(T.rBtn)),
                padding: const EdgeInsets.symmetric(vertical: 12),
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
