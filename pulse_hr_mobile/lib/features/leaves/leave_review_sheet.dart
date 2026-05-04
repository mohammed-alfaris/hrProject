import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/l10n.dart';
import '../../core/tokens.dart';
import '../../shared/widgets/num_text.dart';
import '../auth/auth_provider.dart';
import 'leaves_repository.dart';

/// Approver bottom sheet — shows leave request details with Approve / Reject buttons.
class LeaveReviewSheet extends ConsumerStatefulWidget {
  final Map<String, dynamic> request;
  const LeaveReviewSheet({super.key, required this.request});

  @override
  ConsumerState<LeaveReviewSheet> createState() => _LeaveReviewSheetState();
}

class _LeaveReviewSheetState extends ConsumerState<LeaveReviewSheet> {
  bool _busy = false;
  String? _error;
  bool _showRejectForm = false;
  final _rejectNote = TextEditingController();

  @override
  void dispose() { _rejectNote.dispose(); super.dispose(); }

  Future<void> _approve() async {
    setState(() { _busy = true; _error = null; });
    try {
      await ref.read(leavesRepoProvider).approve(widget.request['id'] as String);
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      setState(() => _error = e.toString().replaceAll('Exception: ', ''));
    } finally { if (mounted) setState(() => _busy = false); }
  }

  Future<void> _reject() async {
    setState(() { _busy = true; _error = null; });
    try {
      await ref.read(leavesRepoProvider).reject(
        widget.request['id'] as String,
        note: _rejectNote.text.trim().isEmpty ? null : _rejectNote.text.trim(),
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      setState(() => _error = e.toString().replaceAll('Exception: ', ''));
    } finally { if (mounted) setState(() => _busy = false); }
  }

  @override
  Widget build(BuildContext context) {
    final l = L(ref.watch(localeProvider));
    final r = widget.request;
    final name = (r['employeeName'] as String?) ?? '';
    final type = r['leaveType']?['name'] as String? ?? '';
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
            const SizedBox(height: 12),

            // Header
            Row(children: [
              CircleAvatar(radius: 22, backgroundColor: T.pulseBlue, child: Text(name.isEmpty ? '?' : name.substring(0, 1), style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700))),
              const SizedBox(width: 12),
              Expanded(child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(name, style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 16, color: T.ink900)),
                  const SizedBox(height: 2),
                  NumText('${r['startDate']} → ${r['endDate']}', style: const TextStyle(color: T.ink500, fontSize: 12.5)),
                ],
              )),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                decoration: BoxDecoration(color: T.pulseBlue50, borderRadius: BorderRadius.circular(T.rPill)),
                child: NumText(l.days(r['daysRequested'] ?? 0), style: const TextStyle(color: T.pulseBlue, fontWeight: FontWeight.w700, fontSize: 12.5)),
              ),
            ]),

            const SizedBox(height: 12),

            // Type chip
            Row(children: [
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
                decoration: BoxDecoration(color: T.ink50, borderRadius: BorderRadius.circular(T.rPill)),
                child: Text(type, style: const TextStyle(color: T.ink700, fontWeight: FontWeight.w600, fontSize: 12.5)),
              ),
            ]),

            if ((r['reason'] as String?)?.isNotEmpty == true) ...[
              const SizedBox(height: 12),
              Container(
                padding: const EdgeInsets.all(12),
                decoration: BoxDecoration(color: T.ink50, borderRadius: BorderRadius.circular(T.rCard)),
                child: Text(r['reason'] as String, style: const TextStyle(color: T.ink700)),
              ),
            ],

            const SizedBox(height: 16),

            // Reject form
            if (_showRejectForm) ...[
              Text(l.earlyLeaveRejectNote, style: const TextStyle(color: T.ink700, fontWeight: FontWeight.w600, fontSize: 13)),
              const SizedBox(height: 6),
              TextField(controller: _rejectNote, maxLines: 2, decoration: InputDecoration(border: OutlineInputBorder(borderRadius: BorderRadius.circular(T.rInput)), hintText: l.earlyLeaveRejectNoteHint)),
              const SizedBox(height: 8),
            ],

            if (_error != null) Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Text(_error!, style: const TextStyle(color: T.stRedFg, fontSize: 13)),
            ),

            // Buttons
            Row(children: [
              Expanded(child: OutlinedButton.icon(
                onPressed: _busy ? null : () {
                  if (_showRejectForm) _reject();
                  else setState(() => _showRejectForm = true);
                },
                icon: const Icon(Icons.close, color: T.stRedFg),
                label: Text(l.earlyLeaveReject, style: const TextStyle(color: T.stRedFg)),
                style: OutlinedButton.styleFrom(side: const BorderSide(color: T.stRedFg), padding: const EdgeInsets.symmetric(vertical: 14), shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(T.rBtn))),
              )),
              const SizedBox(width: 10),
              Expanded(child: ElevatedButton.icon(
                onPressed: _busy || _showRejectForm ? null : _approve,
                icon: const Icon(Icons.check),
                label: Text(l.earlyLeaveApprove),
              )),
            ]),
          ],
        ),
      ),
    );
  }
}
