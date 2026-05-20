import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/error_view.dart';
import '../../shared/widgets/num_text.dart';
import '../auth/auth_provider.dart';
import 'payslip_list_screen.dart';

class PayslipDetailScreen extends ConsumerWidget {
  final int year;
  final int month;
  const PayslipDetailScreen({super.key, required this.year, required this.month});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = L(ref.watch(localeProvider));
    final all = ref.watch(myPayslipsProvider);

    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 16, 20, 100),
      child: all.when(
        data: (rows) {
          final p = rows.firstWhere((x) => x['year'] == year && x['month'] == month, orElse: () => <String, dynamic>{});
          if (p.isEmpty) {
            return Center(child: Text(l.noPayslips));
          }
          final monthName = DateFormat('MMMM yyyy', l.code).format(DateTime(year, month));
          return ListView(children: [
            Row(children: [
              IconButton(icon: const Icon(Icons.arrow_back), onPressed: () => context.go('/payslip')),
              Expanded(child: Text(monthName, style: Theme.of(context).textTheme.headlineMedium)),
            ]),
            const SizedBox(height: 14),

            // Net hero card
            Container(
              padding: const EdgeInsets.all(20),
              decoration: BoxDecoration(
                gradient: const LinearGradient(begin: Alignment.topLeft, end: Alignment.bottomRight, colors: [T.pulseBlue, T.pulseBlueDeep]),
                borderRadius: BorderRadius.circular(T.rCard),
                boxShadow: T.sh3,
              ),
              child: Column(children: [
                Text(l.net, style: const TextStyle(color: Colors.white70, fontSize: 13, fontWeight: FontWeight.w600)),
                const SizedBox(height: 6),
                NumText(_fmtMoney((p['netSalary'] as num).toDouble()), style: const TextStyle(color: Colors.white, fontSize: 36, fontWeight: FontWeight.w800)),
                const SizedBox(height: 4),
                Text(l.jod, style: const TextStyle(color: Colors.white70, fontSize: 13)),
              ]),
            ),
            const SizedBox(height: 16),

            _Row(label: l.gross, value: (p['grossSalary'] as num).toDouble(), color: T.ink900),
            _Row(label: l.sscEmployee, value: -((p['sscEmployeeShare'] as num? ?? 0).toDouble()), color: T.stRedFg),
            _Row(label: l.incomeTax, value: -((p['incomeTax'] as num? ?? 0).toDouble()), color: T.stRedFg),
            const Divider(height: 28),
            _Row(label: l.net, value: (p['netSalary'] as num).toDouble(), color: T.pulseBlue, bold: true),
          ]);
        },
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (e, _) => ErrorView(
          error: e,
          onRetry: () => ref.invalidate(myPayslipsProvider),
        ),
      ),
    );
  }

  String _fmtMoney(double n) => n.toStringAsFixed(2).replaceAllMapped(RegExp(r'(\d)(?=(\d{3})+\.)'), (m) => '${m[1]},');
}

class _Row extends StatelessWidget {
  final String label;
  final double value;
  final Color color;
  final bool bold;
  const _Row({required this.label, required this.value, required this.color, this.bold = false});

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 8),
      child: Row(children: [
        Expanded(child: Text(label, style: TextStyle(fontWeight: bold ? FontWeight.w800 : FontWeight.w500, color: T.ink900, fontSize: bold ? 16 : 14))),
        NumText('${value < 0 ? '-' : ''}${value.abs().toStringAsFixed(2)}', style: TextStyle(color: color, fontWeight: bold ? FontWeight.w800 : FontWeight.w700, fontSize: bold ? 18 : 14)),
      ]),
    );
  }
}
