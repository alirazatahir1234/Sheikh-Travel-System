import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/gps_freshness_state.dart';

/// Low #27 (rest): one Live / Stale / Offline value for all three position
/// models, with the ERP thresholds (5 min live, 30 min offline; SG-04).
void main() {
  final now = DateTime.utc(2026, 12, 1, 9);
  GpsFreshness at(Duration ago) =>
      gpsFreshnessOf(now.subtract(ago), now: now);

  test('boundaries', () {
    expect(at(Duration.zero), GpsFreshness.live);
    expect(at(const Duration(seconds: 300)), GpsFreshness.live);
    expect(at(const Duration(seconds: 301)), GpsFreshness.stale);
    expect(at(const Duration(minutes: 30)), GpsFreshness.stale);
    expect(at(const Duration(minutes: 30, seconds: 1)), GpsFreshness.offline);
    expect(gpsFreshnessOf(null, now: now), GpsFreshness.offline);
  });

  test('a fix from a phone clock slightly ahead is still live', () {
    expect(at(const Duration(seconds: -30)), GpsFreshness.live);
  });

  test('every position model exposes the same value', () {
    final recent = DateTime.now().subtract(const Duration(seconds: 30));
    final old = DateTime.now().subtract(const Duration(hours: 3));

    final position = GpsPosition.fromJson({
      'vehicleId': 1,
      'latitude': 31.5,
      'longitude': 74.3,
      'speed': 40,
      'timestamp': recent.toUtc().toIso8601String(),
    });
    expect(position.freshness, GpsFreshness.live);

    final info = VehicleGpsInfo.fromJson({
      'lastUpdate': old.toUtc().toIso8601String(),
    });
    expect(info.freshness, GpsFreshness.offline);

    final missing = GpsPosition.fromJson({'vehicleId': 1});
    expect(missing.freshness, GpsFreshness.offline,
        reason: 'no timestamp must never read as live');
  });
}
