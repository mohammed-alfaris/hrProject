import 'dart:io' show Platform;
import 'package:dio/dio.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:go_router/go_router.dart';

/// FCM glue:
///   - asks the OS for notification permission (iOS prompts, Android no-op pre-13),
///   - fetches the device's FCM token and POSTs it to `/me/device-tokens`,
///   - listens for foreground messages and surfaces them via a local notification,
///   - on token rotation, re-registers automatically.
///
/// The actual UI navigation on tap (when the user opens the app from a push)
/// is wired up in `app.dart` via the router, not here — this service just
/// keeps the token in sync and emits foreground notifications.
class PushService {
  static const _channelId = 'pulsehr_push';
  static const _channelName = 'PulseHR notifications';
  static final FlutterLocalNotificationsPlugin _local =
      FlutterLocalNotificationsPlugin();
  static bool _localReady = false;

  /// Wire the background handler. Must be a top-level/static function and
  /// must be called before `runApp` so iOS can spin up an isolate when the
  /// app is killed and a notification arrives. The body is intentionally
  /// minimal — the OS displays the notification, our handler just logs.
  static Future<void> registerBackgroundHandler() async {
    FirebaseMessaging.onBackgroundMessage(_onBackground);
  }

  @pragma('vm:entry-point')
  static Future<void> _onBackground(RemoteMessage msg) async {
    if (kDebugMode) {
      debugPrint('FCM background: ${msg.messageId} ${msg.notification?.title}');
    }
  }

  /// Wire notification-tap → navigation. Call once after the router is built,
  /// from `app.dart` (or `main.dart`). Handles both:
  ///   - cold start: app was killed, user tapped a push → `getInitialMessage`.
  ///   - warm start: app was backgrounded, user tapped a push → `onMessageOpenedApp`.
  /// Foreground taps are handled by `flutter_local_notifications` directly.
  static Future<void> wireTapHandlers(GoRouter router) async {
    try {
      final initial = await FirebaseMessaging.instance.getInitialMessage();
      if (initial != null) _routeFromMessage(router, initial);
      FirebaseMessaging.onMessageOpenedApp.listen((m) => _routeFromMessage(router, m));
    } catch (e) {
      if (kDebugMode) debugPrint('PushService.wireTapHandlers failed: $e');
    }
  }

  /// Exact routes (or path-prefix patterns) we accept from a push payload.
  /// Anything else is rejected — preventing a malicious server-side actor
  /// from deep-linking the app into an internal debug screen or, worse, an
  /// unintended `Uri.parse` target. Keep in sync with `lib/core/router.dart`.
  static final List<RegExp> _allowedPushRoutes = [
    RegExp(r'^/home$'),
    RegExp(r'^/attendance$'),
    RegExp(r'^/leaves$'),
    RegExp(r'^/payslip$'),
    RegExp(r'^/payslip/\d{4}/\d{1,2}$'),
    RegExp(r'^/profile$'),
  ];

  static bool _isSafePushRoute(String url) {
    return _allowedPushRoutes.any((rx) => rx.hasMatch(url));
  }

  static void _routeFromMessage(GoRouter router, RemoteMessage msg) {
    final url = msg.data['url'];
    if (url is! String || url.isEmpty) return;
    if (!_isSafePushRoute(url)) {
      if (kDebugMode) {
        debugPrint('PushService: rejected non-allow-listed deep link: $url');
      }
      return;
    }
    router.go(url);
  }

  /// Best-effort cleanup at logout: deletes the FCM token locally (so the next
  /// signed-in user on the same device gets a fresh registration) and tells the
  /// backend to drop the row. Failures are swallowed — logout must always succeed.
  static Future<void> unregister(Dio dio) async {
    try {
      final token = await FirebaseMessaging.instance.getToken();
      if (token != null) {
        try {
          await dio.delete('/me/device-tokens', queryParameters: {'token': token});
        } catch (_) {/* ignored */}
      }
      await FirebaseMessaging.instance.deleteToken();
    } catch (e) {
      if (kDebugMode) debugPrint('PushService.unregister failed: $e');
    }
  }

