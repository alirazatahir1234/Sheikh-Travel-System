import 'package:flutter/material.dart';

/// Friendly SheikhGo robot — the assistant's face everywhere: the floating
/// bubble, the assistant header, and the avatar on its answers. Drawn on a
/// 40×40 grid, the same drawing as the web `app-sg-ai-robot`.
///
/// Decorative by default; pass [semanticLabel] where nothing else names the
/// assistant.
class SgAiRobot extends StatelessWidget {
  const SgAiRobot({
    super.key,
    this.size = 34,
    this.thinking = false,
    this.semanticLabel,
  });

  final double size;

  /// Three dots in the visor instead of eyes while an answer is being prepared.
  final bool thinking;

  final String? semanticLabel;

  @override
  Widget build(BuildContext context) {
    final art = CustomPaint(
      size: Size.square(size),
      painter: _RobotPainter(thinking: thinking),
    );
    final label = semanticLabel;
    return label == null
        ? ExcludeSemantics(child: art)
        : Semantics(image: true, label: label, child: art);
  }
}

class _RobotPainter extends CustomPainter {
  const _RobotPainter({required this.thinking});

  final bool thinking;

  static const _teal = Color(0xFF0E4B52);
  static const _green = Color(0xFF10B981);
  static const _visor = Color(0xFFE6F4F1);

  @override
  void paint(Canvas canvas, Size size) {
    canvas.save();
    canvas.scale(size.width / 40, size.height / 40);
    final teal = Paint()..color = _teal;

    RRect r(double x, double y, double w, double h, double rad) =>
        RRect.fromRectAndRadius(
            Rect.fromLTWH(x, y, w, h), Radius.circular(rad));

    // Antenna.
    canvas.drawLine(
      const Offset(20, 4),
      const Offset(20, 9),
      Paint()
        ..color = _teal
        ..strokeWidth = 2.5
        ..strokeCap = StrokeCap.round,
    );
    canvas.drawCircle(const Offset(20, 4), 2.6, Paint()..color = _green);

    // Head, ears, visor.
    canvas.drawRRect(r(7, 9, 26, 22, 8), teal);
    canvas.drawRRect(r(3, 16, 4, 9, 2), teal);
    canvas.drawRRect(r(33, 16, 4, 9, 2), teal);
    canvas.drawRRect(r(11, 14, 18, 11, 5), Paint()..color = _visor);

    if (thinking) {
      // Working on an answer: three dots across the visor.
      for (final x in const [15.0, 20.0, 25.0]) {
        canvas.drawCircle(Offset(x, 19.5), 1.9, teal);
      }
    } else {
      canvas.drawCircle(const Offset(16, 19.5), 2.4, teal);
      canvas.drawCircle(const Offset(24, 19.5), 2.4, teal);
    }

    // Mouth / base bar.
    canvas.drawRRect(r(15, 33, 10, 3, 1.5), teal);

    canvas.restore();
  }

  @override
  bool shouldRepaint(covariant _RobotPainter old) => old.thinking != thinking;
}
