import 'package:flutter/material.dart';

import '../domain/work_order_stages.dart';

/// What the stage gate is missing, as the server said it.
Future<void> showStageGateDialog(BuildContext context, StageGateRefusal refusal) {
  return showDialog<void>(
    context: context,
    builder: (ctx) => AlertDialog(
      title: const Text('Not ready to move on'),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (refusal.missing.isEmpty) Text(refusal.message),
          for (final m in refusal.missing)
            Padding(
              padding: const EdgeInsets.only(bottom: 6),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [const Text('•  '), Expanded(child: Text(m))],
              ),
            ),
          const SizedBox(height: 8),
          const Text(
            'Finish these on the work order in the web app, then try again.',
            style: TextStyle(fontSize: 12.5, color: Color(0xFF64748B)),
          ),
        ],
      ),
      actions: [TextButton(onPressed: () => Navigator.pop(ctx), child: const Text('OK'))],
    ),
  );
}

/// Asks why the work order is cancelled; null when the person backs out.
Future<String?> askCancelReason(BuildContext context) {
  final controller = TextEditingController();
  return showDialog<String>(
    context: context,
    builder: (ctx) => StatefulBuilder(
      builder: (ctx, setState) => AlertDialog(
        title: const Text('Cancel this work order?'),
        content: TextField(
          key: const ValueKey('cancel-reason'),
          controller: controller,
          maxLength: 500,
          decoration: const InputDecoration(labelText: 'Why?'),
          onChanged: (_) => setState(() {}),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx), child: const Text('Keep it')),
          FilledButton(
            onPressed: controller.text.trim().isEmpty ? null : () => Navigator.pop(ctx, controller.text.trim()),
            child: const Text('Cancel work order'),
          ),
        ],
      ),
    ),
  ).whenComplete(controller.dispose);
}
