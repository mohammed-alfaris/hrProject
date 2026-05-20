import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../auth/auth_provider.dart';
import 'leaves_repository.dart';

class LeaveRequestSheet extends ConsumerStatefulWidget {
  const LeaveRequestSheet({super.key});

  @override
  ConsumerState<LeaveRequestSheet> createState() => _LeaveRequestSheetState();
}

class _LeaveRequestSheetState extends ConsumerState<LeaveRequestSheet> {
  String? _typeId;
  DateTime? _start;
  DateTime? _end;
  final _reason = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() { _reason.dispose(); super.dispose(); }

  int get _days {
    if (_start == null || _end == null) return 0;
    return _end!.difference(_start!).inDays + 1;
  }

  Future<void> _submit() async {
    if (_typeId == null || _start == null || _end == null) return;
    setState(() { _busy = true; _error = null; });
    try {
      final fmt = (DateTime d) => DateFormat('yyyy-MM-dd').format(d);
      await ref.read(leavesRepoProvider).submit(
        leaveTypeId: _typeId!,
        startDate: fmt(_start!),
        endDate: fmt(_end!),
        daysRequested: _days.toDouble(),
        reason: _reason.text.trim().isEmpty ? null : _reason.text.trim(),
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      setState(() => _error = _friendlyError(e, L(ref.read(localeProvider))));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// Map server error codes (`{ "error": "OverlappingLeave" }` and friends) to
  /// localized messages. Falls back to the server's raw message if it looks
  /// like a translated string already, then to a generic error.
  String _friendlyError(Object e, L l) {
    if (e is DioException) {
      final data = e.response?.data;
      final raw = (data is Map ? data['error'] : null)?.toString() ?? '';
      switch (raw) {
        case 'OverlappingLeave':
          return l.isAr ? 'يوجد تداخل مع إجازة أخرى' : 'There is an overlap with another leave';
        case 'NoWorkingDaysInRange':
          return l.isAr ? 'الفترة المحددة لا تحتوي على أيام عمل' : 'The selected range has no working days';
        case 'EndDateBeforeStart':
          return l.isAr ? 'تاريخ النهاية لا يمكن أن يكون قبل تاريخ البداية' : 'End date cannot be before start date';
        case 'InsufficientLeaveBalance':
          return l.isAr ? 'رصيد الإجازة غير كافٍ' : 'Insufficient leave balance';
      }
      // Server returns localized strings via the loc[].Value path — surface them as-is.
      if (raw.isNotEmpty && !raw.contains('Exception')) return raw;
      return l.isAr ? 'تعذّر إرسال الطلب. حاول مرة أخرى.' : "Couldn't submit the request. Please try again.";
    }
    return l.isAr ? 'حدث خطأ غير متوقع' : 'An unexpected error occurred';
  }

  @override
  Widget build(BuildContext context) {
    final l = L(ref.watch(localeProvider));
    final types = ref.watch(_leaveTypesProvider);
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.of(context).viewInsets.bottom),
      child: Container(
        padding: const EdgeInsets.fromLTRB(20, 12, 20, 24),
        decoration: const BoxDecoration(color: T.paper, borderRadius: BorderRadius.vertical(top: Radius.circular(20))),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Center(child: Container(width: 40, height: 4, decoration: BoxDecoration(color: T.ink200, borderRadius: BorderRadius.circular(999)))),
            const SizedBox(height: 14),
            Text(l.requestLeave, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 18),

            // Type
            Text(l.leaveType, style: const TextStyle(fontWeight: FontWeight.w600, color: T.ink700, fontSize: 13)),
            const SizedBox(height: 6),
            types.when(
              data: (ts) => Container(
                padding: const EdgeInsets.symmetric(horizontal: 12),
                decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rInput), border: Border.all(color: T.ink200)),
                child: DropdownButton<String>(
                  value: _typeId,
                  isExpanded: true,
                  underline: const SizedBox(),
                  hint: Text(l.leaveType),
                  items: ts.map((t) => DropdownMenuItem(value: t['id'] as String, child: Text(t['name'] as String))).toList(),
                  onChanged: (v) => setState(() => _typeId = v),
                ),
              ),
              loading: () => const LinearProgressIndicator(),
              error: (e, _) => Text(
                l.isAr ? 'تعذّر تحميل أنواع الإجازات' : "Couldn't load leave types",
                style: const TextStyle(color: T.stRedFg, fontSize: 12),
              ),
            ),

            const SizedBox(height: 14),

            // Dates
            Row(children: [
              Expanded(child: _DateField(label: l.startDate, value: _start, onChanged: (v) => setState(() => _start = v))),
              const SizedBox(width: 10),
              Expanded(child: _DateField(label: l.endDate, value: _end, onChanged: (v) => setState(() => _end = v))),
            ]),
            if (_days > 0) Padding(
              padding: const EdgeInsets.only(top: 8),
              child: Text(l.days(_days), style: const TextStyle(color: T.pulseBlue, fontWeight: FontWeight.w600)),
            ),

            const SizedBox(height: 14),
            Text('${l.reason} ${l.optional}', style: const TextStyle(fontWeight: FontWeight.w600, color: T.ink700, fontSize: 13)),
            const SizedBox(height: 6),
            TextField(
              controller: _reason,
              maxLines: 3,
              decoration: InputDecoration(border: OutlineInputBorder(borderRadius: BorderRadius.circular(T.rInput))),
            ),

            if (_error != null) Padding(
              padding: const EdgeInsets.only(top: 10),
              child: Text(_error!, style: const TextStyle(color: T.stRedFg, fontSize: 13)),
            ),

            const SizedBox(height: 16),
            ElevatedButton(
              onPressed: _busy || _typeId == null || _start == null || _end == null || _days <= 0 ? null : _submit,
              child: _busy ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.4, color: Colors.white)) : Text(l.submit),
            ),
          ],
        ),
      ),
    );
  }
}

final _leaveTypesProvider = FutureProvider<List<Map<String, dynamic>>>((ref) => ref.watch(leavesRepoProvider).types());

class _DateField extends StatelessWidget {
  final String label;
  final DateTime? value;
  final void Function(DateTime) onChanged;
  const _DateField({required this.label, required this.value, required this.onChanged});

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      onTap: () async {
        final now = DateTime.now();
        final picked = await showDatePicker(
          context: context,
          initialDate: value ?? now,
          firstDate: DateTime(now.year - 1),
          lastDate: DateTime(now.year + 2),
        );
        if (picked != null) onChanged(picked);
      },
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 14),
        decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rInput), border: Border.all(color: T.ink200)),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(label, style: const TextStyle(color: T.ink500, fontSize: 11)),
            const SizedBox(height: 4),
            Text(value == null ? '—' : DateFormat('yyyy-MM-dd').format(value!), style: const TextStyle(color: T.ink900, fontWeight: FontWeight.w600)),
          ],
        ),
      ),
    );
  }
}
