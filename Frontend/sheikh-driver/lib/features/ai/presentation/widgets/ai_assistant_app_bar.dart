import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/constants/app_theme.dart';
import '../../../../core/l10n/l10n.dart';
import '../../../../shared/widgets/sg_fit_text.dart';
import '../../../notifications/presentation/notifications_notifier.dart';
import '../../domain/ai_assistant_theme.dart';
import 'sg_ai_robot.dart';

/// SheikhGo AI header: brand mark, name and status line, then [actions].
/// Without [actions] it shows the notifications bell (AI home).
class AiAssistantAppBar extends ConsumerWidget implements PreferredSizeWidget {
  const AiAssistantAppBar({
    super.key,
    this.showStatusStrip = false,
    this.online = true,
    this.thinking = false,
    this.actions,
    this.fallbackBackRoute,
  });

  final bool showStatusStrip;
  final bool online;

  /// Shows the thinking dots in the mark while an answer is being prepared.
  final bool thinking;

  final List<Widget>? actions;

  /// Where Back goes when this screen was opened without a page under it
  /// (deep link). Needed because the chat hides the bottom navigation.
  final String? fallbackBackRoute;

  @override
  Size get preferredSize => const Size.fromHeight(kToolbarHeight + 9);

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final ui = AiUi.of(context);
    final canPop = context.canPop();
    final fallback = fallbackBackRoute;
    final hasLeading = canPop || fallback != null;

    return AppBar(
      backgroundColor: ui.surface,
      surfaceTintColor: Colors.transparent,
      foregroundColor: ui.ink,
      elevation: 0,
      scrolledUnderElevation: 0,
      toolbarHeight: kToolbarHeight + 8,
      centerTitle: false,
      automaticallyImplyLeading: false,
      leading: hasLeading
          ? IconButton(
              tooltip: context.l10n.back,
              icon: const Icon(Icons.arrow_back_rounded),
              onPressed: () {
                if (context.canPop()) {
                  context.pop();
                } else if (fallback != null) {
                  context.go(fallback);
                }
              },
            )
          : null,
      titleSpacing: hasLeading ? 0 : 16,
      title: Row(
        children: [
          SgAiRobot(size: 36, thinking: thinking),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'SheikhGo AI',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 16,
                    fontWeight: FontWeight.w700,
                    letterSpacing: -0.2,
                    color: ui.ink,
                  ),
                ),
                if (showStatusStrip)
                  Row(
                    children: [
                      Container(
                        width: 7,
                        height: 7,
                        decoration: BoxDecoration(
                          color: online ? ui.accent : AppColors.warning,
                          shape: BoxShape.circle,
                        ),
                      ),
                      const SizedBox(width: 6),
                      Flexible(
                        child: SgFitText(
                          minScale: 0.85,
                          child: Text(
                            online
                                ? context.l10n.onlinePoweredBySheikhgoAi
                                : context.l10n.toolsModeSheikhgoAi,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w500,
                              color: ui.muted,
                            ),
                          ),
                        ),
                      ),
                    ],
                  ),
              ],
            ),
          ),
        ],
      ),
      actions: [
        if (actions != null)
          ...actions!
        else
          _NotificationsButton(
            unread:
                ref.watch(unreadNotificationsCountProvider).valueOrNull ?? 0,
          ),
        const SizedBox(width: 12),
      ],
      bottom: PreferredSize(
        preferredSize: const Size.fromHeight(1),
        child: Container(height: 1, color: ui.lineSoft),
      ),
    );
  }
}

/// Outlined square icon button used in the assistant header and composer.
class AiBarButton extends StatelessWidget {
  const AiBarButton({
    super.key,
    required this.icon,
    required this.tooltip,
    required this.onPressed,
    this.active = false,
  });

  final IconData icon;
  final String tooltip;
  final VoidCallback? onPressed;

  /// Filled state, e.g. the microphone while listening.
  final bool active;

  @override
  Widget build(BuildContext context) {
    final ui = AiUi.of(context);
    return Padding(
      padding: const EdgeInsetsDirectional.only(start: 6),
      child: IconButton(
        tooltip: tooltip,
        onPressed: onPressed,
        icon: Icon(icon, size: 20),
        style: IconButton.styleFrom(
          foregroundColor: active ? Colors.white : ui.ink,
          backgroundColor: active ? AppColors.error : ui.card,
          disabledForegroundColor: ui.muted,
          minimumSize: const Size(44, 44),
          fixedSize: const Size(44, 44),
          padding: EdgeInsets.zero,
          side: BorderSide(color: active ? AppColors.error : ui.controlLine),
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(12),
          ),
        ),
      ),
    );
  }
}

class _NotificationsButton extends StatelessWidget {
  const _NotificationsButton({required this.unread});

  final int unread;

  @override
  Widget build(BuildContext context) {
    return Stack(
      clipBehavior: Clip.none,
      alignment: Alignment.center,
      children: [
        AiBarButton(
          icon: Icons.notifications_outlined,
          tooltip: context.l10n.notificationsSection,
          onPressed: () => context.push('/notifications'),
        ),
        if (unread > 0)
          Positioned(
            right: 8,
            top: 8,
            child: Container(
              width: 8,
              height: 8,
              decoration: const BoxDecoration(
                color: AppColors.error,
                shape: BoxShape.circle,
              ),
            ),
          ),
      ],
    );
  }
}
