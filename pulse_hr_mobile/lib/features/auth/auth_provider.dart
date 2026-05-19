import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api_client.dart';
import '../../core/auth_storage.dart';
import '../notifications/push_service.dart';
import 'auth_repository.dart';

final authRepositoryProvider = Provider<AuthRepository>((ref) {
  return AuthRepository(ref.watch(dioProvider), ref.watch(authStorageProvider));
});

/// Cache-busting counter that bumps on every login and logout. Every user-scoped
/// FutureProvider watches this so a fresh login wipes out the previous user's
/// cached `/me/*` data instead of leaking it into the new session.
final sessionProvider = StateProvider<int>((ref) => 0);

class AuthState {
  final bool loading;
  final Map<String, dynamic>? user;
  final String? error;
  const AuthState({this.loading = false, this.user, this.error});
  AuthState copyWith({bool? loading, Map<String, dynamic>? user, String? error}) =>
      AuthState(loading: loading ?? this.loading, user: user ?? this.user, error: error);

  /// True when the signed-in user has no linked employee profile (e.g. SuperAdmin / HRAdmin
  /// accounts created without an `EmployeeId`). The mobile app is employee-self-service first,
  /// so when this is true we skip every `/me/*` call and render an HR-only landing.
  bool get isAdmin => user != null && user!['employeeId'] == null;
}

class AuthNotifier extends Notifier<AuthState> {
  @override
  AuthState build() => const AuthState();

  Future<void> bootstrap() async {
    final storage = ref.read(authStorageProvider);
    final tokens = await storage.load();
    if (tokens.access != null && tokens.user != null) {
      state = AuthState(user: tokens.user);
      // Resuming a logged-in session — re-register the FCM token in case it
      // rotated while the app was killed, and sync the locale up.
      PushService.registerToken(ref.read(dioProvider));
      _syncLocale();
    }
  }

  Future<bool> login(String username, String password) async {
    state = state.copyWith(loading: true, error: null);
    try {
      final user = await ref.read(authRepositoryProvider).login(username, password);
      state = AuthState(user: user);
      // Bump the session counter so every user-scoped FutureProvider that watches
      // it re-fetches with the new identity (no stale data from the previous user).
      ref.read(sessionProvider.notifier).state++;
      // Fire-and-forget push registration + locale sync so the new user's
      // server-side record matches the device. Failures don't block login.
      PushService.registerToken(ref.read(dioProvider));
      _syncLocale();
      return true;
    } catch (e) {
      state = AuthState(error: e.toString());
      return false;
    }
  }

  /// Push the device's current locale to the server so notifications come in
  /// the right language. Fire-and-forget — push works fine without it.
  Future<void> _syncLocale() async {
    try {
      final code = ref.read(localeProvider);
      await ref.read(dioProvider).put('/me/locale', data: {'locale': code});
    } catch (_) {/* ignored */}
  }

  Future<void> logout() async {
    // Best-effort: drop the device's FCM registration so the next user signing
    // in on this device doesn't inherit pushes addressed to the previous user.
    // Must happen *before* clearing auth state — the DELETE call needs the
    // current access token to authenticate.
    await PushService.unregister(ref.read(dioProvider));
    await ref.read(authRepositoryProvider).logout();
    state = const AuthState();
    // Same idea on logout — stop the next signed-in user from inheriting our cache.
    ref.read(sessionProvider.notifier).state++;
  }
}

final authProvider = NotifierProvider<AuthNotifier, AuthState>(AuthNotifier.new);

/// Locale provider — UI language (ar/en). On every change we also tell the
/// server (PUT /me/locale) so push notifications come in the right language.
class LocaleNotifier extends Notifier<String> {
  @override
  String build() => 'ar';

  Future<void> bootstrap() async {
    final saved = await ref.read(authStorageProvider).getLanguage();
    if (saved == 'ar' || saved == 'en') state = saved!;
  }

  Future<void> set(String code) async {
    state = code;
    await ref.read(authStorageProvider).setLanguage(code);
    // Fire-and-forget: server stores it on AppUser.Locale; failures are non-fatal.
    try {
      await ref.read(dioProvider).put('/me/locale', data: {'locale': code});
    } catch (_) {/* ignored */}
  }

  Future<void> toggle() => set(state == 'ar' ? 'en' : 'ar');
}

final localeProvider = NotifierProvider<LocaleNotifier, String>(LocaleNotifier.new);
