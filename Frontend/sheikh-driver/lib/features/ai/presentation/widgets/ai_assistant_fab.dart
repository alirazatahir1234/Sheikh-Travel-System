import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'sg_ai_mark.dart';

/// Screens that put their own content in the bottom-right corner (e.g. the
/// zones list with its "Add a zone" button) set this to hide the button.
final aiFabSuppressedProvider = StateProvider<bool>((ref) => false);

/// Floating entry to AI home (complements More menu, not a duplicate route).
/// Shows the same SheikhGo AI mark as the assistant header and chat.
class AiAssistantFab extends ConsumerWidget {
  const AiAssistantFab({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (ref.watch(aiFabSuppressedProvider)) return const SizedBox.shrink();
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
