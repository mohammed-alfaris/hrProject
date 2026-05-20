import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/error_view.dart';
import '../../shared/widgets/num_text.dart';
import '../auth/auth_provider.dart';
import '../employees/employee_repository.dart';

final myPayslipsProvider = FutureProvider<List<Map<String, dynamic>>>((ref) {
  ref.watch(sessionProvider);
  return ref.watch(employeeRepoProvider).myPayslipHistory();
});

class PayslipListScreen extends ConsumerWidget {
  const PayslipListScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = L(ref.watch(localeProvider));
    final pays = ref.watch(myPayslipsProvider);
    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 16, 20, 0),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(l.payslipTitle, style: Theme.of(context).textTheme.headlineMedium),
          const SizedBox(height: 14),
          Expanded(child: pays.when(
            data: (rows) {
              if (rows.isEmpty) return Center(child: Text(l.noPayslips, style: const TextStyle(color: T.ink500)));
              rows.sort((a, b) {
                final ay = a['year'] as int; final am = a['month'] as int;
                final by = b['year'] as int; final bm = b['month'] as int;
                if (ay != by) return by.compareTo(ay);
                return bm.compareTo(am);
              });
              return ListView.separated(
                padding: const EdgeInsets.only(bottom: 100),
                itemCount: rows.length,
                separatorBuilder: (_, __) => const SizedBox(height: 8),
                itemBuilder: (_, i) {
                  final p = rows[i];
                  final year = p['year'] as int;
                  final month = p['month'] as int;
                  final monthName = DateFormat('MMMM yyyy', l.code).format(DateTime(year, month));
                  final net = (p['netSalary'] as num).toDouble();
                  return InkWell(
                    onTap: () => context.go('/payslip/$year/$month'),
                    borderRadius: BorderRadius.circular(T.rCard),
                    child: Container(
                      padding: const EdgeInsets.all(14),
                      decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rCard), boxShadow: T.sh1, border: Border.all(color: T.ink100)),
                      child: Row(children: [
                        Container(
                          width: 42, height: 42,
                          decoration: BoxDecoration(color: T.pulseBlue50, borderRadius: BorderRadius.circular(10)),
                          alignment: Alignment.center,
                          child: const Icon(Icons.receipt_long, color: T.pulseBlue),
                        ),
                        const SizedBox(width: 12),
                        Expanded(child: Text(monthName, style: const TextStyle(fontWeight: FontWeight.w700, color: T.ink900, fontSize: 15))),
                        Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
                          NumText(_fmtMoney(net), style: const TextStyle(fontWeight: FontWeight.w800, color: T.pulseBlue, fontSize: 17)),
                          Text(l.jod, style: const TextStyle(color: T.ink400, fontSize: 11)),
                        ]),
                        const Icon(Icons.chevron_right, color: T.ink300),
                      ]),
                    ),
                  );
                },
              );
            },
            loading: () => const Center(child: CircularProgressIndicator()),
            error: (e, _) => ErrorView(
              error: e,
              onRetry: () => ref.invalidate(myPayslipsProvider),
            ),
          )),
        ],
      ),
    );
  }

  String _fmtMoney(double n) => n.toStringAsFixed(2).replaceAllMapped(RegExp(r'(\d)(?=(\d{3})+\.)'), (m) => '${m[1]},');
}
