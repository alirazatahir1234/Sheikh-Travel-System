import 'dart:ui';

import 'package:flutter_test/flutter_test.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/map_view_math.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/place_suggestion.dart';

void main() {
  const camera = CameraPosition(target: LatLng(31.5204, 74.3587), zoom: 14);

  test('a point goes to the screen and back', () {
    const p = LatLng(31.5310, 74.3402);
    final back = mapPointAt(mapOffsetOf(p, camera), camera);
    expect(back.latitude, closeTo(p.latitude, 1e-9));
    expect(back.longitude, closeTo(p.longitude, 1e-9));
  });

  test('north is up and east is right', () {
    final o = mapOffsetOf(const LatLng(31.53, 74.37), camera);
    expect(o.dy, lessThan(0));
    expect(o.dx, greaterThan(0));
  });

  test('the edge of a circle is its radius away on screen', () {
    final b = circleBounds(31.5204, 74.3587, 500);
    final east = mapOffsetOf(LatLng(31.5204, b.east), camera);
    expect(east.dx, closeTo(500 / metersPerPixel(31.5204, 14), 0.5));
  });

  test('the camera shows the whole zone, touching the tighter side', () {
    final b = circleBounds(31.5204, 74.3587, 500);
    final c = cameraFor(b, const Size(300, 200));
    final ne = mapOffsetOf(LatLng(b.north, b.east), c);
    expect(ne.dy, closeTo(-100, 0.5));
    expect(ne.dx, lessThanOrEqualTo(150));
  });

  test('no room left on a tiny screen does not break the zoom', () {
    final b = circleBounds(31.5204, 74.3587, 50000);
    expect(cameraFor(b, const Size(100, -20)).zoom, 3);
  });

  group('a new corner', () {
    LatLng at(double x, double y) => LatLng(31.5 + y / 1000, 74.3 + x / 1000);

    test('goes after the last one when the user walks around the area', () {
      final l = [at(0, 0), at(4, 0), at(4, 2), at(2, 2)];
      expect(withCorner(l, at(2, 4)), [...l, at(2, 4)]);
    });

    test('goes between two others when the lines would cross', () {
      final a = at(0, 4), b = at(4, 0), c = at(0, 0), d = at(4, 4);
      expect(withCorner([a, b, c], d), [a, d, b, c]);
    });

    test('is never lost, in any order', () {
      final all = [at(0, 0), at(5, 1), at(6, 5), at(3, 7), at(-1, 4)];
      for (final order in [
        [0, 2, 4, 1, 3],
        [3, 0, 2, 1, 4],
        [4, 1, 0, 3, 2],
      ]) {
        var ring = <LatLng>[];
        for (final i in order) {
          ring = withCorner(ring, all[i]);
        }
        expect(ring.toSet(), all.toSet());
        // A round area: every neighbour in the ring is a neighbour around it.
        for (var i = 0; i < 5; i++) {
          final step =
              (all.indexOf(ring[i]) - all.indexOf(ring[(i + 1) % 5])).abs();
          expect(step == 1 || step == 4, isTrue, reason: '$order');
        }
      }
    });
  });
}
