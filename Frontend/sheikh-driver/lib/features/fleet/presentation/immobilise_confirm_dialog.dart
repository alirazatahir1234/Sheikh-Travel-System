import 'package:flutter/material.dart';

import '../../../core/constants/app_theme.dart';
import '../domain/command_safety.dart';

/// What the person confirmed for an Immobilise request.
class ImmobiliseConfirmation {
  const ImmobiliseConfirmation({required this.reason, required this.note});

  final String reason;
  final String note;
}

/// Design page 6: a reason, an optional note and the plate typed out before an
/// engine cut-off is requested. The fingerprint / PIN step still follows.
Future<ImmobiliseConfirmation?> showImmobiliseConfirmDialog(
  BuildContext context, {
  required String plate,
  required bool willBeArmed,
}) {
  return showDialog<ImmobiliseConfirmation>(
    context: context,
    builder: (_) => ImmobiliseConfirmDialog(
      plate: plate,
      willBeArmed: willBeArmed,
    ),
  );
}

class ImmobiliseConfirmDialog extends StatefulWidget {
  const ImmobiliseConfirmDialog({
    super.key,
    required this.plate,
    required this.willBeArmed,
  });

  final String plate;
  final bool willBeArmed;

  @override
  State<ImmobiliseConfirmDialog> createState() =>
      _ImmobiliseConfirmDialogState();
}

class _ImmobiliseConfirmDialogState extends State<ImmobiliseConfirmDialog> {
  String? _reason;
  final _note = TextEditingController();
  final _plate = TextEditingController();

  @override
  void dispose() {
    _note.dispose();
    _plate.dispose();
    super.dispose();
  }

  String? get _problem => immobiliseProblem(
        reason: _reason,
        note: _note.text,
        typedPlate: _plate.text,
        plate: widget.plate,
      );

  @override
  Widget build(BuildContext context) {
    final problem = _problem;
    return AlertDialog(
      title: const Text('Immobilise vehicle?'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              widget.willBeArmed
                  ? 'The vehicle is moving or has no recent position. The '
                      'command is armed and sent once it is slow enough.'
                  : 'The engine is cut off and stays off until you send '
                      'Restore engine.',
              style: const TextStyle(fontSize: 13.5),
            ),
            const SizedBox(height: 6),
            const Text(
              'It may need a second person to approve it.',
              style: TextStyle(fontSize: 12.5, color: Color(0xFF64748B)),
            ),
            const SizedBox(height: 14),
            const Text(
              'Reason',
              style: TextStyle(fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 6),
            Wrap(
              spacing: 8,
              runSpacing: 6,
              children: [
                for (final r in immobiliseReasons)
                  ChoiceChip(
                    key: ValueKey('immobilise-reason-$r'),
                    label: Text(r),
                    selected: _reason == r,
                    onSelected: (_) => setState(() => _reason = r),
                  ),
              ],
            ),
            const SizedBox(height: 10),
            TextField(
              key: const ValueKey('immobilise-note'),
              controller: _note,
              maxLength: 500,
              maxLines: 2,
              decoration: InputDecoration(
                labelText:
                    _reason == 'Other' ? 'Note (required)' : 'Note (optional)',
              ),
              onChanged: (_) => setState(() {}),
            ),
            if (widget.plate.trim().isNotEmpty) ...[
              const SizedBox(height: 4),
              TextField(
                key: const ValueKey('immobilise-plate'),
                controller: _plate,
                textCapitalization: TextCapitalization.characters,
                decoration: InputDecoration(
                  labelText: 'Type ${widget.plate} to confirm',
                ),
                onChanged: (_) => setState(() {}),
              ),
            ],
            if (problem != null) ...[
              const SizedBox(height: 8),
              Text(
                problem,
                style: const TextStyle(fontSize: 12, color: Color(0xFF64748B)),
              ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const ValueKey('immobilise-confirm'),
          style: FilledButton.styleFrom(backgroundColor: AppColors.error),
          onPressed: problem != null
              ? null
              : () => Navigator.pop(
                    context,
                    ImmobiliseConfirmation(
                      reason: _reason!,
                      note: _note.text.trim(),
                    ),
                  ),
          child: Text(widget.willBeArmed ? 'Arm immobilise' : 'Immobilise'),
        ),
      ],
    );
  }
}
