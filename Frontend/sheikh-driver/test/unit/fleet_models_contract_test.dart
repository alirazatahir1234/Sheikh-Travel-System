import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';

/// The API (controllers and SignalR) serializes camelCase. fleet_models.dart
/// used to read every field twice (camel, then Pascal); the Pascal copies
/// hid contract drift and were removed (Low #28). These samples use the
/// field names the API sends.
void main() {
  test('GET /gps/live row (PositionDto)', () {
    final p = GpsPosition.fromJson({
      'vehicleId': 17,
      'latitude': 31.5204,
      'longitude': 74.3587,
      'speed': 42.5,
      'timestamp': '2026-12-01T05:30:00Z',
      'driverId': 4,
      'heading': 270,
      'ignition': true,
      'fuelLevel': 61,
      'gsmSignal': 4,
      'address': 'Mall Road, Lahore',
      'alarmType': null,
      'isGpsValid': true,
    });
    expect(p.vehicleId, 17);
    expect(p.latitude, 31.5204);
    expect(p.speed, 42.5);
    expect(p.timestamp, DateTime.utc(2026, 12, 1, 5, 30));
    expect(p.heading, 270);
    expect(p.ignition, isTrue);
    expect(p.address, 'Mall Road, Lahore');
  });

  test('GET /vehicles row (VehicleListItem)', () {
    final v = VehicleListItem.fromJson({
      'id': 9,
      'name': 'Hiace 12',
      'registrationNumber': 'LEA-1234',
      'status': 'Active',
      'make': 'Toyota',
      'driverName': 'Imran',
      'gpsOnline': true,
      'hasGpsDevice': true,
      'locationLatitude': 31.5,
      'locationLongitude': 74.3,
      'locationLastUpdate': '2026-12-01T05:00:00Z',
    });
    expect(v.id, 9);
    expect(v.registrationNumber, 'LEA-1234');
    expect(v.gpsOnline, isTrue);
    expect(v.locationLatitude, 31.5);
    expect(v.locationLastUpdate, isNotNull);
  });

  test('GET /gps/geofences row (GpsGeofenceItem)', () {
    final g = GpsGeofenceItem.fromJson({
      'id': 3,
      'name': 'Depot',
      'areaType': 'Circle',
      'centerLat': 31.52,
      'centerLng': 74.35,
      'radiusMeters': 250,
      'isActive': true,
      'assignedVehicleCount': 5,
      'alertOnEnter': true,
    });
    expect(g.name, 'Depot');
    expect(g.radiusMeters, 250);
    expect(g.assignedVehicleCount, 5);
    expect(g.alertOnEnter, isTrue);
    expect(g.alertOnExit, isFalse);
  });

  test('PascalCase keys are no longer read (camelCase is the contract)', () {
    final p = GpsPosition.fromJson({'VehicleId': 17, 'Speed': 42.5});
    expect(p.vehicleId, 0);
    expect(p.speed, 0);
  });

  test('fleet_models.dart has no PascalCase fallbacks left', () {
    final src =
        File('lib/features/fleet/domain/fleet_models.dart').readAsStringSync();
    expect(RegExp(r"\['[A-Z]\w*'\]").allMatches(src), isEmpty);
  });
}
