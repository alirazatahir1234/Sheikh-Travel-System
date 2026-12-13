import 'dart:math' as math;

import 'package:flutter/material.dart';

import '../../../../core/constants/app_theme.dart';
import '../../domain/fleet_models.dart';
import 'playback_helpers.dart';
import '../../../../core/l10n/l10n.dart';

/// Speed over the trip, x by time, with the overspeed line and a cursor that
/// follows playback. Tap or drag anywhere to seek there.
class PlaybackSpeedChart extends StatelessWidget {
  const PlaybackSpeedChart({
    super.key,
    required this.points,
    required this.cursorFraction,
    required this.overspeedKmh,
    required this.onSeek,
    this.onSeekStart,
    this.onSeekEnd,
    this.height = 76,
  });

  final List<HistoryReplayPoint> points;
  final double cursorFraction;
  final double overspeedKmh;
  final ValueChanged<double> onSeek;
  final VoidCallback? onSeekStart;
  final VoidCallback? onSeekEnd;
  final double height;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    if (points.length < 2) return const SizedBox.shrink();
    final maxSpeed = points.fold<double>(0, (m, e) => math.max(m, e.speedKmh));
    // Keep the limit line on the chart even on a slow trip.
    final top = math.max(maxSpeed, overspeedKmh) * 1.12;

    return Semantics(
      label: 'Speed graph. Max ${maxSpeed.toStringAsFixed(0)} km/h. '
          'Drag to seek.',
      child: LayoutBuilder(
        builder: (context, c) {
          void seekAt(double dx) => onSeek((dx / c.maxWidth).clamp(0.0, 1.0));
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
            child: Container(
              height: height,
              decoration: BoxDecoration(
                color: p.surface,
                borderRadius: BorderRadius.circular(12),
                border: Border.all(color: p.border),
              ),
              child: ClipRRect(
                borderRadius: BorderRadius.circular(12),
                child: Stack(
                  children: [
                    Positioned.fill(
                      child: CustomPaint(
                        painter: _SpeedPainter(
                          points: points,
                          top: top <= 0 ? 1 : top,
                          limit: overspeedKmh,
                          cursor: cursorFraction.clamp(0.0, 1.0),
                          line: AppColors.primary,
                          cursorColor: const Color(0xFF2563EB),
                        ),
                      ),
                    ),
                    Positioned(
                      left: 8,
                      top: 5,
                      child: Text(
                        context.l10n.speed,
                        style: TextStyle(
                          fontSize: 10,
                          fontWeight: FontWeight.w700,
                          color: p.textMuted,
                        ),
                      ),
                    ),
                    Positioned(
                      right: 8,
                      top: 5,
                      child: Text(
                        context.l10n.playbackSpeedLimit(
                          overspeedKmh.toStringAsFixed(0),
                        ),
                        style: const TextStyle(
                          fontSize: 10,
                          fontWeight: FontWeight.w700,
                          color: Color(0xFFDC2626),
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ),
          );
        },
      ),
    );
  }
}

class _SpeedPainter extends CustomPainter {
  _SpeedPainter({
    required this.points,
    required this.top,
    required this.limit,
    required this.cursor,
    required this.line,
    required this.cursorColor,
  });

  final List<HistoryReplayPoint> points;
  final double top;
  final double limit;
  final double cursor;
  final Color line;
  final Color cursorColor;

  @override
  void paint(Canvas canvas, Size size) {
    final t0 = points.first.timestamp;
    final totalMs =
        points.last.timestamp.difference(t0).inMilliseconds.toDouble();
    if (totalMs <= 0) return;
    const padTop = 20.0;
    const padBottom = 4.0;
    final h = size.height - padTop - padBottom;
    double y(double v) => padTop + h - (v / top).clamp(0.0, 1.0) * h;

    // One sample per pixel column is plenty; keeps long trips cheap to paint.
    final step = math.max(1, (points.length / size.width).floor());
    final path = Path();
    var first = true;
    for (var i = 0; i < points.length; i += step) {
      final pt = points[i];
      final x =
          pt.timestamp.difference(t0).inMilliseconds / totalMs * size.width;
      if (first) {
        path.moveTo(x, y(pt.speedKmh));
        first = false;
      } else {
        path.lineTo(x, y(pt.speedKmh));
      }
    }
    path.lineTo(size.width, y(points.last.speedKmh));

    final area = Path.from(path)
      ..lineTo(size.width, size.height)
      ..lineTo(0, size.height)
      ..close();
    canvas.drawPath(area, Paint()..color = line.withValues(alpha: 0.12));
    canvas.drawPath(
      path,
      Paint()
        ..color = line
        ..style = PaintingStyle.stroke
        ..strokeWidth = 2
        ..strokeJoin = StrokeJoin.round,
    );

    // Dashed overspeed line.
    final ly = y(limit);
    final dash = Paint()
      ..color = const Color(0xFFFCA5A5)
      ..strokeWidth = 1;
    for (double x = 0; x < size.width; x += 8) {
      canvas.drawLine(
          Offset(x, ly), Offset(math.min(x + 4, size.width), ly), dash);
    }

    // Cursor.
    final cx = cursor * size.width;
    canvas.drawLine(
      Offset(cx, 0),
      Offset(cx, size.height),
      Paint()
        ..color = cursorColor
        ..strokeWidth = 2,
    );
    final idx = indexForTimestamp(
      points,
      t0.add(Duration(milliseconds: (cursor * totalMs).round())),
    );
    canvas.drawCircle(
        Offset(cx, y(points[idx].speedKmh)), 6, Paint()..color = Colors.white);
    canvas.drawCircle(
        Offset(cx, y(points[idx].speedKmh)), 4.5, Paint()..color = cursorColor);
  }

  @override
  bool shouldRepaint(covariant _SpeedPainter old) =>
      old.cursor != cursor ||
      !identical(old.points, points) ||
      old.limit != limit ||
      old.top != top;
}
