import 'dart:convert';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import '../../domain/fleet_models.dart';

/// Zone colour from the API (`#RRGGBB` / `#AARRGGBB`); null when unusable.
Color? parseGeofenceColor(String? raw) {
  if (raw == null || raw.trim().isEmpty) return null;
  var hex = raw.trim();
  if (hex.startsWith('#')) hex = hex.substring(1);
  if (hex.length == 6) hex = 'FF$hex';
  if (hex.length != 8) return null;
  final value = int.tryParse(hex, radix: 16);
  return value == null ? null : Color(value);
}

/// A corridor drawn on the map: a wide translucent band (its width cannot be
/// drawn in metres, so it is a fixed visual hint) under a solid centre line.
Set<Polyline> geofenceCorridorPolylines({
  required String id,
  required List<LatLng> line,
  required Color color,
  VoidCallback? onTap,
}) {
  if (line.length < 2) return const {};
  return {
    Polyline(
      polylineId: PolylineId('$id-band'),
      points: line,
      color: color.withValues(alpha: 0.25),
      width: 14,
      startCap: Cap.roundCap,
      endCap: Cap.roundCap,
      jointType: JointType.round,
      consumeTapEvents: onTap != null,
      onTap: onTap,
    ),
    Polyline(
      polylineId: PolylineId('$id-line'),
      points: line,
      color: color.withValues(alpha: 0.9),
      width: 3,
      jointType: JointType.round,
      zIndex: 1,
      consumeTapEvents: onTap != null,
      onTap: onTap,
    ),
  };
}

/// The geometry object of a GeoJSON string (first feature of a
/// FeatureCollection, the geometry of a Feature). Null when unparseable.
Map<dynamic, dynamic>? _geoJsonGeometry(String? geoJson) {
  final raw = geoJson?.trim();
  if (raw == null || raw.isEmpty) return null;
  dynamic node = jsonDecode(raw);
  if (node is Map && node['type'] == 'FeatureCollection') {
    final features = node['features'];
    node = features is List && features.isNotEmpty ? features.first : null;
  }
  if (node is Map && node['type'] == 'Feature') node = node['geometry'];
  return node is Map ? node : null;
}

List<({double lat, double lng})> _points(List<dynamic> coords) => [
      for (final pt in coords)
        if (pt is List && pt.length >= 2 && pt[0] is num && pt[1] is num)
          (lat: (pt[1] as num).toDouble(), lng: (pt[0] as num).toDouble()),
    ];

/// Outer ring of a GeoJSON Polygon / MultiPolygon / Feature / FeatureCollection
/// as (lat, lng) pairs, without the closing duplicate. Empty when unparseable
/// or when the geometry is a line (see [parseGeofenceLine]).
List<({double lat, double lng})> parseGeofenceRing(String? geoJson) {
  try {
    final node = _geoJsonGeometry(geoJson);
    if (node == null) return const [];
    final type = node['type'];
    if (type == 'LineString' || type == 'MultiLineString') return const [];
    var coords = node['coordinates'];
    if (type == 'MultiPolygon' && coords is List && coords.isNotEmpty) {
      coords = coords.first;
    }
    if (coords is! List || coords.isEmpty || coords.first is! List) {
      return const [];
    }
    final out = _points(coords.first as List);
    if (out.length > 1 &&
        out.first.lat == out.last.lat &&
        out.first.lng == out.last.lng) {
      out.removeLast();
    }
    return out;
  } catch (_) {
    return const [];
  }
}

/// Centre line of a corridor zone: GeoJSON LineString (or the first line of a
/// MultiLineString), Feature / FeatureCollection wrapped, as (lat, lng) pairs.
/// Empty when unparseable or not a line.
List<({double lat, double lng})> parseGeofenceLine(String? geoJson) {
  try {
    final node = _geoJsonGeometry(geoJson);
    if (node == null) return const [];
    var coords = node['coordinates'];
    if (node['type'] == 'MultiLineString' && coords is List && coords.isNotEmpty) {
      coords = coords.first;
    } else if (node['type'] != 'LineString') {
      return const [];
    }
    if (coords is! List) return const [];
    return _points(coords);
  } catch (_) {
    return const [];
  }
}

/// Every vertex of the zone's GeoJSON (ring or line) — for fitting the camera.
List<({double lat, double lng})> geofenceShapePoints(String? geoJson) {
  final ring = parseGeofenceRing(geoJson);
  return ring.isNotEmpty ? ring : parseGeofenceLine(geoJson);
}

