import 'package:flutter/material.dart';
import 'package:flutter_svg/flutter_svg.dart';

class PulseLogo extends StatelessWidget {
  final double size;
  const PulseLogo({super.key, this.size = 56});

  @override
  Widget build(BuildContext context) {
    return SvgPicture.asset('assets/logo.svg', width: size, height: size);
  }
}
