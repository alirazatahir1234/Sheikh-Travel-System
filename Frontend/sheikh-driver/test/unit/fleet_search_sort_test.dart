import 'package:flutter_test/flutter_test.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_display.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_vehicle_filters.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/vehicle_live_tracking_notifier.dart';

FleetVehicleLocation _v(
  int id,
  String name,
  FleetTrackStatus status, {
  String? company,
  String? type,
  String? driver,
  double speed = 0,
  DateTime? at,
}) =>
    FleetVehicleLocation(
      vehicleId: id,
      vehicleName: name,
      registrationNumber: 'REG-$id',
      status: status,
      companyName: company,
      vehicleType: type,
      driverName: driver,
      speed: speed,
      lastUpdated: at,
    );

void main() {
  final t0 = DateTime.utc(2026, 12, 13, 8);
  final fleet = [
    _v(1, 'Toyota Corolla', FleetTrackStatus.offline,
        company: 'Sheikh Travel', at: t0.subtract(const Duration(days: 2))),
    _v(2, 'Ali', FleetTrackStatus.parked,
        company: 'Sheikh Travel', driver: 'Amjad Ahmed', at: t0),
    _v(3, 'Every', FleetTrackStatus.idle,
        company: 'Qasim Travels',
        type: 'Van',
        at: t0.subtract(const Duration(seconds: 30))),
    _v(4, 'Hiace', FleetTrackStatus.moving,
        speed: 60, at: t0.subtract(const Duration(minutes: 1))),
    _v(5, 'Chand Unit 1', FleetTrackStatus.neverSeen),
  ];

  group('search', () {
    List<int> hits(String q) => fleet
        .where((v) => matchesFleetSearch(v, q))
        .map((v) => v.vehicleId)
        .toList();

    test('matches company name (kept apart from the vehicle name)', () {
      expect(hits('qasim'), [3]);
      expect(hits('sheikh travel'), [1, 2]);
    });

    test('matches vehicle type, plate and driver', () {
      expect(hits('van'), [3]);
      expect(hits('reg-4'), [4]);
      expect(hits('amjad'), [2]);
    });

    test('blank query matches everything', () {
      expect(hits('  '), [1, 2, 3, 4, 5]);
    });
  });

  group('sort', () {
    List<int> order(FleetSortOption o) =>
        sortFleetVehicles(fleet, o).map((v) => v.vehicleId).toList();

    test('status: moving, idle, parked, then offline and never seen', () {
      expect(order(FleetSortOption.status), [4, 3, 2, 1, 5]);
    });

    test('name is case-insensitive A→Z', () {
      expect(order(FleetSortOption.name), [2, 5, 3, 4, 1]);
    });

    test('last update: newest first, no timestamp last', () {
      expect(order(FleetSortOption.lastUpdate), [2, 3, 4, 1, 5]);
    });

    test('speed: fastest first', () {
      expect(order(FleetSortOption.speed).first, 4);
    });

    test('does not modify the input list', () {
      final before = fleet.map((v) => v.vehicleId).toList();
      sortFleetVehicles(fleet, FleetSortOption.name);
      expect(fleet.map((v) => v.vehicleId).toList(), before);
    });
  });

  group('cleanAddressLine', () {
    test('drops repeated parts, accent-insensitive', () {
      expect(cleanAddressLine('Pasrur, Pasrur, Punjab, Pakistan'),
          'Pasrur, Punjab, Pakistan');
      expect(cleanAddressLine('Pasrur - Zafarwal Road, Pasrūr, Pasrur, Punjab'),
          'Pasrur - Zafarwal Road, Pasrūr, Punjab');
      expect(cleanAddressLine('Derh Pindi, Derh Pindi, Punjab, Pakistan'),
          'Derh Pindi, Punjab, Pakistan');
    });

    test('blank is null', () {
      expect(cleanAddressLine('  '), isNull);
      expect(cleanAddressLine(null), isNull);
    });
  });

  group('live tracking helpers', () {
    GpsPosition p(double lat, double lng, int min, {bool valid = true}) =>
        GpsPosition(
          vehicleId: 1,
          latitude: lat,
          longitude: lng,
          speed: 0,
          timestamp: t0.add(Duration(minutes: min)),
          isGpsValid: valid,
        );

    test('trail is sorted and skips invalid / zero fixes', () {
      final trail = trailFromPositions([
        p(32.2, 74.6, 2),
        p(0, 0, 1),
        p(32.1, 74.5, 0),
        p(32.3, 74.7, 3, valid: false),
      ]);
      expect(trail, const [LatLng(32.1, 74.5), LatLng(32.2, 74.6)]);
    });

    test('live point is appended only when the vehicle moved on', () {
      const a = LatLng(32.1, 74.5);
      expect(
          trailWithLivePoint(const [a], const LatLng(32.1, 74.5)), const [a]);
      expect(trailWithLivePoint(const [a], const LatLng(32.2, 74.5)).length, 2);
    });

    test('summary formatting', () {
      expect(formatDriveMinutes(320), '5h 20m');
      expect(formatDriveMinutes(45), '45m');
      expect(formatDriveMinutes(120), '2h');
      expect(formatTripKm(142.4), '142 km');
      expect(formatTripKm(8.44), '8.4 km');
      expect(formatTripKm(0), '0 km');
    });
  });
}
