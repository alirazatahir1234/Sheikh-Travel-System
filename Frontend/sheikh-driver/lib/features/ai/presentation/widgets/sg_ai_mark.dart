import 'package:flutter/material.dart';
import '../../domain/ai_assistant_theme.dart';

/// SheikhGo AI mark: a chat bubble carrying the brand spark. Same shape as the
/// ERP `app-sg-ai-mark`. Decorative; nearby text names the assistant.
class SgAiMark extends StatelessWidget {
  const SgAiMark({super.key, this.size = 34, this.thinking = false});

  final double size;

  /// Three dots instead of the spark while an answer is being prepared.
  final bool thinking;

  @override
  Widget build(BuildContext context) {
    return ExcludeSemantics(
      child: CustomPaint(
        size: Size.square(size),
        painter: _SgAiMarkPainter(thinking: thinking),
      ),
    );
  }
}

class _SgAiMarkPainter extends CustomPainter {
  const _SgAiMarkPainter({required this.thinking});

  final bool thinking;

  @override
  void paint(Canvas canvas, Size size) {
    canvas.save();
    canvas.scale(size.width / 40, size.height / 40);

    const r = Radius.circular(7);
    final bubble = Path()
      ..moveTo(11, 6)
      ..lineTo(29, 6)
      ..arcToPoint(const Offset(36, 13), radius: r)
      ..lineTo(36, 24)
      ..arcToPoint(const Offset(29, 31), radius: r)
      ..lineTo(20, 31)
      ..lineTo(12, 37)
      ..lineTo(12, 31)
      ..lineTo(11, 31)
      ..arcToPoint(const Offset(4, 24), radius: r)
      ..lineTo(4, 13)
      ..arcToPoint(const Offset(11, 6), radius: r)
      ..close();
    canvas.drawPath(bubble, Paint()..color = AiUi.violet);

    final white = Paint()..color = Colors.white;
    final mint = Paint()..color = AiUi.mint;
    if (thinking) {
      canvas.drawCircle(const Offset(13, 18.5), 2.4, white);
      canvas.drawCircle(const Offset(20, 18.5), 2.4, white);
      canvas.drawCircle(const Offset(27, 18.5), 2.4, mint);
    } else {
      final spark = Path()
        ..moveTo(20, 10.5)
        ..quadraticBezierTo(20, 18.5, 28, 18.5)
        ..quadraticBezierTo(20, 18.5, 20, 26.5)
        ..quadraticBezierTo(20, 18.5, 12, 18.5)
        ..quadraticBezierTo(20, 18.5, 20, 10.5)
        ..close();
      canvas.drawPath(spark, white);
      canvas.drawCircle(const Offset(29, 11.5), 2.2, mint);
    }
    canvas.restore();
  }

  @override
  bool shouldRepaint(_SgAiMarkPainter oldDelegate) =>
      oldDelegate.thinking != thinking;
}
