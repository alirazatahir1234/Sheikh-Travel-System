import 'package:flutter/material.dart';

import 'playback_activity.dart';

/// The trip as one coloured bar (moving / slow / idle / stopped / overspeed)
/// with event ticks above it and a draggable thumb — the scrubber.
class PlaybackActivityBar extends StatelessWidget {
  const PlaybackActivityBar({
    super.key,
    required this.spans,
    required this.ticks,
    required this.fraction,
    required this.onSeek,
    this.onSeekStart,
    this.onSeekEnd,
  });

  final List<PlaybackActivitySpan> spans;
  final List<({double fraction, Color color})> ticks;
  final double fraction;
  final ValueChanged<double> onSeek;
  final VoidCallback? onSeekStart;
  final VoidCallback? onSeekEnd;

  static const _thumb = 22.0;

  @override
  Widget build(BuildContext context) {
    final f = fraction.clamp(0.0, 1.0);
    return Semantics(
      slider: true,
      label: 'Trip timeline',
      value: '${(f * 100).round()}%',
      increasedValue: '${((f + 0.05).clamp(0.0, 1.0) * 100).round()}%',
      decreasedValue: '${((f - 0.05).clamp(0.0, 1.0) * 100).round()}%',
      onIncrease: () => onSeek((f + 0.05).clamp(0.0, 1.0)),
      onDecrease: () => onSeek((f - 0.05).clamp(0.0, 1.0)),
      child: LayoutBuilder(
        builder: (context, c) {
          // Inset the track by half a thumb so the ends stay reachable.
          final track = c.maxWidth - _thumb;
          void seekAt(double dx) =>
              onSeek(((dx - _thumb / 2) / track).clamp(0.0, 1.0));
          return GestureDetector(
            behavior: HitTestBehavior.opaque,
            onTapDown: (d) {
              onSeekStart?.call();
              seekAt(d.localPosition.dx);
              onSeekEnd?.call();
            },
            onHorizontalDragStart: (d) {
              onSeekStart?.call();
              seekAt(d.localPosition.dx);
            },
            onHorizontalDragUpdate: (d) => seekAt(d.localPosition.dx),
            onHorizontalDragEnd: (_) => onSeekEnd?.call(),
            // 44 px tall hit area around a slim bar.
            child: SizedBox(
              height: 44,
              child: Stack(
                clipBehavior: Clip.none,
                children: [
                  for (final t in ticks)
                    Positioned(
                      left: _thumb / 2 + t.fraction * track - 1.5,
                      top: 9,
                      child: Container(width: 3, height: 6, color: t.color),
                    ),
                  Positioned(
                    left: _thumb / 2,
                    right: _thumb / 2,
                    top: 17,
                    height: 10,
                    child: ClipRRect(
                      borderRadius: BorderRadius.circular(5),
                      child: Stack(
                        children: [
                          Container(color: const Color(0xFFE2E8F0)),
                          for (final s in spans)
                            Positioned(
                              left: s.startFraction * track,
                              width: ((s.endFraction - s.startFraction) * track)
                                  .clamp(1.0, track),
                              top: 0,
                              bottom: 0,
                              child: ColoredBox(
                                color: playbackActivityColor(s.activity),
                              ),
                            ),
                          // Dim what is still ahead of the playhead.
                          Positioned(
                            left: f * track,
                            right: 0,
                            top: 0,
                            bottom: 0,
                            child: ColoredBox(
                              color: Colors.white.withValues(alpha: 0.45),
                            ),
                          ),
                        ],
                      ),
                    ),
                  ),
                  Positioned(
                    left: f * track,
                    top: 11,
                    child: Container(
                      width: _thumb,
                      height: _thumb,
                      decoration: BoxDecoration(
                        color: Colors.white,
                        shape: BoxShape.circle,
                        border: Border.all(
                          color: const Color(0xFF0F172A),
                          width: 3,
                        ),
                        boxShadow: const [
                          BoxShadow(
                            color: Color(0x4D0F172A),
                            blurRadius: 6,
                            offset: Offset(0, 2),
                          ),
                        ],
                      ),
                    ),
                  ),
                ],
              ),
            ),
          );
        },
      ),
    );
  }
}
