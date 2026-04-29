import 'package:flutter/material.dart';

/// Wraps numeric text in `Directionality.ltr` with tabular figures, mirrors `.num` from tokens.css.
class NumText extends StatelessWidget {
  final String text;
  final TextStyle? style;
  const NumText(this.text, {super.key, this.style});

  @override
  Widget build(BuildContext context) {
    final base = (style ?? const TextStyle()).copyWith(
      fontFeatures: const [FontFeature.tabularFigures()],
    );
    return Directionality(
      textDirection: TextDirection.ltr,
      child: Text(text, style: base),
    );
  }
}
