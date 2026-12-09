import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'sg_ai_mark.dart';

/// Floating entry to AI home (complements More menu, not a duplicate route).
/// Shows the same SheikhGo AI mark as the assistant header and chat.
class AiAssistantFab extends StatelessWidget {
  const AiAssistantFab({super.key});

  @override
  Widget build(BuildContext context) {
    return Padding(
      // Clear section CTAs (Open Map / View All) while scrolling.
      padding: const EdgeInsetsDirectional.only(bottom: 20, end: 2),
      child: FloatingActionButton(
        heroTag: 'ai_assistant_fab',
        tooltip: 'SheikhGo AI',
        backgroundColor: Colors.white,
        elevation: 4,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
        onPressed: () => context.push('/ai'),
        child: const SgAiMark(size: 38),
      ),
    );
  }
}
