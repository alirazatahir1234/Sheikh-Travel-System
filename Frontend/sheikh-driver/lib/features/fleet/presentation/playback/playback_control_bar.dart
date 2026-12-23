import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../../core/constants/app_theme.dart';

/// One row: playback speed · previous event · play/pause · next event · events.
/// Every target is at least 44 px; the row scales down on narrow phones.
class PlaybackControlBar extends StatelessWidget {
  const PlaybackControlBar({
    super.key,
    required this.playing,
    required this.atEnd,
    required this.speed,
    required this.eventCount,
    required this.onPlayPause,
    required this.onSpeed,
    required this.onPrevEvent,
    required this.onNextEvent,
    required this.onEvents,
  });

  final bool playing;
  final bool atEnd;
  final double speed;
  final int eventCount;
  final VoidCallback onPlayPause;
  final ValueChanged<double> onSpeed;
  final VoidCallback onPrevEvent;
  final VoidCallback onNextEvent;
  final VoidCallback onEvents;

  // History playback for a full trip is hours long at real speed; the fleet
  // review flow needs a fast scrub too. Cover 1× for frame-by-frame review
  // up to 300× for skimming a day of GPS at once.
  static const speeds = <double>[1, 2, 4, 8, 16, 30, 60, 120, 300];

  String get _speedLabel =>
      speed == speed.roundToDouble() ? '${speed.toInt()}×' : '$speed×';

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final compact = MediaQuery.sizeOf(context).width < 360;
    final play = compact ? 56.0 : 62.0;

    Widget square({
      required String tooltip,
      required VoidCallback onTap,
      required Widget child,
      bool outlined = false,
    }) {
      return Tooltip(
        message: tooltip,
        child: Material(
          color: outlined ? p.card : p.chipBg,
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(12),
            side: outlined ? BorderSide(color: p.border) : BorderSide.none,
          ),
          child: InkWell(
            borderRadius: BorderRadius.circular(12),
            onTap: () {
              unawaited(HapticFeedback.selectionClick());
              onTap();
            },
            child: ConstrainedBox(
              constraints: const BoxConstraints(minWidth: 48, minHeight: 44),
              child: Padding(
                padding: const EdgeInsets.symmetric(horizontal: 8),
                child: Center(child: child),
              ),
            ),
          ),
        ),
      );
    }

    final nextSpeed = speeds[(speeds.indexOf(speed) + 1) % speeds.length];
    return Row(
      mainAxisAlignment: MainAxisAlignment.spaceBetween,
      children: [
        square(
          tooltip: 'Playback speed (tap for $nextSpeed×)',
          outlined: true,
          onTap: () => onSpeed(nextSpeed),
          child: Text(
            _speedLabel,
            style: TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w800,
              color: p.textPrimary,
            ),
          ),
        ),
        square(
          tooltip: 'Previous event',
          onTap: onPrevEvent,
          child: Icon(Icons.skip_previous_rounded, color: p.textPrimary),
        ),
        Semantics(
          button: true,
          label: playing ? 'Pause' : (atEnd ? 'Replay' : 'Play'),
          child: Material(
            color: AppColors.primary,
            shape: const CircleBorder(),
            elevation: 4,
            shadowColor: AppColors.primary.withValues(alpha: 0.45),
            child: InkWell(
              customBorder: const CircleBorder(),
              onTap: () {
                unawaited(HapticFeedback.lightImpact());
                onPlayPause();
              },
              child: SizedBox(
                width: play,
                height: play,
                child: Icon(
                  playing
                      ? Icons.pause_rounded
                      : (atEnd
                          ? Icons.replay_rounded
                          : Icons.play_arrow_rounded),
                  color: Colors.white,
                  size: 30,
                ),
              ),
            ),
          ),
        ),
        square(
          tooltip: 'Next event',
          onTap: onNextEvent,
          child: Icon(Icons.skip_next_rounded, color: p.textPrimary),
        ),
        square(
          tooltip: 'Trip events',
          outlined: true,
          onTap: onEvents,
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(Icons.format_list_bulleted_rounded,
                  size: 18, color: p.textPrimary),
              const SizedBox(width: 4),
              Text(
                '$eventCount',
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: FontWeight.w800,
                  color: p.textPrimary,
                ),
              ),
            ],
          ),
        ),
      ],
    );
  }
}
