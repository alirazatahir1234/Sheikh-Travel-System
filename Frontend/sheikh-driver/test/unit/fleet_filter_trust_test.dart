import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_vehicle_filters.dart';

FleetVehicleLocation _v(
  int id,
  FleetTrackStatus status, {
  bool? ignition,
  int? gsm,
  String? driver,
  bool coords = true,
}) =>
    FleetVehicleLocation(
      vehicleId: id,
      vehicleName: 'V$id',
      registrationNumber: 'REG-$id',
      status: status,
      latitude: coords ? 32.26 : null,
      longitude: coords ? 74.66 : null,
      ignition: ignition,
      gsmSignal: gsm,
      driverName: driver,
    );

void main() {
  // 1 idle (ON, good GSM) · 2 parked (OFF, weak) · 3 offline but its last
  // packet said ON / good GSM · 4 never seen.
  final fleet = [
    _v(1, FleetTrackStatus.idle, ignition: true, gsm: 4, driver: 'Amjad'),
    _v(2, FleetTrackStatus.parked, ignition: false, gsm: 1),
    _v(3, FleetTrackStatus.offline, ignition: true, gsm: 5, driver: 'Tahir'),
    _v(4, FleetTrackStatus.neverSeen, coords: false),
  ];

  List<int> ids(FleetVehicleFilters f) =>
      fleet.where(f.matches).map((v) => v.vehicleId).toList();

  test('Ignition ON ignores an offline vehicle\'s last-known ignition', () {
    expect(
        ids(const FleetVehicleFilters(ignition: FleetIgnitionFilter.on)), [1]);
    expect(
        ids(const FleetVehicleFilters(ignition: FleetIgnitionFilter.off)), [2]);
    expect(
        ids(const FleetVehicleFilters(ignition: FleetIgnitionFilter.unknown)),
        [3, 4]);
  });

  test('GSM good / weak / none only use live readings', () {
    expect(ids(const FleetVehicleFilters(signal: FleetSignalFilter.good)), [1]);
    expect(ids(const FleetVehicleFilters(signal: FleetSignalFilter.weak)), [2]);
    expect(ids(const FleetVehicleFilters(signal: FleetSignalFilter.offline)),
        [3, 4]);
  });

  test('driver assigned / unassigned', () {
    expect(ids(const FleetVehicleFilters(driver: FleetDriverFilter.assigned)),
        [1, 3]);
    expect(ids(const FleetVehicleFilters(driver: FleetDriverFilter.unassigned)),
        [2, 4]);
  });

  test('filters combine (AND) and count as active', () {
    const f = FleetVehicleFilters(
      status: FleetStatusFilterOption.online,
      driver: FleetDriverFilter.assigned,
    );
    expect(ids(f), [1]);
    expect(f.activeCount, 2);
    expect(FleetVehicleFilters.empty.activeCount, 0);
    expect(ids(FleetVehicleFilters.empty), [1, 2, 3, 4]);
  });
}
