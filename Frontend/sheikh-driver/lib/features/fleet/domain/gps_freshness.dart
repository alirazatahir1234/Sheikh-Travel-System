import 'fleet_models.dart';
import 'fleet_status.dart';
import 'gps_freshness_state.dart';

bool hasValidFleetCoords(double? lat, double? lng) {
  if (lat == null || lng == null) return false;
  if (!lat.isFinite || !lng.isFinite) return false;
  if (lat == 0 && lng == 0) return false;
  return lat >= -90 && lat <= 90 && lng >= -180 && lng <= 180;
}

/// Short relative age for fleet list / overlays (e.g. `12s ago`, `3h 24m ago`).
String formatRelativeAge(DateTime? at, {DateTime? now}) {
  if (at == null) return 'No recent data';
  var sec = (now ?? DateTime.now()).difference(at).inSeconds;
  if (sec < 0) sec = 0;
  if (sec < 60) return '${sec}s ago';
  if (sec < 3600) return '${sec ~/ 60}m ago';
  if (sec < 86400) {
    final h = sec ~/ 3600;
    final m = (sec % 3600) ~/ 60;
    return m > 0 ? '${h}h ${m}m ago' : '${h}h ago';
  }
  return '${sec ~/ 86400}d ago';
}

/// Live / stale line for one vehicle's last fix (SG-04): Live within 5 min,
/// plain age until the 30-min offline threshold, then flagged as stale.
String formatLiveFreshness(DateTime? at, {DateTime? now}) {
  if (at == null) return 'Awaiting GPS';
  final age = 'Updated ${formatRelativeAge(at, now: now)}';
  return switch (gpsFreshnessOf(at, now: now)) {
    GpsFreshness.live => 'Live · $age',
    GpsFreshness.stale => age,
    GpsFreshness.offline => 'GPS may be stale · $age',
  };
}

/// Age-based GPS line for fleet map / list (SG-04): Live under 5 min,
/// Stale up to 30 min, Offline after — see [gpsFreshnessOf].
String formatGpsFreshness({
  required double? latitude,
  required double? longitude,
  DateTime? lastUpdated,
  DateTime? now,
}) {
  if (!hasValidFleetCoords(latitude, longitude)) {
    return 'No GPS data';
  }

  if (lastUpdated == null) {
    return 'GPS position available';
  }

  final age = formatRelativeAge(lastUpdated, now: now);
  return switch (gpsFreshnessOf(lastUpdated, now: now)) {
    GpsFreshness.live => 'Live GPS · Last update: $age',
    GpsFreshness.stale => 'Stale GPS · Last update: $age',
    _ => 'Offline · Last known position · Last update: $age',
  };
}

/// Ignition OFF / Parked: hide GPS drift (under moving threshold) as movement.
/// Invalid GPS: do not show trustworthy speed (backend may already zero frozen speed).
double displaySpeedKmh({
  required double speed,
  bool? ignition,
  FleetTrackStatus? status,
  bool isGpsValid = true,
}) {
  if (!isGpsValid || status == FleetTrackStatus.unknown) {
    return 0;
  }
  if (ignition == false || status == FleetTrackStatus.parked) {
    return speed >= movingThresholdKmh ? speed : 0;
  }
  return speed;
}

String formatDisplaySpeedLabel({
  required double speed,
  bool? ignition,
  FleetTrackStatus? status,
  double? latitude,
  double? longitude,
  bool isGpsValid = true,
  DateTime? lastUpdated,
  DateTime? now,
}) {
  // Without a valid position, never claim "Stationary" / 0 km/h.
  if (!hasValidFleetCoords(latitude, longitude) ||
      status == FleetTrackStatus.neverSeen) {
    return 'No recent data';
  }

  if (!isGpsValid || status == FleetTrackStatus.unknown) {
    return 'Speed unavailable';
  }

  final display = displaySpeedKmh(
    speed: speed,
    ignition: ignition,
    status: status,
    isGpsValid: isGpsValid,
  );
  if (display > 0) {
    final kmh = '${display.toStringAsFixed(0)} km/h';
    // SG-04: an old speed is never shown as the current one.
    final fresh = lastUpdated == null ||
        gpsFreshnessOf(lastUpdated, now: now) == GpsFreshness.live;
    return fresh ? kmh : 'Last known $kmh';
  }
  if (status == FleetTrackStatus.offline) {
    return 'Last known: stationary';
  }
  if (status == FleetTrackStatus.idle) return '0 km/h · idle';
  if (status == FleetTrackStatus.parked || ignition == false) {
    return '0 km/h · stationary';
  }
  if (ignition == null) return '0 km/h · ACC unknown';
  return 'Stationary';
}
