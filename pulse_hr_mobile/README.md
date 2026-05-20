# PulseHR Mobile

Employee self-service Flutter app (Arabic-primary, RTL). Backend:
`https://hr.pulsejo.com/api/v1`. Min Flutter 3.6, Riverpod, go_router, Dio.

## Quick start

```bash
flutter pub get
flutter run --dart-define=API_BASE_URL=https://hr.pulsejo.com/api/v1
```

For local development against a laptop-hosted .NET API:

```bash
# Android emulator (10.0.2.2 = host machine)
flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5097/api/v1

# Physical Android device (after `adb reverse tcp:5097 tcp:5097`)
flutter run --dart-define=API_BASE_URL=http://127.0.0.1:5097/api/v1

# iOS simulator
flutter run --dart-define=API_BASE_URL=http://localhost:5097/api/v1
```

Cleartext HTTP is permitted **only** in debug builds and **only** for the
loopback / emulator hosts above. Release builds reject cleartext entirely.

## First-time setup on a fresh clone

A few files are gitignored because they contain platform secrets or per-machine
config. Generate them once:

1. **Firebase** — needed for push notifications:
   ```bash
   dart pub global activate flutterfire_cli
   flutterfire configure --project=pulsehr-4bb71
   ```
   This writes `lib/firebase_options.dart`, `android/app/google-services.json`,
   and `ios/Runner/GoogleService-Info.plist`. Until it runs, the app launches
   with push disabled (see the `try/catch` in `lib/main.dart`).

2. **Android upload keystore** — needed for Play Store builds:
   ```bash
   keytool -genkey -v -keystore ~/keys/pulse-hr-upload.jks \
       -keyalg RSA -keysize 2048 -validity 10000 -alias pulsehr
   cp android/key.properties.template android/key.properties
   # then edit android/key.properties with the real path + passwords
   ```
   If `android/key.properties` is missing, `flutter run --release` falls back
   to debug signing so local smoke tests still work.

## Building a release APK

```bash
flutter build apk --release \
    --dart-define=API_BASE_URL=https://hr.pulsejo.com/api/v1 \
    --obfuscate \
    --split-debug-info=build/symbols
```

Keep `build/symbols/` around — you need it to symbolicate Crashlytics stack
traces. `--obfuscate` + `--split-debug-info` make the release binary
substantially smaller and harder to reverse-engineer.

For an App Bundle (preferred for Play upload):

```bash
flutter build appbundle --release \
    --dart-define=API_BASE_URL=https://hr.pulsejo.com/api/v1 \
    --obfuscate \
    --split-debug-info=build/symbols
```

## Architecture pointers

- **State**: Riverpod providers in `lib/features/*/`.
- **Networking**: `lib/core/api_client.dart` — single Dio instance, 401 →
  refresh-token mutex, then fall back to forced logout.
- **Token storage**: `lib/core/auth_storage.dart` — tokens in
  `flutter_secure_storage` (Keychain / EncryptedSharedPreferences), profile
  blob in SharedPreferences.
- **Routing**: `lib/core/router.dart` — `go_router` with shell route and a
  `redirect` that bounces unauthenticated users to `/login`.
- **i18n**: `lib/core/l10n.dart` — in-code AR/EN strings. See `lib/NOTE.md`
  for the future migration plan.
