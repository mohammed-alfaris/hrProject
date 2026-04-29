import 'package:flutter/material.dart';
import 'package:google_fonts/google_fonts.dart';
import 'tokens.dart';

ThemeData buildTheme(Locale locale) {
  final isAr = locale.languageCode == 'ar';
  // Public Sans for headings; Inter for body. Both fall back to IBM Plex Sans Arabic.
  final body = isAr
      ? GoogleFonts.ibmPlexSansArabicTextTheme()
      : GoogleFonts.interTextTheme();
  final display = isAr ? GoogleFonts.ibmPlexSansArabic() : GoogleFonts.publicSans();

  return ThemeData(
    useMaterial3: true,
    scaffoldBackgroundColor: T.canvas,
    colorScheme: ColorScheme.fromSeed(
      seedColor: T.pulseBlue,
      primary: T.pulseBlue,
      secondary: T.pulseOrange,
      surface: T.paper,
      onSurface: T.ink900,
      brightness: Brightness.light,
    ),
    textTheme: body.copyWith(
      headlineLarge: display.copyWith(fontWeight: FontWeight.w800, color: T.ink900),
      headlineMedium: display.copyWith(fontWeight: FontWeight.w700, color: T.ink900),
      titleLarge: display.copyWith(fontWeight: FontWeight.w700, color: T.ink900, fontSize: 18),
      titleMedium: display.copyWith(fontWeight: FontWeight.w600, color: T.ink900, fontSize: 15),
      labelLarge: display.copyWith(fontWeight: FontWeight.w600, color: T.ink700, fontSize: 13),
      bodyLarge: body.bodyLarge?.copyWith(color: T.ink900),
      bodyMedium: body.bodyMedium?.copyWith(color: T.ink700),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: T.paper,
      contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
      border: OutlineInputBorder(
        borderRadius: BorderRadius.circular(T.rInput),
        borderSide: const BorderSide(color: T.ink200),
      ),
      enabledBorder: OutlineInputBorder(
        borderRadius: BorderRadius.circular(T.rInput),
        borderSide: const BorderSide(color: T.ink200),
      ),
      focusedBorder: OutlineInputBorder(
        borderRadius: BorderRadius.circular(T.rInput),
        borderSide: const BorderSide(color: T.pulseBlue, width: 2),
      ),
      hintStyle: const TextStyle(color: T.ink400),
    ),
    elevatedButtonTheme: ElevatedButtonThemeData(
      style: ElevatedButton.styleFrom(
        backgroundColor: T.pulseBlue,
        foregroundColor: Colors.white,
        elevation: 0,
        minimumSize: const Size(double.infinity, 52),
        textStyle: display.copyWith(fontWeight: FontWeight.w700, fontSize: 16),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(T.rBtn)),
      ),
    ),
  );
}