  /// Call this after a successful login. Idempotent — re-registering an
  /// existing token just bumps `LastSeenAt` server-side.
  static Future<void> registerToken(Dio dio) async {
    try {
      // 1. Permission (iOS shows dialog, Android 13+ uses POST_NOTIFICATIONS).
      final settings = await FirebaseMessaging.instance.requestPermission(
        alert: true, badge: true, sound: true,
      );
      if (settings.authorizationStatus == AuthorizationStatus.denied) {
        if (kDebugMode) {
          debugPrint('FCM permission denied — skipping token registration');
        }
        return;
      }

      // 2. On iOS, wait for APNS token (may take a moment after launch).
      if (Platform.isIOS) {
        String? apnsToken = await FirebaseMessaging.instance.getAPNSToken();
        if (apnsToken == null) {
          if (kDebugMode) {
            debugPrint('APNS token not available immediately, waiting...');
          }
          // Retry with exponential backoff: 500ms, 1s, 2s
          for (final delay in [500, 1000, 2000]) {
            await Future.delayed(Duration(milliseconds: delay));
            apnsToken = await FirebaseMessaging.instance.getAPNSToken();
            if (apnsToken != null) {
              if (kDebugMode) {
                debugPrint('APNS token retrieved after ${delay}ms');
              }
              break;
            }
          }
          if (apnsToken == null) {
            if (kDebugMode) {
              debugPrint('APNS token still not available — deferring to background refresh');
            }
            // Set up listener for when token becomes available
            _setupAPNSListener(dio);
            return;
          }
        }
      }

      // 3. Fetch + send the token.
      final token = await FirebaseMessaging.instance.getToken();
      if (token == null) {
        if (kDebugMode) debugPrint('FCM getToken returned null');
        return;
      }
      await _postToken(dio, token);

      // 4. Re-register on rotation.
      FirebaseMessaging.instance.onTokenRefresh.listen((t) => _postToken(dio, t));

      // 5. Foreground messages → show via local notifications plugin so the
      //    user actually sees something (FCM by itself doesn't display while
      //    the app is in focus).
      await _ensureLocalReady();
      FirebaseMessaging.onMessage.listen(_showForeground);
    } catch (e, st) {
      if (kDebugMode) debugPrint('PushService.registerToken failed: $e\n$st');
    }
  }

  static Future<void> _postToken(Dio dio, String token) async {
    final platform = Platform.isIOS ? 'ios' : 'android';
    try {
      await dio.post('/me/device-tokens', data: {
        'token': token,
        'platform': platform,
      });
    } catch (e) {
      if (kDebugMode) debugPrint('POST /me/device-tokens failed: $e');
    }
  }

  /// On iOS, if APNS token isn't available at launch, poll for it periodically.
  static void _setupAPNSListener(Dio dio) {
    var attempts = 0;
    const maxAttempts = 10;
    
    Future<void> checkAndRegister() async {
      if (attempts >= maxAttempts) {
        if (kDebugMode) {
          debugPrint('APNS token check abandoned after $maxAttempts attempts');
        }
        return;
      }
      attempts++;

      try {
        final apnsToken = await FirebaseMessaging.instance.getAPNSToken();
        if (apnsToken != null) {
          if (kDebugMode) {
            debugPrint('APNS token available on attempt $attempts, registering FCM token');
          }
          final fcmToken = await FirebaseMessaging.instance.getToken();
          if (fcmToken != null) {
            await _postToken(dio, fcmToken);
            FirebaseMessaging.instance.onTokenRefresh.listen((t) => _postToken(dio, t));
            await _ensureLocalReady();
            FirebaseMessaging.onMessage.listen(_showForeground);
          }
        } else {
          // Retry with increasing delays: 5s, 10s, 15s, etc.
          Future.delayed(Duration(seconds: 5 * attempts), checkAndRegister);
        }
      } catch (e) {
        if (kDebugMode) debugPrint('APNS token check failed: $e');
        Future.delayed(Duration(seconds: 5 * attempts), checkAndRegister);
      }
    }
    
    checkAndRegister();
  }

  static Future<void> _ensureLocalReady() async {
    if (_localReady) return;
    const android = AndroidInitializationSettings('@mipmap/ic_launcher');
    const ios = DarwinInitializationSettings();
    await _local.initialize(const InitializationSettings(
      android: android, iOS: ios,
    ));
    _localReady = true;
  }

  /// Clear the app icon badge + dismiss all delivered notifications from the
  /// system tray. Called on cold launch + every time the app returns to the
  /// foreground so iOS doesn't keep a stale "5" next to the icon after the
  /// user has already read those notifications in-app.
  ///
  /// iOS: cancelAll() resets the badge to 0 as a side-effect of removing
  /// delivered notifications from Notification Center.
  /// Android: cancelAll() clears the system tray. Most launchers track badges
  /// per-notification, so this also clears the dot/count on the home screen.
  static Future<void> clearBadge() async {
    try {
      await _ensureLocalReady();
      await _local.cancelAll();
    } catch (e) {
      debugPrint('clearBadge failed: $e');
    }
  }

  static void _showForeground(RemoteMessage msg) {
    final n = msg.notification;
    if (n == null) return;
    _local.show(
      msg.hashCode,
      n.title,
      n.body,
      const NotificationDetails(
        android: AndroidNotificationDetails(
          _channelId, _channelName,
          importance: Importance.high,
          priority: Priority.high,
        ),
        iOS: DarwinNotificationDetails(),
      ),
    );
  }
}
