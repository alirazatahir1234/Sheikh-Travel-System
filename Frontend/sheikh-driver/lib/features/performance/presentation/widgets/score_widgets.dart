import 'dart:math' as math;
import 'package:flutter/material.dart';
import '../../../../core/constants/app_theme.dart';
import '../../../../shared/widgets/sg_ui.dart';

/// Colour band shared by every score readout: 80+ good, 60+ watch, below poor.
Color scoreBandColor(num value) => value >= 80
    ? AppColors.success
    : value >= 60
        ? AppColors.warning
        : AppColors.error;

/// Circular score gauge used by the performance and safety heroes.
class ScoreRing extends StatelessWidget {
  const ScoreRing({
    super.key,
    required this.progress,
    required this.label,
    this.sublabel,
    this.size = 112,
    this.color = AppColors.accent,
    this.trackColor,
    this.labelColor = Colors.white,
  });

  /// 0..1. Values outside the range are clamped.
  final double progress;
  final String label;
  final String? sublabel;
  final double size;
  final Color color;
  final Color? trackColor;
  final Color labelColor;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: size,
      height: size,
      child: CustomPaint(
        painter: _RingPainter(
          progress: progress.clamp(0.0, 1.0),
          track: trackColor ?? Colors.white.withValues(alpha: 0.15),
          color: color,
        ),
        child: Center(
          child: Column(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              Text(
                label,
                style: TextStyle(
                  color: labelColor,
                  fontSize: size * 0.3,
                  fontWeight: FontWeight.w800,
                  height: 1.1,
                ),
              ),
              if (sublabel != null)
                Text(
                  sublabel!,
                  style: TextStyle(
                    color: labelColor.withValues(alpha: 0.7),
                    fontSize: 10,
                    fontWeight: FontWeight.w600,
                    letterSpacing: 0.5,
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

class _RingPainter extends CustomPainter {
  _RingPainter({
    required this.progress,
    required this.track,
    required this.color,
  });

  final double progress;
  final Color track;
  final Color color;

  @override
  void paint(Canvas canvas, Size size) {
    const stroke = 10.0;
    final rect = Rect.fromLTWH(
      stroke / 2,
      stroke / 2,
      size.width - stroke,
      size.height - stroke,
    );
    final base = Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = stroke
      ..color = track;
    final arc = Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = stroke
      ..strokeCap = StrokeCap.round
      ..color = color;
    canvas.drawArc(rect, 0, math.pi * 2, false, base);
    canvas.drawArc(rect, -math.pi / 2, math.pi * 2 * progress, false, arc);
  }

  @override
  bool shouldRepaint(_RingPainter old) =>
      old.progress != progress || old.color != color || old.track != track;
}

/// One telemetry metric: icon, label, 0-100 value and a banded progress bar.
class ScoreMetricBar extends StatelessWidget {
  const ScoreMetricBar({
    super.key,
    required this.icon,
    required this.label,
    required this.value,
    this.caption,
  });

  final IconData icon;
  final String label;
  final int value;
  final String? caption;

  @override
  Widget build(BuildContext context) {
    final color = context.sg.ink(scoreBandColor(value));
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
      child: SgCard(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Icon(icon, size: 18, color: context.sg.textSecondary),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    label,
                    style: const TextStyle(fontWeight: FontWeight.w600),
                  ),
                ),
                Text(
                  '$value',
                  style: TextStyle(
                    fontWeight: FontWeight.w800,
                    fontSize: 16,
                    color: color,
                  ),
                ),
              ],
            ),
            const SizedBox(height: 10),
            ClipRRect(
              borderRadius: BorderRadius.circular(AppRadii.pill),
              child: LinearProgressIndicator(
                value: value.clamp(0, 100) / 100,
                minHeight: 6,
                backgroundColor: color.withValues(alpha: 0.15),
                valueColor: AlwaysStoppedAnimation(color),
              ),
            ),
            if (caption != null) ...[
              const SizedBox(height: 8),
              Text(
                caption!,
                style: TextStyle(fontSize: 11, color: context.sg.textMuted),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
