import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_status.dart';

void main() {
  FleetVehicleLocation row({required DateTime lastUpdated}) => mapLiveFleetRow({
        'vehicleId': 1,
        'vehicleName': 'Unit 1',
        'latitude': 32.26,
        'longitude': 74.66,
        'speed': 0,
        'ignition': true,
        'hasGpsDevice': true,
        'lastUpdated': lastUpdated.toUtc().toIso8601String(),
      });

  group('rederiveStatuses', () {
    test('fresh vehicle stays online (idle); list instance is reused', () {
      final now = DateTime.now().toUtc();
      final rows = [row(lastUpdated: now)];
      expect(rows.single.status, FleetTrackStatus.idle);
      final next = rederiveStatuses(rows, now: now);
      expect(identical(next, rows), isTrue);
    });

    test('silent tracker crosses the offline threshold without a refresh', () {
      final loadedAt = DateTime.now().toUtc();
      final rows = [row(lastUpdated: loadedAt)];
      expect(rows.single.status, FleetTrackStatus.idle); // online at load

      // 11 minutes later, no SignalR message arrived for this vehicle.
      final later = loadedAt.add(const Duration(minutes: 11));
      final next = rederiveStatuses(rows, now: later);
      expect(identical(next, rows), isFalse);
      expect(next.single.status, FleetTrackStatus.offline);

      final kpis = deriveFleetKpisFromLocations(next);
      expect(kpis.online, 0);
      expect(kpis.offline, 1);
    });

    test('tracker-less rows are left untouched', () {
      final rows = [
        mapLiveFleetRow({
          'vehicleId': 2,
          'vehicleName': 'No tracker',
          'hasGpsDevice': false,
          'latitude': 32.0,
          'longitude': 74.0,
        }),
      ];
      expect(rows.single.status, FleetTrackStatus.offline);
      final next = rederiveStatuses(rows);
      expect(identical(next, rows), isTrue);
    });
  });
}
