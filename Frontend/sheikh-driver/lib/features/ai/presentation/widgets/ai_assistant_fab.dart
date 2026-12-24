import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/constants/app_theme.dart';
import '../../../../core/providers/theme_provider.dart';
import 'sg_ai_robot.dart';

/// Screens that put their own content in the bottom-right corner (e.g. the
/// Live Map vehicle card) set this so the bubble steps out of the way.
final aiFabSuppressedProvider = StateProvider<bool>((ref) => false);

/// Floating entry to AI home (complements More menu, not a duplicate route).
///
/// Round brand bubble: SheikhGo robot on a white disc with a teal ring and a
/// green "online" dot. Scales away while [aiFabSuppressedProvider] is set.
class AiAssistantFab extends ConsumerWidget {
  const AiAssistantFab({super.key, this.padded = true, this.size = 58});

  /// Extra bottom/end inset for the Scaffold FAB slot. The draggable bubble
  /// positions itself and passes false.
  final bool padded;

  /// Bubble diameter; the robot and the dot scale with it.
  final double size;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final k = size / 58;
    final hidden = ref.watch(aiFabSuppressedProvider);
    return Padding(
      // Clear section CTAs (Open Map / View All) while scrolling.
      padding: padded
          ? const EdgeInsetsDirectional.only(bottom: 16, end: 2)
          : EdgeInsets.zero,
      child: AnimatedScale(
        scale: hidden ? 0 : 1,
        duration: const Duration(milliseconds: 180),
        curve: Curves.easeOutBack,
        child: IgnorePointer(
          ignoring: hidden,
          child: Semantics(
            button: true,
            label: 'Open SheikhGo AI assistant',
            child: Tooltip(
              message: 'SheikhGo AI',
              child: Material(
                color: Colors.white,
                shape: CircleBorder(
                  side: BorderSide(
                    color: AppColors.primary.withValues(alpha: 0.22),
                    width: 1.5,
                  ),
                ),
                elevation: 6,
                shadowColor: const Color(0x550F172A),
                child: InkWell(
                  customBorder: const CircleBorder(),
                  onTap: () {
                    unawaited(HapticFeedback.lightImpact());
                    unawaited(context.push('/ai'));
                  },
                  child: SizedBox(
                    width: size,
                    height: size,
                    child: Stack(
                      alignment: Alignment.center,
                      children: [
                        SgAiRobot(size: 34 * k),
                        Positioned(
                          top: 9 * k,
                          right: 9 * k,
                          child: Container(
                            width: 11,
                            height: 11,
                            decoration: BoxDecoration(
                              color: const Color(0xFF10B981),
                              shape: BoxShape.circle,
                              border: Border.all(color: Colors.white, width: 2),
                            ),
                          ),
                        ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Where the user parked the AI bubble: which side, and how far down the
/// free area (0 = top, 1 = bottom). Kept in the `prefs` box so it survives
/// restarts.
@immutable
class AiBubblePosition {
  const AiBubblePosition({this.left = false, this.y = 1.0});

  static const prefsKey = 'ai_bubble_position';

  final bool left;
  final double y;

  static AiBubblePosition fromPrefs(Object? raw) {
    if (raw is Map) {
      final y = raw['y'];
      return AiBubblePosition(
        left: raw['side'] == 'left',
        y: y is num ? y.toDouble().clamp(0.0, 1.0) : 1.0,
      );
    }
    return const AiBubblePosition();
  }

  Map<String, Object> toPrefs() => {'side': left ? 'left' : 'right', 'y': y};
}

/// The AI bubble as an overlay the user can drag anywhere over the screen.
///
/// Press and slide to move it; on release it snaps to the nearer side
/// (left / right) at the height where it was dropped, so it can be parked
/// out of the way of whatever the user is looking at. A tap still opens the
/// assistant. Place it in a full-size [Stack] above the page content — the
/// empty area around the bubble lets touches through.
class DraggableAiAssistantBubble extends ConsumerStatefulWidget {
  const DraggableAiAssistantBubble({super.key});

  /// Bubble diameter: smaller on narrow phones (360 dp), where the full-size
  /// one covers a good part of a card.
  static double sizeFor(double width) => width < 380 ? 48 : 58;

  @override
  ConsumerState<DraggableAiAssistantBubble> createState() =>
      _DraggableAiAssistantBubbleState();
}

class _DraggableAiAssistantBubbleState
    extends ConsumerState<DraggableAiAssistantBubble> {
  static const _sideMargin = 12.0;

  /// Lowest resting spot: above a page's own floating button (56 high, 16 from
  /// the edge), so "New zone" and the like stay free.
  static const _bottomMargin = 16.0 + 56 + 12;

  /// Keeps the bubble clear of each page's app bar.
  static const _topClearance = kToolbarHeight + 12;

  late AiBubblePosition _pos;

  /// Top-left while a drag is in progress; null when resting.
  Offset? _drag;

  @override
  void initState() {
    super.initState();
    _pos = AiBubblePosition.fromPrefs(
      ref.read(prefsBoxProvider).get(AiBubblePosition.prefsKey),
    );
  }

  void _save(AiBubblePosition p) {
    try {
      unawaited(
        ref.read(prefsBoxProvider).put(AiBubblePosition.prefsKey, p.toPrefs()),
      );
    } catch (_) {
      // Prefs unavailable (box closed): position just is not remembered.
    }
  }

  @override
  Widget build(BuildContext context) {
    final insets = MediaQuery.paddingOf(context);
    return LayoutBuilder(
      builder: (context, c) {
        final size = DraggableAiAssistantBubble.sizeFor(c.maxWidth);
        final minX = _sideMargin + insets.left;
        final maxX = math.max(
          minX,
          c.maxWidth - size - _sideMargin - insets.right,
        );
        final minY = insets.top + _topClearance;
        final maxY = math.max(
          minY,
          c.maxHeight - size - _bottomMargin - insets.bottom,
        );
        final rest = Offset(
          _pos.left ? minX : maxX,
          minY + _pos.y * (maxY - minY),
        );
        final at = _drag ?? rest;

        return Stack(
          children: [
            AnimatedPositioned(
              // Follow the finger exactly; glide when snapping to a side.
              duration: _drag == null
                  ? const Duration(milliseconds: 220)
                  : Duration.zero,
              curve: Curves.easeOutCubic,
              left: at.dx,
              top: at.dy,
              child: GestureDetector(
                onPanStart: (_) {
                  unawaited(HapticFeedback.selectionClick());
                  setState(() => _drag = rest);
                },
                onPanUpdate: (d) {
                  final cur = _drag ?? rest;
                  setState(() {
                    _drag = Offset(
                      (cur.dx + d.delta.dx).clamp(minX, maxX),
                      (cur.dy + d.delta.dy).clamp(minY, maxY),
                    );
                  });
                },
                onPanEnd: (_) => _drop(c.maxWidth, minY, maxY),
                onPanCancel: () => _drop(c.maxWidth, minY, maxY),
                child: Semantics(
                  hint: 'Drag to move',
                  child: AiAssistantFab(padded: false, size: size),
                ),
              ),
            ),
          ],
        );
      },
    );
  }

  void _drop(double width, double minY, double maxY) {
    final p = _drag;
    if (p == null) return;
    final next = AiBubblePosition(
      left: p.dx + DraggableAiAssistantBubble.sizeFor(width) / 2 < width / 2,
      y: maxY > minY ? ((p.dy - minY) / (maxY - minY)).clamp(0.0, 1.0) : 1.0,
    );
    setState(() {
      _pos = next;
      _drag = null;
    });
    _save(next);
  }
}
