import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/shared/widgets/sg_ui.dart';

void main() {
  // M079: bright status colours failed WCAG on the light tint. The darkened
  // text shade must be dark enough to read on that tint.
  test('darkens a bright status colour for the light tint', () {
    for (final bright in const [
      Color(0xFF22D3EE), // cyan 1.7:1
      Color(0xFFF59E0B), // amber 2.0:1
      Color(0xFF22C55E), // green 2.3:1
    ]) {
      final shade = StatusBadge.readableOnTint(bright);
      final l = HSLColor.fromColor(shade).lightness;
      // ~0.32 target; allow a little slack for 8-bit RGB round-tripping.
      expect(l, lessThanOrEqualTo(0.34),
          reason: 'lightness $l for $bright is too light to read');
    }
  });

  test('an already-dark colour is not lightened', () {
    const dark = Color(0xFF0B3D2E);
    final before = HSLColor.fromColor(dark).lightness;
    final after =
        HSLColor.fromColor(StatusBadge.readableOnTint(dark)).lightness;
    expect(after, lessThanOrEqualTo(before));
  });
}
