import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator/geolocator.dart';
import 'package:sheikh_go_driver/features/sos/domain/sos_position.dart';

Position _at(DateTime t) => Position(
      latitude: 31.5,
      longitude: 74.3,
      timestamp: t,
      accuracy: 10,
      altitude: 0,
      altitudeAccuracy: 0,
      heading: 0,
      headingAccuracy: 0,
      speed: 0,
      speedAccuracy: 0,
    );

void main() {
  final now = DateTime(2026, 12, 1, 14);

  test('a live fix wins', () {
    final live = _at(now);
    expect(chooseSosPosition(live: live, lastKnown: _at(now), now: now), live);
  });

  test('a recent last-known fix is used when there is no live one', () {
    final last = _at(now.subtract(const Duration(seconds: 90)));
    expect(chooseSosPosition(lastKnown: last, now: now), last);
  });

  test('an old last-known fix is never sent as the SOS location', () {
    final last = _at(now.subtract(const Duration(hours: 3)));
    expect(chooseSosPosition(lastKnown: last, now: now), isNull);
  });
}
