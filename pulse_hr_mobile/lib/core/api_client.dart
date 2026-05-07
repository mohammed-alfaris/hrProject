import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'auth_storage.dart';
import 'env.dart';

// Import auth provider to trigger logout on auth failure
// Note: This is safe because dioProvider is only used by authRepository after initialization
import '../features/auth/auth_provider.dart';

final authStorageProvider = Provider<AuthStorage>((ref) => AuthStorage());

final dioProvider = Provider<Dio>((ref) {
  final storage = ref.read(authStorageProvider);
  final dio = Dio(BaseOptions(
    baseUrl: '${Env.apiBaseUrl}/api/v1',
    connectTimeout: const Duration(seconds: 10),
    receiveTimeout: const Duration(seconds: 15),
    headers: {'Content-Type': 'application/json', 'Accept-Language': 'ar'},
  ));

  dio.interceptors.add(InterceptorsWrapper(
    onRequest: (options, handler) async {
      // Skip auth header for /auth/login and /auth/refresh
      if (!options.path.startsWith('/auth/')) {
        final tokens = await storage.load();
        if (tokens.access != null) {
          options.headers['Authorization'] = 'Bearer ${tokens.access}';
        }
      }
      handler.next(options);
    },
    onError: (e, handler) async {
      // 401 → try refresh once
      if (e.response?.statusCode == 401 && !(e.requestOptions.extra['_retried'] == true)) {
        final tokens = await storage.load();
        if (tokens.refresh != null) {
          try {
            final r = await Dio(BaseOptions(baseUrl: '${Env.apiBaseUrl}/api/v1'))
                .post('/auth/refresh', data: {'refreshToken': tokens.refresh});
            final newAccess = r.data['accessToken'] as String?;
            final newRefresh = r.data['refreshToken'] as String?;
            if (newAccess != null) {
              await storage.saveAccess(newAccess);
              if (newRefresh != null) {
                final user = (await storage.load()).user;
                if (user != null) {
                  await storage.save(accessToken: newAccess, refreshToken: newRefresh, user: user);
                }
              }
              final retry = e.requestOptions
                ..headers['Authorization'] = 'Bearer $newAccess'
                ..extra['_retried'] = true;
              final cloned = await dio.fetch(retry);
              return handler.resolve(cloned);
            }
          } catch (_) {/* fall through to error */}
        }
        // Refresh failed or no refresh token → clear auth and force re-login
        await storage.clear();
        // Trigger logout to update auth state and redirect to login
        ref.read(authProvider.notifier).logout();
      }
      handler.next(e);
    },
  ));

  return dio;
});
