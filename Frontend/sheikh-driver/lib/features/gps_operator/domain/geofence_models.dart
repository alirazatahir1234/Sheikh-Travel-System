DateTime? _date(dynamic v) => v is String
    ? DateTime.tryParse(v.endsWith('Z') ? v : '${v}Z')?.toUtc()
    : null;

T? _pick<T>(Map<String, dynamic> json, String camel) {
  final pascal = camel[0].toUpperCase() + camel.substring(1);
  final v = json[camel] ?? json[pascal];
  return v is T ? v : null;
}

/// Positions older than this are shown as stale.
const geofenceStaleAfter = Duration(minutes: 15);

/// Server-evaluated inside/outside state (`GET gps/geofences/states`).
class GeofenceVehicleState {
  const GeofenceVehicleState({
    required this.geofenceId,
    required this.vehicleId,
    required this.isInside,
    this.vehicleName,
    this.registrationNumber,
    this.sinceUtc,
    this.lastEvaluatedUtc,
    this.lastPositionUtc,
  });

  final int geofenceId;
  final int vehicleId;
  final bool isInside;
  final String? vehicleName;
  final String? registrationNumber;
  final DateTime? sinceUtc;
  final DateTime? lastEvaluatedUtc;
  final DateTime? lastPositionUtc;

  /// The plate, or the vehicle's name when it has none.
  String get plate => [registrationNumber, vehicleName].firstWhere(
        (t) => t != null && t.trim().isNotEmpty,
        orElse: () => 'Vehicle #$vehicleId',
      )!;

  String get vehicleLabel {
    final reg = registrationNumber?.trim() ?? '';
    final name = vehicleName?.trim() ?? '';
    if (name.isNotEmpty && reg.isNotEmpty) return '$name · $reg';
    if (reg.isNotEmpty) return reg;
    if (name.isNotEmpty) return name;
    return 'Vehicle #$vehicleId';
  }

  factory GeofenceVehicleState.fromJson(Map<String, dynamic> json) {
    return GeofenceVehicleState(
      geofenceId: _pick<int>(json, 'geofenceId') ?? 0,
      vehicleId: _pick<int>(json, 'vehicleId') ?? 0,
      isInside: _pick<bool>(json, 'isInside') ?? false,
      vehicleName: _pick<String>(json, 'vehicleName'),
      registrationNumber: _pick<String>(json, 'registrationNumber'),
      sinceUtc: _date(_pick<String>(json, 'sinceUtc')),
      lastEvaluatedUtc: _date(_pick<String>(json, 'lastEvaluatedUtc')),
      lastPositionUtc: _date(_pick<String>(json, 'lastPositionUtc')),
    );
  }
}

class GeofenceAssignment {
  const GeofenceAssignment({
    required this.id,
    this.vehicleId,
    this.vehicleName,
    this.registrationNumber,
    this.branchName,
    this.departmentName,
  });

  final int id;
  final int? vehicleId;
  final String? vehicleName;
  final String? registrationNumber;
  final String? branchName;
  final String? departmentName;

  String get label {
    if (vehicleId != null) {
      final reg = registrationNumber?.trim() ?? '';
      final name = vehicleName?.trim() ?? '';
      if (name.isNotEmpty && reg.isNotEmpty) return '$name · $reg';
      return reg.isNotEmpty
          ? reg
          : (name.isNotEmpty ? name : 'Vehicle #$vehicleId');
    }
    if ((branchName ?? '').isNotEmpty) return 'Branch: $branchName';
    if ((departmentName ?? '').isNotEmpty) return 'Department: $departmentName';
    return 'Assignment #$id';
  }

  factory GeofenceAssignment.fromJson(Map<String, dynamic> json) {
    return GeofenceAssignment(
      id: _pick<int>(json, 'id') ?? 0,
      vehicleId: _pick<int>(json, 'vehicleId'),
      vehicleName: _pick<String>(json, 'vehicleName'),
      registrationNumber: _pick<String>(json, 'registrationNumber'),
      branchName: _pick<String>(json, 'branchName'),
      departmentName: _pick<String>(json, 'departmentName'),
    );
  }
}

/// Body for `POST/PUT gps/geofences` (matches Create/UpdateGeofenceDto).
class GeofenceDraft {
  const GeofenceDraft({
    required this.name,
    required this.category,
    required this.areaType,
    this.centerLat = 0,
    this.centerLng = 0,
    this.radiusMeters = 0,
    this.geoJson,
    this.description,
    this.color,
    this.isActive = true,
    this.alertOnEnter = true,
    this.alertOnExit = true,
    this.vehicleIds,
  });

  final String name;
  final String category;
  final String areaType;
  final double centerLat;
  final double centerLng;
  final double radiusMeters;
  final String? geoJson;
  final String? description;
  final String? color;
  final bool isActive;
  final bool alertOnEnter;
  final bool alertOnExit;
  /// null = leave memberships alone (editing an unknown or not-yet-loaded
  /// assignments list); [] = clear them; [a, b] = set to {a, b}.
  final List<int>? vehicleIds;

  Map<String, dynamic> toJson() => {
        'name': name,
        'category': category,
        'areaType': areaType,
        'centerLat': centerLat,
        'centerLng': centerLng,
        'radiusMeters': radiusMeters,
        'geoJson': geoJson,
        'description': description,
        'color': color,
        'isActive': isActive,
        'alertOnEnter': alertOnEnter,
        'alertOnExit': alertOnExit,
        if (vehicleIds != null) 'vehicleIds': vehicleIds,
      };
}

/// Client-side mirror of the server geometry rules (GpsGeoHelper).
const geofenceMinRadiusMeters = 50.0;
const geofenceMaxRadiusMeters = 50000.0;

/// A dragged radius, rounded to a step that suits its size: 10 m below 1 km,
/// 100 m below 10 km, 500 m above.
double geofenceRoundRadius(double meters) {
  final step = meters < 1000
      ? 10
      : meters < 10000
          ? 100
          : 500;
  return ((meters / step).round() * step)
      .toDouble()
      .clamp(geofenceMinRadiusMeters, geofenceMaxRadiusMeters);
}

/// One tap on + or −: 50 m up to 1 km, 500 m up to 10 km, 5 km above.
double geofenceStepRadius(double meters, {required bool up}) {
  bool within(double limit) => up ? meters < limit : meters <= limit;
  final step = within(1000)
      ? 50
      : within(10000)
          ? 500
          : 5000;
  final steps =
      up ? (meters / step).floor() + 1 : (meters / step).ceil() - 1;
  return (steps * step)
      .toDouble()
      .clamp(geofenceMinRadiusMeters, geofenceMaxRadiusMeters);
}

String? validateGeofenceGeometry({
  required bool circle,
  double? radiusMeters,
  bool hasCenter = false,
  List<({double lat, double lng})> vertices = const [],
}) {
  if (circle) {
    if (!hasCenter) return 'Tap the map to place the zone centre.';
    final r = radiusMeters ?? 0;
    if (r < geofenceMinRadiusMeters || r > geofenceMaxRadiusMeters) {
      return 'Radius must be between 50 m and 50 km.';
    }
    return null;
  }
  if (vertices.toSet().length < 3) {
    return 'Add at least 3 distinct points to close the shape.';
  }
  return null;
}
