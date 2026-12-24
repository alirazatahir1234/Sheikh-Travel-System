import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/geofence_distance.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/geofence_models.dart';

void main() {
  const square =
      '{"type":"Polygon","coordinates":[[[74.30,31.50],[74.40,31.50],[74.40,31.60],[74.30,31.60],[74.30,31.50]]]}';

  test('Feature-wrapped GeoJSON parses', () {
    final ring = parseGeofenceRing(
      '{"type":"Feature","geometry":$square}',
    );
    expect(ring, hasLength(4));
    expect(ring.first.lat, 31.50);
    expect(ring.first.lng, 74.30);
  });

  test('GeoJSON that cannot be read is an empty ring', () {
    expect(parseGeofenceRing('{bad'), isEmpty);
    expect(parseGeofenceRing(null), isEmpty);
  });

  test('ring → GeoJSON round-trips and closes the ring', () {
    final ring = [
      (lat: 31.5, lng: 74.3),
      (lat: 31.5, lng: 74.4),
      (lat: 31.6, lng: 74.4),
    ];
    final json = geofenceRingToGeoJson(ring);
    expect(json, contains('[74.3,31.5]]]'));
    expect(parseGeofenceRing(json), ring);
  });

  test('client geometry validation mirrors server rules', () {
    expect(
        validateGeofenceGeometry(circle: true, radiusMeters: 300), isNotNull);
    expect(
      validateGeofenceGeometry(circle: true, hasCenter: true, radiusMeters: 10),
      isNotNull,
    );
    expect(
      validateGeofenceGeometry(
          circle: true, hasCenter: true, radiusMeters: 300),
      isNull,
    );
    const a = (lat: 31.5, lng: 74.3);
    expect(validateGeofenceGeometry(circle: false, vertices: [a, a, a]),
        isNotNull);
    expect(
      validateGeofenceGeometry(
        circle: false,
        vertices: [a, (lat: 31.5, lng: 74.4), (lat: 31.6, lng: 74.4)],
      ),
      isNull,
    );
  });

  test('draft carries alert rule flags and vehicle assignments', () {
    final json = const GeofenceDraft(
      name: 'Depot',
      category: 'Depot',
      areaType: 'circle',
      radiusMeters: 300,
      alertOnEnter: true,
      alertOnExit: false,
      vehicleIds: [4, 7],
    ).toJson();
    expect(json['alertOnEnter'], isTrue);
    expect(json['alertOnExit'], isFalse);
    expect(json['vehicleIds'], [4, 7]);
  });

  test('vehicle state parses PascalCase or camelCase', () {
    final s = GeofenceVehicleState.fromJson({
      'GeofenceId': 3,
      'VehicleId': 9,
      'IsInside': true,
      'RegistrationNumber': 'LEA-123',
      'LastPositionUtc': '2026-11-03T06:00:00',
    });
    expect(s.geofenceId, 3);
    expect(s.isInside, isTrue);
    expect(s.vehicleLabel, 'LEA-123');
    expect(s.plate, 'LEA-123');
    expect(s.lastPositionUtc, DateTime.utc(2026, 11, 3, 6));
  });

  group('radius', () {
    test('a dragged radius lands on a step that suits its size', () {
      expect(geofenceRoundRadius(104), 100);
      expect(geofenceRoundRadius(2340), 2300);
      expect(geofenceRoundRadius(15240), 15000);
      expect(geofenceRoundRadius(3), 50);
      expect(geofenceRoundRadius(90000), 50000);
    });

    test('+ and - give round sizes and undo each other', () {
      expect(geofenceStepRadius(500, up: true), 550);
      expect(geofenceStepRadius(550, up: false), 500);
      expect(geofenceStepRadius(1000, up: true), 1500);
      expect(geofenceStepRadius(1500, up: false), 1000);
      expect(geofenceStepRadius(1000, up: false), 950);
      expect(geofenceStepRadius(10000, up: true), 15000);
      expect(geofenceStepRadius(15000, up: false), 10000);
      // A size set in the ERP goes to the next round one.
      expect(geofenceStepRadius(325, up: true), 350);
      expect(geofenceStepRadius(325, up: false), 300);
    });

    test('+ and - stop at 50 m and 50 km', () {
      expect(geofenceStepRadius(50, up: false), 50);
      expect(geofenceStepRadius(50000, up: true), 50000);
    });
  });
}
