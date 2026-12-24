import 'dart:math' as math;

typedef PlaceBounds = ({double south, double west, double north, double east});

/// One result of the geofence editor's place search.
class PlaceSuggestion {
  const PlaceSuggestion({
    required this.label,
    required this.lat,
    required this.lng,
    this.name,
    this.detail,
  });

  final String label;

  /// The short name, as in "Liberty Market"; also the first name of a zone.
  final String? name;

  /// The rest of the address.
  final String? detail;
  final double lat;
  final double lng;

  /// Null when the row has no usable position.
  static PlaceSuggestion? tryParse(Map<String, dynamic> json) {
    final lat = _number(json['lat']);
    final lng = _number(json['lon']);
    if (lat == null || lng == null) return null;
    final label = json['formatted'];
    return PlaceSuggestion(
      label: label is String && label.trim().isNotEmpty
          ? label.trim()
          : '${lat.toStringAsFixed(5)}, ${lng.toStringAsFixed(5)}',
      lat: lat,
      lng: lng,
      name: _text(json['address_line1']),
      detail: _text(json['address_line2']),
    );
  }

  static String? _text(dynamic v) =>
      v is String && v.trim().isNotEmpty ? v.trim() : null;

  static double? _number(dynamic v) =>
      v is num && v.isFinite ? v.toDouble() : null;
}

/// The box around a circle, to fit the map to it.
PlaceBounds circleBounds(double lat, double lng, double radiusMeters) {
  final dLat = radiusMeters / 111320;
  final dLng = dLat / math.max(math.cos(lat * math.pi / 180), 0.01);
  return (
    south: lat - dLat,
    west: lng - dLng,
    north: lat + dLat,
    east: lng + dLng,
  );
}
