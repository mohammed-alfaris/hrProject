import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api_client.dart';
import '../../core/auth_storage.dart';
import 'auth_repository.dart';

final authRepositoryProvider = Provider<AuthRepository>((ref) {
  return AuthRepository(ref.watch(dioProvider), ref.watch(authStorageProvider));
});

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
    }
  }

  Future<bool> login(String username, String password) async {
    state = state.copyWith(loading: true, error: null);
    try {
      final user = await ref.read(authRepositoryProvider).login(username, password);
      state = AuthState(user: user);
      return true;
    } catch (e) {
      state = AuthState(error: e.toString());
      return false;
    }
  }

  Future<void> logout() async {
    await ref.read(authRepositoryProvider).logout();
    state = const AuthState();
  }
}

final authProvider = NotifierProvider<AuthNotifier, AuthState>(AuthNotifier.new);

/// Locale provider — UI language (ar/en).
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
  }

  Future<void> toggle() => set(state == 'ar' ? 'en' : 'ar');
}

final localeProvider = NotifierProvider<LocaleNotifier, String>(LocaleNotifier.new);
