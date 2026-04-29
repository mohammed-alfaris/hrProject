import 'package:flutter/material.dart';
import '../../core/tokens.dart';

class StatusPill extends StatelessWidget {
  final PillKind kind;
  final String text;
  final bool dot;
  const StatusPill({super.key, required this.kind, required this.text, this.dot = false});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: kind.bg,
        borderRadius: BorderRadius.circular(T.rPill),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (dot) ...[
            Container(width: 6, height: 6, decoration: BoxDecoration(color: kind.fg, shape: BoxShape.circle)),
            const SizedBox(width: 6),
          ],
          Text(text, style: TextStyle(color: kind.fg, fontWeight: FontWeight.w700, fontSize: 11.5)),
        ],
      ),
    );
  }
}
