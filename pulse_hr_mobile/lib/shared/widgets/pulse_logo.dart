import 'package:flutter/material.dart';

class PulseLogo extends StatelessWidget {
  final double size;
  const PulseLogo({super.key, this.size = 56});

  @override
  Widget build(BuildContext context) {
    return Image.asset(
      'assets/logo.png',
      width: size,
      height: size,
      fit: BoxFit.contain,
    );
  }
}