/// GeoJSON Polygon string (lng, lat order, closed ring) for create/update.
String geofenceRingToGeoJson(List<({double lat, double lng})> ring) {
  final coords = [
    for (final p in ring) [p.lng, p.lat],
    if (ring.isNotEmpty) [ring.first.lng, ring.first.lat],
  ];
  return jsonEncode({
    'type': 'Polygon',
    'coordinates': [coords],
  });
}

bool _insideRing(double lat, double lng, List<({double lat, double lng})> ring) {
  var inside = false;
  for (var i = 0, j = ring.length - 1; i < ring.length; j = i++) {
    final yi = ring[i].lat, xi = ring[i].lng;
    final yj = ring[j].lat, xj = ring[j].lng;
    if ((yi > lat) != (yj > lat) &&
        lng < (xj - xi) * (lat - yi) / ((yj - yi) + 1e-300) + xi) {
      inside = !inside;
    }
  }
  return inside;
}

/// Client-side inside check for every zone shape. Null when the zone's
/// geometry is unusable (circle without radius, polygon < 3 points).
bool? isInsideGeofence(double lat, double lng, GpsGeofenceItem g) {
  if (g.isCircle) {
    if (g.radiusMeters <= 0) return null;
    return _haversineMeters(lat, lng, g.centerLat, g.centerLng) <=
        g.radiusMeters;
  }
  if (g.isCorridor) {
    // Mirrors GpsGeoHelper: inside when within half the width of the line.
    final line = parseGeofenceLine(g.geoJson);
    final width = g.corridorWidthMeters ?? 0;
    if (line.length < 2 || width <= 0) return null;
    return _distanceToLineMeters(lat, lng, line) <= width / 2;
  }
  final ring = parseGeofenceRing(g.geoJson);
  if (ring.length < 3) return null;
  return _insideRing(lat, lng, ring);
}

/// Shortest distance from a point to a polyline, using a local
/// equirectangular projection per segment (accurate for corridor widths).
double _distanceToLineMeters(
  double lat,
  double lng,
  List<({double lat, double lng})> line,
) {
  const r = 6371000.0;
  var best = double.infinity;
  for (var i = 0; i < line.length - 1; i++) {
    final a = line[i], b = line[i + 1];
    final k = math.cos(_deg2rad((a.lat + b.lat + lat) / 3));
    double x(double lngDeg) => _deg2rad(lngDeg) * k * r;
    double y(double latDeg) => _deg2rad(latDeg) * r;
    final ax = x(a.lng), ay = y(a.lat);
    final bx = x(b.lng), by = y(b.lat);
    final px = x(lng), py = y(lat);
    final dx = bx - ax, dy = by - ay;
    final len2 = dx * dx + dy * dy;
    var t = len2 == 0 ? 0.0 : ((px - ax) * dx + (py - ay) * dy) / len2;
    t = t.clamp(0.0, 1.0);
    final cx = ax + t * dx, cy = ay + t * dy;
    final d = math.sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
    if (d < best) best = d;
  }
  return best;
}

double _haversineMeters(double lat1, double lon1, double lat2, double lon2) {
  const r = 6371000;
  final dLat = _deg2rad(lat2 - lat1);
  final dLon = _deg2rad(lon2 - lon1);
  final a = math.sin(dLat / 2) * math.sin(dLat / 2) +
      math.cos(_deg2rad(lat1)) *
          math.cos(_deg2rad(lat2)) *
          math.sin(dLon / 2) *
          math.sin(dLon / 2);
  final c = 2 * math.atan2(math.sqrt(a), math.sqrt(1 - a));
  return r * c;
}

double _deg2rad(double deg) => deg * (math.pi / 180);

class NearestGeofenceInfo {
  const NearestGeofenceInfo({
    required this.name,
    required this.distanceMeters,
    required this.inside,
  });

  final String name;
  final double distanceMeters;
  final bool inside;
}

NearestGeofenceInfo? nearestCircleGeofence({
  required double lat,
  required double lng,
  required List<GpsGeofenceItem> fences,
}) {
  NearestGeofenceInfo? best;
  for (final g in fences) {
    if (!g.isCircle || g.radiusMeters <= 0) continue;
    final d = _haversineMeters(lat, lng, g.centerLat, g.centerLng);
    final inside = d <= g.radiusMeters;
    if (best == null || d < best.distanceMeters) {
      best = NearestGeofenceInfo(
        name: g.name,
        distanceMeters: d,
        inside: inside,
      );
    }
  }
  return best;
}
