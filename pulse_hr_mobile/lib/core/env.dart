import 'package:flutter/foundation.dart' show kIsWeb;

class Env {
  /// Base URL for the .NET API.
  ///
  /// For physical Android devices, run `adb reverse tcp:5097 tcp:5097` so the
  /// phone's `localhost:5097` is tunneled to the laptop. Same flag works on
  /// iOS sim, desktop, and web. Android emulator users can change this back to
  /// `10.0.2.2:5097` if they prefer not to use adb reverse.
  static String get apiBaseUrl => 'http://181.215.205.144:5097';
}
