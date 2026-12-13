import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_status.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_vehicle_filters.dart';

FleetVehicleLocation _v(int id, FleetTrackStatus status) =>
    FleetVehicleLocation(
      vehicleId: id,
      vehicleName: 'V$id',
      registrationNumber: 'REG-$id',
      status: status,
    );

void main() {
  // Live-map case: 2 online = 1 idle + 1 with no ignition reading.
  final fleet = [
    _v(1, FleetTrackStatus.idle),
    _v(2, FleetTrackStatus.unknown),
    _v(3, FleetTrackStatus.offline),
    _v(4, FleetTrackStatus.neverSeen),
  ];

  List<int> ids(FleetStatusFilterOption o) => fleet
      .where(FleetVehicleFilters(status: o).matches)
      .map((v) => v.vehicleId)
      .toList();

  test('activity chips (incl. Unknown) add up to Online', () {
    final k = deriveFleetKpisFromLocations(fleet);
    expect(k.online, 2);
    expect(k.idle, 1);
    expect(k.unknown, 1);
    expect(k.moving + k.idle + k.parked + k.unknown + k.sos, k.online);
  });

  test('Online filter excludes offline and never-seen vehicles', () {
    expect(ids(FleetStatusFilterOption.online), [1, 2]);
    expect(ids(FleetStatusFilterOption.all), [1, 2, 3, 4]);
  });

  test('Unknown filter matches only the unknown-status vehicle', () {
    expect(ids(FleetStatusFilterOption.unknown), [2]);
  });

  test('KPI status maps unknown to its own filter, SOS to online', () {
    expect(
      FleetVehicleFilters.fromKpiStatus(FleetTrackStatus.unknown),
      FleetStatusFilterOption.unknown,
    );
    expect(
      FleetVehicleFilters.fromKpiStatus(FleetTrackStatus.sos),
      FleetStatusFilterOption.online,
    );
  });
}
