import 'dart:math' as math;

import 'package:flutter/rendering.dart';
import 'package:flutter/widgets.dart';

/// Shrinks a short label just enough that no word is split across lines.
///
/// Flutter breaks a word mid-way ("Notification/s") when the box is narrower
/// than the word. On a 360 dp phone, or with a large system font, that hits
/// menu tiles, counters and buttons. This lays the text out at the width its
/// longest word needs and paints it scaled down to the space available; with
/// `maxLines: 1` the whole line is what has to fit. Never below [minScale] —
/// past that the child's own `overflow` applies.
///
/// It is a render object rather than a `LayoutBuilder` so it also works inside
/// [IntrinsicHeight] / [IntrinsicWidth] (equal-height rows, dialogs, buttons).
class SgFitText extends SingleChildRenderObjectWidget {
  const SgFitText({super.key, this.minScale = 0.75, required Text super.child})
      : assert(minScale > 0 && minScale <= 1);

  final double minScale;

  @override
  RenderObject createRenderObject(BuildContext context) =>
      _RenderFitText(minScale);

  @override
  void updateRenderObject(BuildContext context, RenderObject renderObject) {
    (renderObject as _RenderFitText).minScale = minScale;
  }
}

class _RenderFitText extends RenderProxyBox {
  _RenderFitText(this._minScale);

  double _minScale;
  set minScale(double value) {
    if (value == _minScale) return;
    _minScale = value;
    markNeedsLayout();
  }

  double _scale = 1;

  /// Scale to paint at, and the constraints the text is laid out with.
  (double, BoxConstraints) _fit(BoxConstraints c) {
    final loose = BoxConstraints(maxWidth: c.maxWidth);
    if (!c.hasBoundedWidth) return (1, loose);
    final needed = child!.getMinIntrinsicWidth(double.infinity);
    if (needed <= c.maxWidth || needed <= 0) {
      return (1, BoxConstraints(minWidth: c.minWidth, maxWidth: c.maxWidth));
    }
    final scale = math.max(c.maxWidth / needed, _minScale);
    // Use `needed` itself when it fits: dividing back can land a hair short
    // and split the very word this is here to protect.
    final width =
        scale > _minScale ? needed : math.min(needed, c.maxWidth / scale);
    return (
      scale,
      BoxConstraints(
        minWidth: math.min(width, c.minWidth / scale),
        maxWidth: width,
      )
    );
  }

  @override
  void performLayout() {
    if (child == null) {
      size = constraints.smallest;
      return;
    }
    final (scale, inner) = _fit(constraints);
    _scale = scale;
    child!.layout(inner, parentUsesSize: true);
    size = constraints.constrain(child!.size * scale);
  }

  @override
  Size computeDryLayout(BoxConstraints constraints) {
    if (child == null) return constraints.smallest;
    final (scale, inner) = _fit(constraints);
    return constraints.constrain(child!.getDryLayout(inner) * scale);
  }

  @override
  double? computeDryBaseline(
    BoxConstraints constraints,
    TextBaseline baseline,
  ) {
    if (child == null) return null;
    final (scale, inner) = _fit(constraints);
    final b = child!.getDryBaseline(inner, baseline);
    return b == null ? null : b * scale;
  }

  @override
  double computeMinIntrinsicWidth(double height) =>
      (child?.getMinIntrinsicWidth(double.infinity) ?? 0) * _minScale;

  @override
  double computeMaxIntrinsicWidth(double height) =>
      child?.getMaxIntrinsicWidth(double.infinity) ?? 0;

  @override
  double computeMinIntrinsicHeight(double width) => _heightFor(width);

  @override
  double computeMaxIntrinsicHeight(double width) => _heightFor(width);

  double _heightFor(double width) {
    if (child == null) return 0;
    final (scale, inner) = _fit(BoxConstraints(maxWidth: width));
    return child!.getMaxIntrinsicHeight(inner.maxWidth) * scale;
  }

  @override
  double? computeDistanceToActualBaseline(TextBaseline baseline) {
    final b = child?.getDistanceToActualBaseline(baseline);
    return b == null ? null : b * _scale;
  }

  Matrix4 get _transform => Matrix4.diagonal3Values(_scale, _scale, 1);

  @override
  void applyPaintTransform(RenderBox child, Matrix4 transform) {
    if (_scale != 1) transform.multiply(_transform);
  }

  @override
  bool hitTestChildren(BoxHitTestResult result, {required Offset position}) {
    if (_scale == 1) return super.hitTestChildren(result, position: position);
    return result.addWithPaintTransform(
      transform: _transform,
      position: position,
      hitTest: (result, p) => super.hitTestChildren(result, position: p),
    );
  }

  @override
  void paint(PaintingContext context, Offset offset) {
    if (child == null) return;
    if (_scale == 1) {
      layer = null;
      super.paint(context, offset);
      return;
    }
    layer = context.pushTransform(
      needsCompositing,
      offset,
      _transform,
      super.paint,
      oldLayer: layer is TransformLayer ? layer! as TransformLayer : null,
    );
  }
}

/// Lays [children] out in rows of [columns], every row as tall as its tallest
/// child.
///
/// Replaces `GridView.count(childAspectRatio: …)` for tiles that hold text: a
/// fixed ratio gives a fixed height, and a larger system font then spills out
/// of the tile or hides its last line.
class SgEqualHeightGrid extends StatelessWidget {
  const SgEqualHeightGrid({
    super.key,
    required this.columns,
    required this.children,
    this.spacing = 8,
  });

  final int columns;
  final double spacing;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    return Column(
      children: [
        for (var i = 0; i < children.length; i += columns) ...[
          if (i > 0) SizedBox(height: spacing),
          IntrinsicHeight(
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                for (var c = 0; c < columns; c++) ...[
                  if (c > 0) SizedBox(width: spacing),
                  Expanded(
                    child: i + c < children.length
                        ? children[i + c]
                        : const SizedBox.shrink(),
                  ),
                ],
              ],
            ),
          ),
        ],
      ],
    );
  }
}

/// Limits how far the phone's font size setting enlarges the app.
///
/// The app follows the setting up to 130 %; beyond that a 360 dp phone has no
/// room left for the content itself.
class SgTextScaleLimit extends StatelessWidget {
  const SgTextScaleLimit({super.key, required this.child});

  static const max = 1.3;

  final Widget child;

  @override
  Widget build(BuildContext context) =>
      MediaQuery.withClampedTextScaling(maxScaleFactor: max, child: child);
}
