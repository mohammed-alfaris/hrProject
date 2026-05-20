# ----------------------------------------------------------------------------
# PulseHR — release shrinker rules.
# ----------------------------------------------------------------------------
# R8 reads this file in addition to proguard-android-optimize.txt. Anything we
# *don't* keep is at risk of being renamed / stripped, which then blows up at
# runtime through reflection (Flutter plugin channels, GSON parsing, etc.).

# Flutter core — plugins call into these via reflection.
-keep class io.flutter.app.** { *; }
-keep class io.flutter.plugin.**  { *; }
-keep class io.flutter.util.**  { *; }
-keep class io.flutter.view.**  { *; }
-keep class io.flutter.**  { *; }
-keep class io.flutter.plugins.**  { *; }
-keep class io.flutter.embedding.**  { *; }
-dontwarn io.flutter.embedding.**

# Firebase — Messaging registers handlers via class-name lookup.
-keep class com.google.firebase.** { *; }
-keep class com.google.android.gms.** { *; }
-dontwarn com.google.firebase.**
-dontwarn com.google.android.gms.**

# flutter_local_notifications — uses GSON for scheduled-notification payloads.
-keep class com.dexterous.** { *; }
-keepattributes Signature
-keepattributes *Annotation*
-keep class com.google.gson.** { *; }
-keepclassmembers,allowobfuscation class * {
  @com.google.gson.annotations.SerializedName <fields>;
}

# Geolocator / permission_handler — reflective bridge.
-keep class com.baseflow.** { *; }

# mobile_scanner.
-keep class dev.steenbakker.** { *; }

# Riverpod & Dio rely on standard kotlin reflection only — no keeps needed.

# Strip Flutter's BuildConfig / debug-only logging.
-assumenosideeffects class android.util.Log {
    public static *** v(...);
    public static *** d(...);
}
