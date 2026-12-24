import 'fleet_models.dart';
import 'fleet_status.dart';

/// The three groups an owner sees. Home and Vehicles both count with
/// [vehicleGroupOf], so the three always add up to All.
enum VehicleGroup { moving, parked, noSignal }

/// A tracker is fitted. Rows whose tracker never sent a position have
/// `hasGps == false` too, but they are marked "never seen".
bool hasTracker(FleetVehicleLocation v) =>
    v.hasGps || v.status == FleetTrackStatus.neverSeen;

/// No tracker, or one that has not sent anything yet: not a lost signal.
bool neverReported(FleetVehicleLocation v) =>
    !hasTracker(v) || v.lastUpdated == null;

VehicleGroup vehicleGroupOf(FleetVehicleLocation v, {DateTime? now}) {
  switch (v.status) {
    case FleetTrackStatus.moving:
      return VehicleGroup.moving;
    case FleetTrackStatus.parked:
    case FleetTrackStatus.idle:
    case FleetTrackStatus.unknown:
      return VehicleGroup.parked;
    case FleetTrackStatus.offline:
    case FleetTrackStatus.neverSeen:
      return VehicleGroup.noSignal;
    case FleetTrackStatus.sos:
      // The SOS status is set before the age is looked at, so a tracker that
      // died after the SOS must be caught here.
      final at = v.lastUpdated;
      if (!v.hasGps ||
          at == null ||
          (now ?? DateTime.now()).difference(at).inMilliseconds >
              offlineStaleMs) {
        return VehicleGroup.noSignal;
      }
      return v.isGpsValid && v.speed >= movingThresholdKmh
          ? VehicleGroup.moving
          : VehicleGroup.parked;
  }
}

Map<VehicleGroup, int> countVehicleGroups(
  Iterable<FleetVehicleLocation> vehicles, {
  DateTime? now,
}) {
  final counts = {for (final g in VehicleGroup.values) g: 0};
  for (final v in vehicles) {
    final g = vehicleGroupOf(v, now: now);
    counts[g] = counts[g]! + 1;
  }
  return counts;
}

/// Group for the `?status=` part of older links. Null: show all vehicles
/// ("online" is moving and parked together, so it has no group of its own).
VehicleGroup? vehicleGroupFromStatus(String? status) =>
    switch (status?.toLowerCase()) {
      'moving' => VehicleGroup.moving,
      'parked' || 'idle' || 'stopped' => VehicleGroup.parked,
      'offline' ||
      'neverseen' ||
      'never_seen' ||
      'nosignal' ||
      'no_signal' =>
        VehicleGroup.noSignal,
      _ => null,
    };
