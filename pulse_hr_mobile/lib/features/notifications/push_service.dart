import 'dart:io' show Platform;
import 'package:dio/dio.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';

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
    debugPrint('FCM background: ${msg.messageId} ${msg.notification?.title}');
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
        debugPrint('FCM permission denied — skipping token registration');
        return;
      }

      // 2. Fetch + send the token.
      final token = await FirebaseMessaging.instance.getToken();
      if (token == null) {
        debugPrint('FCM getToken returned null');
        return;
      }
      await _postToken(dio, token);

      // 3. Re-register on rotation.
      FirebaseMessaging.instance.onTokenRefresh.listen((t) => _postToken(dio, t));

      // 4. Foreground messages → show via local notifications plugin so the
      //    user actually sees something (FCM by itself doesn't display while
      //    the app is in focus).
      await _ensureLocalReady();
      FirebaseMessaging.onMessage.listen(_showForeground);
    } catch (e, st) {
      debugPrint('PushService.registerToken failed: $e\n$st');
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
      debugPrint('POST /me/device-tokens failed: $e');
    }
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
