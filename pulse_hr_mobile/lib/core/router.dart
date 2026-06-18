import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../features/auth/auth_provider.dart';
import '../features/auth/login_screen.dart';
import '../features/home/home_screen.dart';
import '../features/attendance/attendance_history_screen.dart';
import '../features/leaves/leaves_screen.dart';
import '../features/payslip/payslip_list_screen.dart';
import '../features/payslip/payslip_detail_screen.dart';
import '../features/profile/profile_screen.dart';
import '../features/notifications/notifications_screen.dart';
import '../shared/widgets/bottom_nav_bar.dart';

final routerProvider = Provider<GoRouter>((ref) {
  return GoRouter(
    initialLocation: '/login',
    redirect: (ctx, state) {
      final user = ref.read(authProvider).user;
      final loggedIn = user != null;
      final atLogin = state.matchedLocation == '/login';
      if (!loggedIn && !atLogin) return '/login';
      if (loggedIn && atLogin) return '/home';
      return null;
    },
    refreshListenable: _AuthChangeNotifier(ref),
    routes: [
      GoRoute(path: '/login', builder: (_, __) => const LoginScreen()),
      ShellRoute(
        builder: (ctx, state, child) => HomeShell(child: child),
        routes: [
          // Bottom-nav tabs swap instantly (no slide). With the default
          // builder, iOS wraps each in a CupertinoPage and the horizontal
          // slide makes the outgoing + incoming pages overlap mid-animation.
          // NoTransitionPage makes tab switches an instant replace.
          GoRoute(
            path: '/home',
            pageBuilder: (_, state) => NoTransitionPage(key: state.pageKey, child: const HomeScreen()),
          ),
          GoRoute(
            path: '/attendance',
            pageBuilder: (_, state) => NoTransitionPage(key: state.pageKey, child: const AttendanceHistoryScreen()),
          ),
          GoRoute(
            path: '/leaves',
            pageBuilder: (_, state) => NoTransitionPage(key: state.pageKey, child: const LeavesScreen()),
          ),
          GoRoute(
            path: '/payslip',
            pageBuilder: (_, state) => NoTransitionPage(key: state.pageKey, child: const PayslipListScreen()),
          ),
          // Drill-down into a payslip — keep the default slide + swipe-back.
          GoRoute(
            path: '/payslip/:year/:month',
            builder: (_, st) => PayslipDetailScreen(
              year: int.parse(st.pathParameters['year']!),
              month: int.parse(st.pathParameters['month']!),
            ),
          ),
          GoRoute(
            path: '/profile',
            pageBuilder: (_, state) => NoTransitionPage(key: state.pageKey, child: const ProfileScreen()),
          ),
          GoRoute(
            path: '/notifications',
            pageBuilder: (_, state) => NoTransitionPage(key: state.pageKey, child: const NotificationsScreen()),
          ),
        ],
      ),
    ],
  );
});

class _AuthChangeNotifier extends ChangeNotifier {
  _AuthChangeNotifier(this._ref) {
    _ref.listen<AuthState>(authProvider, (prev, next) {
      if (prev?.user != next.user) notifyListeners();
    });
  }
  final Ref _ref;
}
