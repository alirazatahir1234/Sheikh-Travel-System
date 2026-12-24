import 'package:flutter/material.dart';

import '../../../../core/l10n/l10n.dart';
import '../../../../core/l10n/owner_time.dart';
import '../../../../shared/widgets/owner_ui.dart';
import '../../domain/fleet_display.dart';
import '../../domain/fleet_models.dart';
import '../../domain/fleet_status.dart';
import '../../domain/vehicle_group.dart';
import '../widgets/fleet_status_chip.dart';

/// What an owner reads about one vehicle right now. List, map and the vehicle
/// page all use it, so they never disagree. A speed older than the live
/// window is never shown (SG-04).
class VehicleWords {
  const VehicleWords({
    required this.group,
    required this.state,
    required this.icon,
    required this.tone,
    required this.place,
    required this.sos,
  });

  final VehicleGroup group;

  /// "62 km/h", "Moving, 5 min ago", "Parked", "No signal 3 hours".
  final String state;
  final IconData icon;
  final OwnerTone tone;

  /// Address; "Last seen at …" without a signal. Empty when unknown.
  final String place;
  final bool sos;

  factory VehicleWords.of(
    AppLocalizations l10n,
    FleetVehicleLocation v, {
    DateTime? now,
  }) {
    final clock = now ?? DateTime.now();
    final group = vehicleGroupOf(v, now: clock);
    final live = FleetLiveSnapshot.fromLocation(v, now: clock);
    final sos = v.status == FleetTrackStatus.sos;
    final silent = !hasTracker(v)
        ? l10n.owNoTracker
        : v.lastUpdated == null
            ? l10n.owNeverSent
            : l10n.owNoSignalSince(
                spanText(l10n, clock.difference(v.lastUpdated!)),
              );

    final String plain;
    if (group == VehicleGroup.noSignal) {
      plain = silent;
    } else if (group == VehicleGroup.moving) {
      plain = live.isStale || live.displaySpeed <= 0
          ? l10n.owMovingAgo(agoText(l10n, v.lastUpdated, now: clock))
          : l10n.owSpeed(live.displaySpeed.round().toString());
    } else if (v.status == FleetTrackStatus.unknown &&
        v.speed >= movingThresholdKmh) {
      // Engine wire says off, speed says driving: claim neither.
      plain = l10n.online;
    } else if (v.ignition == true && !live.isStale) {
      plain = l10n.owEngineOnStanding;
    } else {
      plain = l10n.owParked;
    }

    final address = cleanAddressLine(v.address);
    return VehicleWords(
      group: group,
      sos: sos,
      state: sos ? joinParts(l10n, [l10n.owPressedSosState, plain]) : plain,
      icon: sos
          ? Icons.sos_rounded
          : switch (group) {
              VehicleGroup.moving => Icons.play_arrow_rounded,
              VehicleGroup.parked => Icons.local_parking_rounded,
              VehicleGroup.noSignal => Icons.signal_wifi_off_rounded,
            },
      tone: sos
          ? OwnerTone.hot
          : switch (group) {
              VehicleGroup.moving => OwnerTone.good,
              VehicleGroup.parked => OwnerTone.quiet,
              VehicleGroup.noSignal =>
                hasTracker(v) ? OwnerTone.danger : OwnerTone.quiet,
            },
      place: address == null
          ? ''
          : group == VehicleGroup.noSignal
              ? l10n.owLastSeenAt(setApart(l10n, address))
              : address,
    );
  }
}

/// Plate, or the vehicle's name when it has no plate.
String vehiclePlate(FleetVehicleLocation v) {
  final plate = v.registrationNumber.trim();
  return plate.isNotEmpty ? plate : v.vehicleName.trim();
}

/// SOS first, then moving, parked and no signal, then the ones that never
/// reported; by plate inside each.
int compareForOwner(
  FleetVehicleLocation a,
  FleetVehicleLocation b, {
  DateTime? now,
}) {
  int rank(FleetVehicleLocation v) {
    if (v.status == FleetTrackStatus.sos) return 0;
    if (neverReported(v)) return 4;
    return switch (vehicleGroupOf(v, now: now)) {
      VehicleGroup.moving => 1,
      VehicleGroup.parked => 2,
      VehicleGroup.noSignal => 3,
    };
  }

  final r = rank(a).compareTo(rank(b));
  return r != 0
      ? r
      : vehiclePlate(a).toLowerCase().compareTo(vehiclePlate(b).toLowerCase());
}
