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

  // Returns (newAccessToken, refreshDefinitivelyInvalid). The boolean is true
  // only when /auth/refresh returned 401/403 — i.e. the server explicitly said
  // the refresh token is no longer valid. Network failures, timeouts, and
  // null-token reads return (null, false) so we DON'T log the user out for
  // those — they retry on the next request.
  Future<({String? token, bool refreshInvalid})> refreshOnce() async {
    final existing = refreshInFlight;
    if (existing != null) {
      final tok = await existing.future;
      return (token: tok, refreshInvalid: false);
    }
    final c = Completer<String?>();
    refreshInFlight = c;
    var invalid = false;
    try {
      final tokens = await storage.load();
      if (tokens.refresh == null) {
        // No refresh token on file — could be a fresh install or a logout
        // race. Don't treat as "invalid"; just bail.
        c.complete(null);
        return (token: null, refreshInvalid: false);
      }
      final r = await Dio(BaseOptions(baseUrl: Env.apiBaseUrl))
          .post('/auth/refresh', data: {'refreshToken': tokens.refresh});
      final newAccess = r.data['accessToken'] as String?;
      final newRefresh = r.data['refreshToken'] as String?;
      if (newAccess == null) {
        c.complete(null);
        return (token: null, refreshInvalid: false);
      }
      if (newRefresh != null) {
        final user = (await storage.load()).user;
        if (user != null) {
          await storage.save(
            accessToken: newAccess,
            refreshToken: newRefresh,
            user: user,
          );
        } else {
          await storage.saveAccess(newAccess);
        }
      } else {
        await storage.saveAccess(newAccess);
      }
      c.complete(newAccess);
      return (token: newAccess, refreshInvalid: false);
    } on DioException catch (e) {
      // Only the server explicitly rejecting the refresh token counts as a
      // hard logout signal. Network blips, DNS errors, and timeouts are
      // transient — keep the user signed in and let them retry.
      final status = e.response?.statusCode;
      invalid = status == 401 || status == 403;
      if (kDebugMode) debugPrint('refreshOnce DioException: status=$status invalid=$invalid');
      c.complete(null);
      return (token: null, refreshInvalid: invalid);
    } catch (e) {
      if (kDebugMode) debugPrint('refreshOnce failed: $e');
      c.complete(null);
      return (token: null, refreshInvalid: false);
    } finally {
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
        final result = await refreshOnce();
        if (result.token != null) {
          final retry = e.requestOptions
            ..headers['Authorization'] = 'Bearer ${result.token}'
            ..extra['_retried'] = true;
          try {
            final cloned = await dio.fetch(retry);
            return handler.resolve(cloned);
          } catch (retryErr) {
            // The retry itself failed (network blip, server hiccup). Pass the
            // error through but DO NOT clear auth — the next request will
            // re-attempt with the new access token.
            if (kDebugMode) debugPrint('retry-after-refresh failed: $retryErr');
          }
        } else if (result.refreshInvalid) {
          // Server explicitly rejected the refresh token. Only now is it safe
          // to clear local auth and bounce to the login screen.
          await storage.clear();
          ref.read(authProvider.notifier).logout();
        }
        // result.token == null && !refreshInvalid → transient failure; just
        // surface the original 401 so the calling provider can show its
        // error state and the user can pull-to-refresh.
      }
      handler.next(e);
    },
  ));

  return dio;
});
