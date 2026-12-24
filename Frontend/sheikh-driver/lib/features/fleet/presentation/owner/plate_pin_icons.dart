import 'dart:math' as math;
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

/// Everything that decides how a pin is drawn. Pins with an equal look share
/// one picture, so state, selection, dark mode, screen and text size are all
/// part of it (the first three through [ink] and [fill]). Without a [plate]
/// the pin is a small round one.
typedef PinLook = ({
  String plate,
  IconData icon,
  Color ink,
  Color fill,
  bool selected,
  double pixelRatio,
  double textScale,
});

/// Plate pills for the owner map, drawn once and kept. The least recently
/// used go first when there are more than [limit].
class PlatePinIcons {
  PlatePinIcons({this.limit = 300});

  /// Kept for the whole run: opening the map again must not redraw the fleet.
  static final shared = PlatePinIcons();

  final int limit;
  final _kept = <PinLook, BitmapDescriptor>{};

  int get length => _kept.length;

  /// The picture when it is there already.
  BitmapDescriptor? ready(PinLook look) {
    final icon = _kept.remove(look);
    if (icon != null) _kept[look] = icon;
    return icon;
  }

  Future<BitmapDescriptor> draw(PinLook look) async {
    final kept = ready(look);
    if (kept != null) return kept;
    BitmapDescriptor icon;
    try {
      icon = await _paint(look);
    } catch (_) {
      // Out of picture memory: a plain pin is better than no vehicle.
      icon = BitmapDescriptor.defaultMarker;
    }
    _kept[look] = icon;
    while (_kept.length > limit) {
      _kept.remove(_kept.keys.first);
    }
    return icon;
  }

  /// Longest line of a plate; more goes to a second line, then "…". Only the
  /// pin is short, the card below the map has the full plate.
  static const _maxText = 120.0;
  static const _side = 12.0;
  static const _gap = 5.0;

  /// Room around the pill for its shadow.
  static const _edge = 5.0;

  static Future<BitmapDescriptor> _paint(PinLook look) async {
    final text = TextPainter(
      text: TextSpan(
        // A long plate breaks after a hyphen, not inside its digits.
        text: look.plate.replaceAll('-', '-\u200B'),
        style: TextStyle(
          fontFamily: 'PlusJakartaSans',
          fontSize: 13 * look.textScale,
          fontWeight: FontWeight.w800,
          height: 1.2,
          color: look.ink,
        ),
      ),
      textDirection: TextDirection.ltr,
      textAlign: TextAlign.center,
      textWidthBasis: TextWidthBasis.longestLine,
      maxLines: 2,
      ellipsis: '…',
    )..layout(maxWidth: _maxText);
    final small = look.plate.isEmpty;
    final icon = TextPainter(
      text: TextSpan(
        text: String.fromCharCode(look.icon.codePoint),
        style: TextStyle(
          fontFamily: look.icon.fontFamily,
          package: look.icon.fontPackage,
          fontSize: 17 * look.textScale,
          height: 1,
          color: look.ink,
        ),
      ),
      textDirection: TextDirection.ltr,
    )..layout();

    // 44 dp high, so with its edge the pin is easy to touch.
    final pill = const Offset(_edge, _edge) &
        (small
            ? Size.square(icon.height + 11)
            : Size(
                _side + icon.width + _gap + text.width + _side,
                math.max(44, text.height + 10),
              ));
    final shape = RRect.fromRectAndRadius(pill, const Radius.circular(22));
    final recorder = ui.PictureRecorder();
    final canvas = Canvas(recorder)
      ..scale(look.pixelRatio)
      ..drawRRect(
        shape.shift(const Offset(0, 1.5)),
        Paint()
          ..color = const Color(0x470A2E33)
          ..maskFilter = const MaskFilter.blur(BlurStyle.normal, 2.5),
      )
      ..drawRRect(shape, Paint()..color = look.fill);
    if (look.selected) {
      canvas.drawRRect(
        shape.deflate(1),
        Paint()
          ..color = Colors.white
          ..style = PaintingStyle.stroke
          ..strokeWidth = 2,
      );
    }
    final middle = pill.center.dy;
    final left = small ? pill.center.dx - icon.width / 2 : pill.left + _side;
    icon.paint(canvas, Offset(left, middle - icon.height / 2));
    if (!small) {
      text.paint(
        canvas,
        Offset(left + icon.width + _gap, middle - text.height / 2),
      );
    }
    text.dispose();
    icon.dispose();

    final picture = recorder.endRecording();
    final image = await picture.toImage(
      ((pill.right + _edge) * look.pixelRatio).ceil(),
      ((pill.bottom + _edge) * look.pixelRatio).ceil(),
    );
    picture.dispose();
    final png = await image.toByteData(format: ui.ImageByteFormat.png);
    image.dispose();
    return BitmapDescriptor.bytes(
      png!.buffer.asUint8List(),
      imagePixelRatio: look.pixelRatio,
    );
  }
}
