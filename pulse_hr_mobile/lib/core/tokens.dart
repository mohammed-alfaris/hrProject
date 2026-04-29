import 'package:flutter/material.dart';

/// Design tokens — 1:1 port of `tokens.css` from the Claude Design bundle.
class T {
  // Brand
  static const pulseBlue = Color(0xFF0047CC);
  static const pulseBlueDeep = Color(0xFF002F8A);
  static const pulseBlue50 = Color(0xFFEAF1FE);
  static const pulseBlue100 = Color(0xFFD4E2FD);
  static const pulseBlue900 = Color(0xFF001E5C);

  static const pulseOrange = Color(0xFFFF5722);
  static const pulseOrange50 = Color(0xFFFFF1EC);
  static const pulsePeach = Color(0xFFFFC9B0);
  static const pulsePeach50 = Color(0xFFFFE9DD);

  // Neutrals
  static const ink900 = Color(0xFF0E1430);
  static const ink700 = Color(0xFF2A3357);
  static const ink500 = Color(0xFF5A6385);
  static const ink400 = Color(0xFF8A92AE);
  static const ink300 = Color(0xFFB6BCD1);
  static const ink200 = Color(0xFFDDE0EC);
  static const ink100 = Color(0xFFEEF0F7);
  static const ink50 = Color(0xFFF6F7FB);
  static const paper = Color(0xFFFFFFFF);
  static const canvas = Color(0xFFF4F6FB);

  // Status (admin parity)
  static const stGreenFg = Color(0xFF1B6D24);
  static const stGreenBg = Color(0xFFDCF3DF);
  static const stYellowFg = Color(0xFF8A6300);
  static const stYellowBg = Color(0xFFFFF1C4);
  static const stOrangeFg = Color(0xFFB14A00);
  static const stOrangeBg = Color(0xFFFFE2D0);
  static const stRedFg = Color(0xFFB3261E);
  static const stRedBg = Color(0xFFFFD9D6);
  static const stPurpleFg = Color(0xFF5B3FBF);
  static const stPurpleBg = Color(0xFFE7E0FF);

  // Geometry
  static const rCard = 16.0;
  static const rInput = 12.0;
  static const rBtn = 24.0;
  static const rPill = 999.0;

  // Shadows
  static const sh1 = [BoxShadow(color: Color(0x0A0E1430), blurRadius: 2, offset: Offset(0, 1))];
  static const sh2 = [
    BoxShadow(color: Color(0x0F0E1430), blurRadius: 14, offset: Offset(0, 4)),
    BoxShadow(color: Color(0x0A0E1430), blurRadius: 2, offset: Offset(0, 1)),
  ];
  static const sh3 = [
    BoxShadow(color: Color(0x2E0047CC), blurRadius: 32, offset: Offset(0, 12)),
    BoxShadow(color: Color(0x1A0047CC), blurRadius: 6, offset: Offset(0, 2)),
  ];
}

/// 5-state attendance pill kinds — mirror admin web.
enum PillKind { present, withinGrace, late, exceeded, lateAndExceeded, onLeave, absent, dailyLate }

extension PillKindColors on PillKind {
  Color get fg => switch (this) {
        PillKind.present => T.stGreenFg,
        PillKind.withinGrace => T.stYellowFg,
        PillKind.late => T.stOrangeFg,
        PillKind.exceeded => T.stRedFg,
        PillKind.lateAndExceeded => T.stPurpleFg,
        PillKind.onLeave => T.pulseBlue,
        PillKind.absent => T.stOrangeFg,
        PillKind.dailyLate => T.stRedFg,
      };
  Color get bg => switch (this) {
        PillKind.present => T.stGreenBg,
        PillKind.withinGrace => T.stYellowBg,
        PillKind.late => T.stOrangeBg,
        PillKind.exceeded => T.stRedBg,
        PillKind.lateAndExceeded => T.stPurpleBg,
        PillKind.onLeave => T.pulseBlue50,
        PillKind.absent => T.stOrangeBg,
        PillKind.dailyLate => T.stRedBg,
      };
}
