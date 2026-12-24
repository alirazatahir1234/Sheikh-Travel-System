import 'dart:math' as math;
import 'dart:ui';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'place_suggestion.dart';

/// Where things are on a north-up, flat Google map (Web Mercator, 256 logical
/// pixels wide at zoom 0). Lets Flutter widgets sit on the map and be dragged
/// at once; the map's own markers only move after a long press.

const _worldSize = 256.0;
const _earthRadiusMeters = 6371009.0;

Offset _world(LatLng p) {
  final sin = math.sin(p.latitude * math.pi / 180).clamp(-0.9999, 0.9999);
  return Offset(
    _worldSize * (0.5 + p.longitude / 360),
    _worldSize * (0.5 - math.log((1 + sin) / (1 - sin)) / (4 * math.pi)),
  );
}

/// Logical pixels from the middle of the map to [p].
Offset mapOffsetOf(LatLng p, CameraPosition camera) =>
    (_world(p) - _world(camera.target)) * math.pow(2, camera.zoom).toDouble();

/// The point [offset] logical pixels away from the middle of the map.
LatLng mapPointAt(Offset offset, CameraPosition camera) {
  final w =
      _world(camera.target) + offset / math.pow(2, camera.zoom).toDouble();
  final n = math.pi * (1 - 2 * w.dy / _worldSize);
  return LatLng(
    180 / math.pi * math.atan((math.exp(n) - math.exp(-n)) / 2),
    (w.dx / _worldSize - 0.5) * 360,
  );
}

double metersPerPixel(double latitude, double zoom) =>
    math.cos(latitude * math.pi / 180) *
    2 *
    math.pi *
    _earthRadiusMeters /
    (_worldSize * math.pow(2, zoom));

/// The box around [points], which must not be empty.
PlaceBounds boundsOf(Iterable<LatLng> points) {
  final lats = [for (final p in points) p.latitude];
  final lngs = [for (final p in points) p.longitude];
  return (
    south: lats.reduce(math.min),
    west: lngs.reduce(math.min),
    north: lats.reduce(math.max),
    east: lngs.reduce(math.max),
  );
}

/// The camera that shows all of [area] inside [room].
CameraPosition cameraFor(PlaceBounds area, Size room) {
  final a = _world(LatLng(area.north, area.west));
  final b = _world(LatLng(area.south, area.east));
  final scale = math.min(
    math.max(room.width, 1) / math.max(b.dx - a.dx, 1e-9),
    math.max(room.height, 1) / math.max(b.dy - a.dy, 1e-9),
  );
  return CameraPosition(
    target: LatLng(
      (area.south + area.north) / 2,
      (area.west + area.east) / 2,
    ),
    zoom: (math.log(scale) / math.ln2).clamp(3.0, 18.0),
  );
}

/// [corners] with [p] added after the last one. When the outline would then
/// cross itself, [p] goes in where it lengthens the outline least instead, so
/// corners can be tapped in any order.
List<LatLng> withCorner(List<LatLng> corners, LatLng p) {
  final added = [...corners, p];
  if (!_crossesItself(added)) return added;
  List<LatLng>? best;
  var least = double.infinity;
  for (var i = 1; i < corners.length; i++) {
    final next = [...corners]..insert(i, p);
    if (_crossesItself(next)) continue;
    final a = _world(corners[i - 1]), b = _world(corners[i]), c = _world(p);
    final longer = (a - c).distance + (c - b).distance - (a - b).distance;
    if (longer < least) {
      least = longer;
      best = next;
    }
  }
  return best ?? added;
}

bool _crossesItself(List<LatLng> ring) {
  final p = [for (final c in ring) _world(c)];
  final n = p.length;
  double side(Offset a, Offset b, Offset c) =>
      (b.dx - a.dx) * (c.dy - a.dy) - (b.dy - a.dy) * (c.dx - a.dx);
  for (var i = 0; i < n; i++) {
    for (var j = i + 2; j < n; j++) {
      if (i == 0 && j == n - 1) continue; // neighbours share a corner
      final a = p[i], b = p[i + 1], c = p[j], d = p[(j + 1) % n];
      if (side(a, b, c) * side(a, b, d) < 0 &&
          side(c, d, a) * side(c, d, b) < 0) {
        return true;
      }
    }
  }
  return false;
}
