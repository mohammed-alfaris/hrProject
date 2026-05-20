class Env {
  /// Base URL for the .NET API. Defaults to the production host but can be
  /// overridden at build time:
  ///
  ///   flutter build apk --dart-define=API_BASE_URL=https://hr.pulsejo.com/api/v1
  ///
  /// For local dev against a laptop, pass e.g.
  /// `--dart-define=API_BASE_URL=http://10.0.2.2:5097/api/v1` on the Android
  /// emulator (and `adb reverse tcp:5097 tcp:5097` for a physical device).
  ///
  /// Note: production must remain HTTPS — cleartext traffic is blocked by the
  /// release network-security-config.
  static const String apiBaseUrl = String.fromEnvironment(
    'API_BASE_URL',
    defaultValue: 'https://hr.pulsejo.com/api/v1',
  );
}
