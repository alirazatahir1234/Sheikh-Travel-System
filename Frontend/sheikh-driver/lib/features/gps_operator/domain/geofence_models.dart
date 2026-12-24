import 'dart:math' as math;

import '../../../core/format/format.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/time/api_date_parser.dart';
import '../../fleet/domain/fleet_models.dart';

/// API dates are UTC without a 'Z'; offsets, when present, are honoured.
DateTime? _date(dynamic v) => v is String ? parseApiUtcDate(v) : null;

T? _pick<T>(Map<String, dynamic> json, String camel) {
  final pascal = camel[0].toUpperCase() + camel.substring(1);
  final v = json[camel] ?? json[pascal];
  return v is T ? v : null;
}

/// "just now" / "5 min ago" / "3 h ago" / "2 d ago" for position freshness.
/// Pass [l10n] where a BuildContext is available.
String formatFreshness(
  DateTime? utc, {
  DateTime? now,
  AppLocalizations? l10n,
}) =>
    utc == null
        ? (l10n?.geofenceNoPosition ?? 'no position')
        : formatRelativeTime(utc, now: now, l10n: l10n);

/// "Circle · 300 m" / "Polygon" / "Rectangle" / "Corridor" — never calls a
/// corridor a polygon.
String geofenceShapeLabel(GpsGeofenceItem g, AppLocalizations l10n) {
  if (g.isCorridor) return l10n.geofenceCorridor;
  if (g.isCircle) return l10n.circleM(g.radiusMeters.toStringAsFixed(0));
  return g.areaType.toLowerCase().contains('rect')
      ? l10n.rectangle
      : l10n.polygon;
}

/// What the zone watches besides its own vehicle list: "All vehicles",
/// "2 branches", "1 department", "3 drivers". With [includeVehicles] the
/// direct vehicle count is listed too. Empty when nothing is assigned.
List<String> geofenceCoverageParts(
  GpsGeofenceItem g,
  AppLocalizations l10n, {
  bool includeVehicles = true,
}) {
  if (g.appliesToAll) return [l10n.geofenceCoverageAllVehicles];
  return [
    if (includeVehicles && g.assignedVehicleCount > 0)
      l10n.geofenceCoverageVehicles(g.assignedVehicleCount),
    if (g.branchCount > 0) l10n.geofenceCoverageBranches(g.branchCount),
    if (g.departmentCount > 0)
      l10n.geofenceCoverageDepartments(g.departmentCount),
    if (g.driverCount > 0) l10n.geofenceCoverageDrivers(g.driverCount),
  ];
}

/// True only when the zone watches nothing at all — the one case that earns
/// the "will not be monitored" warning.
bool geofenceIsUnassigned(GpsGeofenceItem g, {bool includeVehicles = true}) =>
    !g.appliesToAll &&
    (!includeVehicles || g.assignedVehicleCount <= 0) &&
    g.branchCount <= 0 &&
    g.departmentCount <= 0 &&
    g.driverCount <= 0;

/// Progress of the editor's background `GET …/assignments` load.
enum GeofenceAssignmentsLoad { notStarted, loading, loaded, failed }

/// Save stays disabled while an edit is still loading its vehicle list, so
/// an unfinished load can never be saved as "no vehicles".
bool geofenceSaveBlockedByAssignments({
  required bool isEdit,
  required GeofenceAssignmentsLoad load,
}) =>
    isEdit &&
    (load == GeofenceAssignmentsLoad.loading ||
        load == GeofenceAssignmentsLoad.notStarted);

/// `vehicleIds` for the save body. A new zone sends the selection. An edit
/// sends it only when the current assignments were loaded; otherwise null,
/// which the API reads as "leave vehicle assignments unchanged" — `[]` would
/// delete every assignment set on the web.
List<int>? geofenceVehicleIdsForSave({
  required bool isEdit,
  required GeofenceAssignmentsLoad load,
  required Set<int> selected,
}) {
  if (!isEdit) return selected.toList();
  return load == GeofenceAssignmentsLoad.loaded ? selected.toList() : null;
}

/// Radius slider runs on a log scale so 50 m … 50 km (the server cap) are all
/// reachable and small zones keep fine control.
double geofenceRadiusToSlider(double meters) {
  final r = meters.clamp(geofenceMinRadiusMeters, geofenceMaxRadiusMeters);
  return math.log(r / geofenceMinRadiusMeters) /
      math.log(geofenceMaxRadiusMeters / geofenceMinRadiusMeters);
}

double geofenceSliderToRadius(double position) {
  final t = position.clamp(0.0, 1.0);
  final raw = geofenceMinRadiusMeters *
      math.pow(geofenceMaxRadiusMeters / geofenceMinRadiusMeters, t);
  final step = raw < 1000 ? 10 : (raw < 10000 ? 50 : 500);
  final rounded = (raw / step).round() * step.toDouble();
  return rounded.clamp(geofenceMinRadiusMeters, geofenceMaxRadiusMeters);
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
    this.driverId,
    this.driverName,
  });

  final int id;
  final int? vehicleId;
  final String? vehicleName;
  final String? registrationNumber;
  final String? branchName;
  final String? departmentName;
  final int? driverId;
  final String? driverName;

  String get label {
    if (vehicleId != null) {
      final reg = registrationNumber?.trim() ?? '';
      final name = vehicleName?.trim() ?? '';
      if (name.isNotEmpty && reg.isNotEmpty) return '$name · $reg';
      return reg.isNotEmpty ? reg : (name.isNotEmpty ? name : 'Vehicle #$vehicleId');
    }
    if ((branchName ?? '').isNotEmpty) return 'Branch: $branchName';
    if ((departmentName ?? '').isNotEmpty) return 'Department: $departmentName';
    // Rows without a vehicle, branch or department are driver assignments.
    final driver = driverName?.trim() ?? '';
    return driver.isNotEmpty ? driver : L10n.current.geofenceDriverAssignment;
  }

  factory GeofenceAssignment.fromJson(Map<String, dynamic> json) {
    return GeofenceAssignment(
      id: _pick<int>(json, 'id') ?? 0,
      vehicleId: _pick<int>(json, 'vehicleId'),
      vehicleName: _pick<String>(json, 'vehicleName'),
      registrationNumber: _pick<String>(json, 'registrationNumber'),
      branchName: _pick<String>(json, 'branchName'),
      departmentName: _pick<String>(json, 'departmentName'),
      driverId: _pick<int>(json, 'driverId'),
      driverName: _pick<String>(json, 'driverName'),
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
    this.vehicleIds = const [],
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

  /// Null = leave the zone's vehicle assignments unchanged (key omitted);
  /// `[]` = remove them all.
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
