import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/num_text.dart';
import '../auth/auth_provider.dart';
import '../attendance/attendance_repository.dart';
import '../employees/employee_repository.dart';
import '../leaves/leaves_repository.dart';

final homeMeProvider = FutureProvider<Map<String, dynamic>>((ref) => ref.watch(employeeRepoProvider).me());
final homeBalanceProvider = FutureProvider.family<List<Map<String, dynamic>>, int>((ref, year) => ref.watch(leavesRepoProvider).myBalance(year: year));
final homeTodayAttProvider = FutureProvider<Map<String, dynamic>?>((ref) async {
  final today = DateFormat('yyyy-MM-dd').format(DateTime.now());
  final list = await ref.watch(attendanceRepoProvider).myRecords(from: today, to: today);
  return list.isEmpty ? null : list.first;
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
      final res = widget.today == null
          ? await repo.checkIn(lat: pos.latitude, lng: pos.longitude)
          : await repo.checkOut(lat: pos.latitude, lng: pos.longitude);

      if (res['mockGpsFlag'] == true) _geofence = 'mock';
      else if (res['isWithinGeo'] == false) _geofence = 'outside';
      else _geofence = 'within';

      widget.onChanged();
    } catch (e) {
      setState(() => _error = e.toString().replaceAll('Exception: ', ''));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l = widget.l;
    final today = widget.today;
    final hasIn = today?['checkInAt'] != null;
    final hasOut = today?['checkOutAt'] != null;

    String headline;
    String? subline;
    if (hasOut) {
      headline = l.alreadyCheckedOut;
      subline = l.checkedOutAt(_fmt(today!['checkOutAt']));
    } else if (hasIn) {
      headline = l.tapToCheckOut;
      subline = l.checkedInAt(_fmt(today!['checkInAt']));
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

          if (!hasOut)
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
                    : Text(hasIn ? l.tapToCheckOut : l.tapToCheckIn),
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
