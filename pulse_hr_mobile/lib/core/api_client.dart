import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'auth_storage.dart';
import 'env.dart';

// Import auth provider to trigger logout on auth failure
// Note: This is safe because dioProvider is only used by authRepository after initialization
import '../features/auth/auth_provider.dart';

// TODO(security): certificate pinning. Operationally risky for v1 — a key
// rotation on hr.pulsejo.com would brick all installed apps until they update.
// Revisit once the backend's TLS issuance cadence is settled (Let's Encrypt
// renews every 90 days). When we do, pin the *public-key* (SPKI) not the
// leaf certificate, and include both the current and the next-rotation key.

final authStorageProvider = Provider<AuthStorage>((ref) => AuthStorage());

final dioProvider = Provider<Dio>((ref) {
  final storage = ref.read(authStorageProvider);
  final dio = Dio(BaseOptions(
    baseUrl: Env.apiBaseUrl,
    connectTimeout: const Duration(seconds: 10),
    receiveTimeout: const Duration(seconds: 15),
    headers: {'Content-Type': 'application/json', 'Accept-Language': 'ar'},
  ));

  // Refresh mutex — when a burst of parallel requests all see 401 at the
  // same time, only the first one actually hits /auth/refresh. The rest wait
  // on this Completer and reuse the new access token.
  Completer<String?>? refreshInFlight;

  Future<String?> refreshOnce() async {
    final existing = refreshInFlight;
    if (existing != null) return existing.future;
    final c = Completer<String?>();
    refreshInFlight = c;
    try {
      final tokens = await storage.load();
      if (tokens.refresh == null) {
        c.complete(null);
        return null;
      }
      final r = await Dio(BaseOptions(baseUrl: Env.apiBaseUrl))
          .post('/auth/refresh', data: {'refreshToken': tokens.refresh});
      final newAccess = r.data['accessToken'] as String?;
      final newRefresh = r.data['refreshToken'] as String?;
      if (newAccess == null) {
        c.complete(null);
        return null;
      }
      await storage.saveAccess(newAccess);
      if (newRefresh != null) {
        final user = (await storage.load()).user;
        if (user != null) {
          await storage.save(
            accessToken: newAccess,
            refreshToken: newRefresh,
            user: user,
          );
        }
      }
      c.complete(newAccess);
      return newAccess;
    } catch (e) {
      if (kDebugMode) debugPrint('refreshOnce failed: $e');
      c.complete(null);
      return null;
    } finally {
      // Allow the next 401 (in a future minute) to refresh again.
      refreshInFlight = null;
    }
  }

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
      // 401 → try refresh once (mutex-coalesced for parallel callers).
      if (e.response?.statusCode == 401 &&
          !(e.requestOptions.extra['_retried'] == true)) {
        final newAccess = await refreshOnce();
        if (newAccess != null) {
          final retry = e.requestOptions
            ..headers['Authorization'] = 'Bearer $newAccess'
            ..extra['_retried'] = true;
          try {
            final cloned = await dio.fetch(retry);
            return handler.resolve(cloned);
          } catch (retryErr) {
            // Retry itself failed — fall through to the logout path so the
            // user doesn't get stuck on a half-broken screen.
            if (kDebugMode) debugPrint('retry-after-refresh failed: $retryErr');
          }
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
