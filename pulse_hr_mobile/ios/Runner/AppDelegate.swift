import Flutter
import UIKit
import UserNotifications

@main
@objc class AppDelegate: FlutterAppDelegate, FlutterImplicitEngineDelegate {
  override func application(
    _ application: UIApplication,
    didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]?
  ) -> Bool {
    // Route foreground notifications through this delegate so iOS will present
    // the banner/sound while the app is active. Without setting this, FCM pushes
    // arriving in foreground are delivered to Dart but never displayed natively.
    // Firebase's AppDelegate proxy still handles APNs token + FCM token wiring.
    UNUserNotificationCenter.current().delegate = self
    return super.application(application, didFinishLaunchingWithOptions: launchOptions)
  }

  // iOS 10+ foreground presentation: show the alert, play sound, update badge
  // even when the app is in the foreground. The Dart side also redisplays via
  // flutter_local_notifications for data-only pushes; both paths are safe to coexist
  // because each FCM message id is presented at most once by the OS.
  override func userNotificationCenter(
    _ center: UNUserNotificationCenter,
    willPresent notification: UNNotification,
    withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void
  ) {
    if #available(iOS 14.0, *) {
      completionHandler([.banner, .list, .sound, .badge])
    } else {
      completionHandler([.alert, .sound, .badge])
    }
  }

  func didInitializeImplicitFlutterEngine(_ engineBridge: FlutterImplicitEngineBridge) {
    GeneratedPluginRegistrant.register(with: engineBridge.pluginRegistry)
  }
}
