import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';

/// White panel at the bottom of the zone editor: progress, one question, its
/// controls, and the button that moves on. Scrolls when there is little room.
class ZoneSheet extends StatelessWidget {
  const ZoneSheet({
    super.key,
    this.step,
    this.header,
    required this.title,
    required this.children,
    required this.actions,
  });

  static const steps = 3;

  /// 1-based; null hides the progress bar.
  final int? step;
  final Widget? header;
  final String title;
  final List<Widget> children;
  final List<Widget> actions;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final step = this.step;
    return DecoratedBox(
      decoration: BoxDecoration(
        color: p.card,
        borderRadius: const BorderRadius.vertical(top: Radius.circular(28)),
        boxShadow: const [
          BoxShadow(
            color: Color(0x240A2E33),
            blurRadius: 32,
            offset: Offset(0, -8),
          ),
        ],
      ),
      // Ink effects need a Material under them.
      child: Material(
        type: MaterialType.transparency,
        child: SafeArea(
          top: false,
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (step != null)
                Padding(
                  padding: const EdgeInsets.fromLTRB(20, 20, 20, 0),
                  child: Semantics(
                    label: context.l10n.zoneStep(step, steps),
                    child: Row(
                      children: [
                        for (var i = 1; i <= steps; i++) ...[
                          if (i > 1) const SizedBox(width: 6),
                          Expanded(
                            child: Container(
                              height: 5,
                              decoration: BoxDecoration(
                                color: i <= step ? AppColors.accent : p.border,
                                borderRadius: BorderRadius.circular(3),
                              ),
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                ),
              Flexible(
                child: SingleChildScrollView(
                  padding: const EdgeInsets.fromLTRB(20, 16, 20, 0),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      if (header != null) ...[
                        Align(
                          alignment: AlignmentDirectional.centerStart,
                          child: header,
                        ),
                        const SizedBox(height: 16),
                      ],
                      Semantics(
                        header: true,
                        child: Text(
                          title,
                          style: TextStyle(
                            fontSize: 24,
                            height: 1.25,
                            fontWeight: FontWeight.w800,
                            color: p.textPrimary,
                          ),
                        ),
                      ),
                      const SizedBox(height: 14),
                      ...children,
                    ],
                  ),
                ),
              ),
              Padding(
                padding: const EdgeInsets.fromLTRB(20, 14, 20, 16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: actions,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// The one main button of a step.
class ZoneMainButton extends StatelessWidget {
  const ZoneMainButton({
    super.key,
    required this.label,
    required this.onPressed,
    this.busy = false,
  });

  final String label;
  final VoidCallback? onPressed;
  final bool busy;

  @override
  Widget build(BuildContext context) => FilledButton(
        style: FilledButton.styleFrom(
          minimumSize: const Size.fromHeight(56),
          shape:
              RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
        ),
        onPressed: busy ? null : onPressed,
        child: busy
            ? const SizedBox(
                width: 22,
                height: 22,
                child: CircularProgressIndicator(strokeWidth: 2.5),
              )
            : Text(label, textAlign: TextAlign.center),
      );
}

/// Mint button for the smaller choices.
class ZoneSoftButton extends StatelessWidget {
  const ZoneSoftButton({
    super.key,
    required this.label,
    required this.onPressed,
    this.icon,
    this.busy = false,
  });

  final String label;
  final IconData? icon;
  final VoidCallback? onPressed;
  final bool busy;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return FilledButton(
      style: FilledButton.styleFrom(
        backgroundColor: p.chipBg,
        foregroundColor: p.heroWash,
        disabledBackgroundColor: p.surface,
        minimumSize: const Size.fromHeight(52),
        padding: const EdgeInsets.symmetric(horizontal: 10),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
        textStyle: const TextStyle(
          fontFamily: 'PlusJakartaSans',
          fontSize: 15,
          fontWeight: FontWeight.w700,
        ),
      ),
      onPressed: busy ? null : onPressed,
      child: Row(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          if (busy)
            const SizedBox(
              width: 18,
              height: 18,
              child: CircularProgressIndicator(strokeWidth: 2),
            )
          else if (icon != null)
            Icon(icon, size: 20),
          if (busy || icon != null) const SizedBox(width: 8),
          Flexible(child: Text(label, textAlign: TextAlign.center)),
        ],
      ),
    );
  }
}

/// Round + and − next to the size.
class ZoneRoundButton extends StatelessWidget {
  const ZoneRoundButton({
    super.key,
    required this.icon,
    required this.label,
    required this.onPressed,
  });

  final IconData icon;
  final String label;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return IconButton(
      tooltip: label,
      onPressed: onPressed,
      icon: Icon(icon, size: 26),
      style: IconButton.styleFrom(
        fixedSize: const Size.square(52),
        backgroundColor: p.chipBg,
        foregroundColor: p.heroWash,
        disabledBackgroundColor: p.surface,
      ),
    );
  }
}

/// Row of choices where one is on, on a tinted bar.
class ZoneTabs<T> extends StatelessWidget {
  const ZoneTabs({
    super.key,
    required this.value,
    required this.tabs,
    required this.onChanged,
  });

  final T value;
  final List<({T value, String label, IconData? icon})> tabs;
  final ValueChanged<T> onChanged;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Container(
      padding: const EdgeInsets.all(4),
      decoration: BoxDecoration(
        color: p.surface,
        borderRadius: BorderRadius.circular(18),
      ),
      child: Row(
        children: [
          for (final tab in tabs)
            Expanded(
              child: Semantics(
                button: true,
                selected: tab.value == value,
                child: Material(
                  color: tab.value == value
                      ? AppColors.primary
                      : Colors.transparent,
                  borderRadius: BorderRadius.circular(14),
                  child: InkWell(
                    borderRadius: BorderRadius.circular(14),
                    onTap: () => onChanged(tab.value),
                    child: ConstrainedBox(
                      constraints: const BoxConstraints(minHeight: 48),
                      child: Row(
                        mainAxisAlignment: MainAxisAlignment.center,
                        children: [
                          if (tab.icon != null) ...[
                            Icon(
                              tab.icon,
                              size: 20,
                              color: tab.value == value
                                  ? Colors.white
                                  : p.textSecondary,
                            ),
                            const SizedBox(width: 8),
                          ],
                          Flexible(
                            child: Text(
                              tab.label,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: TextStyle(
                                fontSize: 15,
                                fontWeight: FontWeight.w700,
                                color: tab.value == value
                                    ? Colors.white
                                    : p.textSecondary,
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
        ],
      ),
    );
  }
}

/// A card that is on (mint, dark edge) or off.
class ZoneChoice extends StatelessWidget {
  const ZoneChoice({
    super.key,
    required this.on,
    required this.onTap,
    required this.child,
    this.radius = 16,
    this.padding = const EdgeInsets.symmetric(horizontal: 6, vertical: 8),
  });

  final bool on;
  final VoidCallback onTap;
  final Widget child;
  final double radius;
  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final shape = RoundedRectangleBorder(
      borderRadius: BorderRadius.circular(radius),
      side: BorderSide(color: on ? p.heroWash : p.border, width: 2),
    );
    return Semantics(
      button: true,
      selected: on,
      child: Material(
        color: on ? p.chipBg : p.card,
        shape: shape,
        child: InkWell(
          customBorder: shape,
          onTap: onTap,
          child: Padding(padding: padding, child: child),
        ),
      ),
    );
  }
}

/// Round tick: filled when on.
class ZoneTick extends StatelessWidget {
  const ZoneTick({super.key, required this.on});

  final bool on;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Container(
      width: 26,
      height: 26,
      decoration: BoxDecoration(
        shape: BoxShape.circle,
        color: on ? AppColors.primary : p.card,
        border: Border.all(
          color: on ? AppColors.primary : p.textMuted,
          width: 2,
        ),
      ),
      child: on
          ? const Icon(Icons.check_rounded, size: 18, color: Colors.white)
          : null,
    );
  }
}

/// "Comes in" / "Goes out", drawn so it reads without the words.
class ZoneAlertCard extends StatelessWidget {
  const ZoneAlertCard({
    super.key,
    required this.label,
    required this.comesIn,
    required this.on,
    required this.onTap,
  });

  final String label;
  final bool comesIn;
  final bool on;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return ZoneChoice(
      on: on,
      onTap: onTap,
      radius: 20,
      padding: const EdgeInsets.all(14),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          CustomPaint(
            size: const Size(118, 58),
            painter: _CrossingPainter(comesIn: comesIn, ink: p.heroWash),
          ),
          const SizedBox(height: 10),
          Row(
            children: [
              Expanded(
                child: Text(
                  label,
                  style: TextStyle(
                    fontSize: 17,
                    fontWeight: FontWeight.w700,
                    color: p.textPrimary,
                  ),
                ),
              ),
              const SizedBox(width: 6),
              ZoneTick(on: on),
            ],
          ),
        ],
      ),
    );
  }
}

/// A car seen from above, an arrow, and the zone it enters or leaves.
class _CrossingPainter extends CustomPainter {
  const _CrossingPainter({required this.comesIn, required this.ink});

  final bool comesIn;
  final Color ink;

  @override
  void paint(Canvas canvas, Size size) {
    canvas.scale(size.width / 118, size.height / 58);
    final fill = Paint()..color = ink;
    final line = Paint()
      ..color = ink
      ..style = PaintingStyle.stroke
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round;
    final zone = Offset(comesIn ? 84 : 34, 29);
    canvas
      ..drawCircle(
        zone,
        26,
        Paint()..color = AppColors.accent.withValues(alpha: 0.28),
      )
      ..drawCircle(zone, 26, line..strokeWidth = 2.5);
    final tail = comesIn ? 44.0 : 46.0;
    canvas.drawPath(
      Path()
        ..moveTo(tail, 29)
        ..relativeLineTo(22, 0)
        ..relativeMoveTo(-8, -8)
        ..relativeLineTo(8, 8)
        ..relativeLineTo(-8, 8),
      line..strokeWidth = 3,
    );
    final car = comesIn ? 4.0 : 80.0;
    canvas
      ..drawRRect(
        RRect.fromLTRBR(car, 20, car + 32, 38, const Radius.circular(6)),
        fill,
      )
      ..drawRRect(
        RRect.fromLTRBR(car + 16, 24, car + 25, 34, const Radius.circular(2.5)),
        Paint()..color = const Color(0xFFA9EBE1),
      );
  }

  @override
  bool shouldRepaint(_CrossingPainter old) =>
      old.comesIn != comesIn || old.ink != ink;
}

/// White floating shape on the map (back, search, delete).
class ZoneFloating extends StatelessWidget {
  const ZoneFloating({super.key, required this.child, this.onTap});

  final Widget child;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) => Material(
        color: context.sg.card,
        elevation: 4,
        shadowColor: const Color(0x660A2E33),
        shape: const StadiumBorder(),
        clipBehavior: Clip.antiAlias,
        child: onTap == null ? child : InkWell(onTap: onTap, child: child),
      );
}

/// White dot on the zone's edge. Moves under the finger at once.
class ZoneHandle extends StatelessWidget {
  const ZoneHandle({
    super.key,
    required this.label,
    required this.onStart,
    required this.onMove,
    required this.onEnd,
  });

  static const size = 48.0;

  final String label;
  final VoidCallback onStart;
  final ValueChanged<Offset> onMove;
  final VoidCallback onEnd;

  @override
  Widget build(BuildContext context) => Semantics(
        label: label,
        child: GestureDetector(
          behavior: HitTestBehavior.opaque,
          onPanStart: (_) => onStart(),
          onPanUpdate: (d) => onMove(d.delta),
          onPanEnd: (_) => onEnd(),
          onPanCancel: onEnd,
          child: SizedBox.square(
            dimension: size,
            child: Center(
              child: Container(
                width: 24,
                height: 24,
                decoration: BoxDecoration(
                  color: Colors.white,
                  shape: BoxShape.circle,
                  border: Border.all(color: AppColors.primary, width: 5),
                  boxShadow: const [
                    BoxShadow(
                      color: Color(0x590A2E33),
                      blurRadius: 8,
                      offset: Offset(0, 2),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      );
}

/// The pin that stands still while the map moves under it. Its tip is at the
/// bottom centre of the box.
class ZonePin extends StatelessWidget {
  const ZonePin({super.key});

  static const size = Size(52, 66);

  @override
  Widget build(BuildContext context) =>
      const CustomPaint(size: size, painter: _PinPainter());
}

class _PinPainter extends CustomPainter {
  const _PinPainter();

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawOval(
      Rect.fromCenter(center: Offset(size.width / 2, 64), width: 22, height: 7),
      Paint()..color = const Color(0x380A2E33),
    );
    final path = Path()
      ..moveTo(26, 64)
      ..cubicTo(26, 64, 49, 42, 49, 25)
      ..arcToPoint(
        const Offset(3, 25),
        radius: const Radius.circular(23),
        clockwise: false,
      )
      ..cubicTo(3, 42, 26, 64, 26, 64)
      ..close();
    canvas
      ..drawPath(path, Paint()..color = AppColors.primary)
      ..drawPath(
        path,
        Paint()
          ..color = Colors.white
          ..style = PaintingStyle.stroke
          ..strokeWidth = 3,
      )
      ..drawCircle(
        const Offset(26, 25),
        9,
        Paint()..color = AppColors.accent,
      );
  }

  @override
  bool shouldRepaint(_PinPainter old) => false;
}

/// Tells its height after layout, so the map can keep clear of the sheet.
class MeasureHeight extends SingleChildRenderObjectWidget {
  const MeasureHeight({super.key, required this.onHeight, super.child});

  final ValueChanged<double> onHeight;

  @override
  RenderObject createRenderObject(BuildContext context) =>
      _RenderMeasureHeight(onHeight);

  @override
  void updateRenderObject(
    BuildContext context,
    covariant RenderObject renderObject,
  ) =>
      (renderObject as _RenderMeasureHeight).onHeight = onHeight;
}

class _RenderMeasureHeight extends RenderProxyBox {
  _RenderMeasureHeight(this.onHeight);

  ValueChanged<double> onHeight;
  double? _last;

  @override
  void performLayout() {
    super.performLayout();
    final height = size.height;
    if (height == _last) return;
    _last = height;
    WidgetsBinding.instance.addPostFrameCallback((_) => onHeight(height));
  }
}

/// Reports a tap on the map in [child] the moment the finger lifts, without
/// taking the touch away from the map.
class ZoneMapTaps extends StatefulWidget {
  const ZoneMapTaps({super.key, required this.onTap, required this.child});

  final ValueChanged<Offset> onTap;
  final Widget child;

  @override
  State<ZoneMapTaps> createState() => _ZoneMapTapsState();
}

class _ZoneMapTapsState extends State<ZoneMapTaps> {
  final _fingers = <int>{};

  /// Where and when the only finger went down; null once it cannot be a tap.
  PointerDownEvent? _down;

  void _up(PointerEvent e) => _fingers.remove(e.pointer);

  @override
  Widget build(BuildContext context) => Listener(
        onPointerDown: (e) {
          _fingers.add(e.pointer);
          _down = _fingers.length == 1 ? e : null;
        },
        onPointerMove: (e) {
          final down = _down;
          if (down != null &&
              (e.localPosition - down.localPosition).distance > kTouchSlop) {
            _down = null;
          }
        },
        onPointerCancel: (e) {
          _up(e);
          _down = null;
        },
        onPointerUp: (e) {
          _up(e);
          final down = _down;
          _down = null;
          if (down != null &&
              e.timeStamp - down.timeStamp < kLongPressTimeout) {
            widget.onTap(e.localPosition);
          }
        },
        child: widget.child,
      );
}
