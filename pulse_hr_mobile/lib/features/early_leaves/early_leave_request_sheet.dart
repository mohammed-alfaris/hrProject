import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../auth/auth_provider.dart';
import 'early_leave_repository.dart';

class EarlyLeaveRequestSheet extends ConsumerStatefulWidget {
  const EarlyLeaveRequestSheet({super.key});

  @override
  ConsumerState<EarlyLeaveRequestSheet> createState() => _EarlyLeaveRequestSheetState();
}

enum _LeaveKind { personal, work }

class _EarlyLeaveRequestSheetState extends ConsumerState<EarlyLeaveRequestSheet> {
  DateTime _date = DateTime.now();
  TimeOfDay? _start;
  TimeOfDay? _end;
  _LeaveKind _kind = _LeaveKind.personal;
  final _reason = TextEditingController();
  bool _busy = false;
  String? _error;

  static const int maxMin = 180;

  @override
  void dispose() { _reason.dispose(); super.dispose(); }

  int get _minutes {
    if (_start == null || _end == null) return 0;
    final s = _start!.hour * 60 + _start!.minute;
    final e = _end!.hour * 60 + _end!.minute;
    return e - s;
  }

  bool get _valid => _start != null && _end != null && _minutes > 0 && _minutes <= maxMin;

  Future<void> _submit() async {
    if (!_valid) return;
    setState(() { _busy = true; _error = null; });
    try {
      final fmtT = (TimeOfDay t) => '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}:00';
      await ref.read(earlyLeaveRepoProvider).submit(
        date: DateFormat('yyyy-MM-dd').format(_date),
        startTime: fmtT(_start!),
        endTime: fmtT(_end!),
        reason: _reason.text.trim().isEmpty ? null : _reason.text.trim(),
        kind: _kind == _LeaveKind.work ? 'Work' : 'Personal',
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      setState(() => _error = e.toString().replaceAll('Exception: ', ''));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l = L(ref.watch(localeProvider));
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
            Text(l.earlyLeaveSubmitTitle, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 4),
            Text(
              _kind == _LeaveKind.personal
                  ? l.earlyLeaveDeductsAnnual
                  : (l.isAr ? 'مغادرة عمل: لا تخصم من الرصيد' : 'Work outing: does not deduct from balance'),
              style: const TextStyle(color: T.ink500, fontSize: 12),
            ),
            const SizedBox(height: 14),

            // Kind picker (Personal / Work)
            Container(
              padding: const EdgeInsets.all(4),
              decoration: BoxDecoration(color: T.ink50, borderRadius: BorderRadius.circular(T.rPill)),
              child: Row(children: [
                _kindChip(label: l.isAr ? 'شخصية' : 'Personal', selected: _kind == _LeaveKind.personal,
                    onTap: () => setState(() => _kind = _LeaveKind.personal)),
                _kindChip(label: l.isAr ? 'عمل' : 'Work', selected: _kind == _LeaveKind.work,
                    onTap: () => setState(() => _kind = _LeaveKind.work)),
              ]),
            ),
            const SizedBox(height: 14),

            // Date
            _LabeledField(label: l.earlyLeaveDate, child: GestureDetector(
              onTap: () async {
                final now = DateTime.now();
                final picked = await showDatePicker(context: context, initialDate: _date, firstDate: now.subtract(const Duration(days: 7)), lastDate: now.add(const Duration(days: 60)));
                if (picked != null) setState(() => _date = picked);
              },
              child: _FieldBox(text: DateFormat('yyyy-MM-dd').format(_date)),
            )),

            const SizedBox(height: 12),
            Row(children: [
              Expanded(child: _LabeledField(label: l.earlyLeaveStartTime, child: GestureDetector(
                onTap: () async {
                  final t = await showTimePicker(context: context, initialTime: _start ?? const TimeOfDay(hour: 13, minute: 0));
                  if (t != null) setState(() => _start = t);
                },
                child: _FieldBox(text: _start == null ? '—' : _fmtTod(_start!)),
              ))),
              const SizedBox(width: 10),
              Expanded(child: _LabeledField(label: l.earlyLeaveEndTime, child: GestureDetector(
                onTap: () async {
                  final t = await showTimePicker(context: context, initialTime: _end ?? const TimeOfDay(hour: 14, minute: 0));
                  if (t != null) setState(() => _end = t);
                },
                child: _FieldBox(text: _end == null ? '—' : _fmtTod(_end!)),
              ))),
            ]),

            const SizedBox(height: 8),
            if (_minutes > 0) Container(
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
              decoration: BoxDecoration(color: _minutes > maxMin ? T.stRedBg : T.pulseBlue50, borderRadius: BorderRadius.circular(T.rPill)),
              child: Row(mainAxisAlignment: MainAxisAlignment.center, children: [
                Icon(_minutes > maxMin ? Icons.warning_amber_rounded : Icons.timer_outlined, size: 16, color: _minutes > maxMin ? T.stRedFg : T.pulseBlue),
                const SizedBox(width: 6),
                Text('${l.earlyLeaveDuration}: ${_minutes > 0 ? l.minutes(_minutes) : '—'}',
                    style: TextStyle(color: _minutes > maxMin ? T.stRedFg : T.pulseBlue, fontWeight: FontWeight.w700, fontSize: 12.5)),
              ]),
            ),
            if (_minutes > maxMin) Padding(
              padding: const EdgeInsets.only(top: 4),
              child: Text(l.earlyLeaveMinutesCap(maxMin), style: const TextStyle(color: T.stRedFg, fontSize: 12)),
            ),

            const SizedBox(height: 12),
            _LabeledField(label: '${l.earlyLeaveReason} ${l.optional}', child: TextField(
              controller: _reason,
              maxLines: 2,
              decoration: InputDecoration(border: OutlineInputBorder(borderRadius: BorderRadius.circular(T.rInput))),
            )),

            if (_error != null) Padding(
              padding: const EdgeInsets.only(top: 10),
              child: Text(_error!, style: const TextStyle(color: T.stRedFg, fontSize: 13)),
            ),

            const SizedBox(height: 16),
            ElevatedButton(
              onPressed: _busy || !_valid ? null : _submit,
              child: _busy ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.4, color: Colors.white)) : Text(l.submit),
            ),
          ],
        ),
      ),
    );
  }

  String _fmtTod(TimeOfDay t) => '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}';

  Widget _kindChip({required String label, required bool selected, required VoidCallback onTap}) {
    return Expanded(
      child: GestureDetector(
        onTap: onTap,
        child: Container(
          padding: const EdgeInsets.symmetric(vertical: 8),
          alignment: Alignment.center,
          decoration: BoxDecoration(
            color: selected ? T.paper : Colors.transparent,
            borderRadius: BorderRadius.circular(T.rPill),
            boxShadow: selected ? T.sh1 : null,
          ),
          child: Text(label, style: TextStyle(
            color: selected ? T.ink900 : T.ink500,
            fontWeight: FontWeight.w700,
            fontSize: 13,
          )),
        ),
      ),
    );
  }
}

class _LabeledField extends StatelessWidget {
  final String label;
  final Widget child;
  const _LabeledField({required this.label, required this.child});

  @override
  Widget build(BuildContext context) {
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Text(label, style: const TextStyle(color: T.ink700, fontWeight: FontWeight.w600, fontSize: 13)),
      const SizedBox(height: 6),
      child,
    ]);
  }
}

class _FieldBox extends StatelessWidget {
  final String text;
  const _FieldBox({required this.text});

  @override
  Widget build(BuildContext context) {
    return Container(
      height: 48,
      padding: const EdgeInsets.symmetric(horizontal: 12),
      alignment: AlignmentDirectional.centerStart,
      decoration: BoxDecoration(color: T.paper, borderRadius: BorderRadius.circular(T.rInput), border: Border.all(color: T.ink200)),
      child: Text(text, style: const TextStyle(color: T.ink900, fontWeight: FontWeight.w600)),
    );
  }
}
