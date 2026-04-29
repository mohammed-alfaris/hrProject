import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../features/auth/auth_provider.dart';

class HomeShell extends ConsumerWidget {
  final Widget child;
  const HomeShell({super.key, required this.child});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final loc = GoRouterState.of(context).matchedLocation;
    return Scaffold(
      body: SafeArea(child: child),
      bottomNavigationBar: _BottomNav(currentLocation: loc),
    );
  }
}

class _BottomNav extends ConsumerWidget {
  final String currentLocation;
  const _BottomNav({required this.currentLocation});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = L(ref.watch(localeProvider));
    final tabs = [
      _Tab('/home', Icons.home_outlined, Icons.home, l.navHome),
      _Tab('/attendance', Icons.access_time_outlined, Icons.access_time_filled, l.navAttendance),
      _Tab('/leaves', Icons.event_available_outlined, Icons.event_available, l.navLeaves),
      _Tab('/payslip', Icons.account_balance_wallet_outlined, Icons.account_balance_wallet, l.navPayslip),
      _Tab('/profile', Icons.person_outline, Icons.person, l.navProfile),
    ];
    return Container(
      decoration: const BoxDecoration(
        color: T.paper,
        border: Border(top: BorderSide(color: T.ink100, width: 1)),
      ),
      padding: const EdgeInsets.fromLTRB(8, 8, 8, 16),
      child: SafeArea(
        top: false,
        child: Row(
          mainAxisAlignment: MainAxisAlignment.spaceAround,
          children: tabs.map((t) {
            final active = currentLocation == t.path ||
                (t.path == '/payslip' && currentLocation.startsWith('/payslip'));
            return Expanded(
              child: InkWell(
                onTap: () => context.go(t.path),
                borderRadius: BorderRadius.circular(12),
                child: Padding(
                  padding: const EdgeInsets.symmetric(vertical: 6),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      if (active)
                        Container(
                          width: 4, height: 4,
                          margin: const EdgeInsets.only(bottom: 2),
                          decoration: const BoxDecoration(color: T.pulseBlue, shape: BoxShape.circle),
                        )
                      else
                        const SizedBox(height: 6),
                      Icon(active ? t.activeIcon : t.icon, size: 22, color: active ? T.pulseBlue : T.ink400),
                      const SizedBox(height: 2),
                      Text(t.label, style: TextStyle(fontSize: 10.5, color: active ? T.pulseBlue : T.ink400, fontWeight: active ? FontWeight.w700 : FontWeight.w500)),
                    ],
                  ),
                ),
              ),
            );
          }).toList(),
        ),
      ),
    );
  }
}

class _Tab {
  final String path;
  final IconData icon;
  final IconData activeIcon;
  final String label;
  _Tab(this.path, this.icon, this.activeIcon, this.label);
}
