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
          GoRoute(path: '/home', builder: (_, __) => const HomeScreen()),
          GoRoute(path: '/attendance', builder: (_, __) => const AttendanceHistoryScreen()),
          GoRoute(path: '/leaves', builder: (_, __) => const LeavesScreen()),
          GoRoute(path: '/payslip', builder: (_, __) => const PayslipListScreen()),
          GoRoute(
            path: '/payslip/:year/:month',
            builder: (_, st) => PayslipDetailScreen(
              year: int.parse(st.pathParameters['year']!),
              month: int.parse(st.pathParameters['month']!),
            ),
          ),
          GoRoute(path: '/profile', builder: (_, __) => const ProfileScreen()),
          GoRoute(path: '/notifications', builder: (_, __) => const NotificationsScreen()),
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
