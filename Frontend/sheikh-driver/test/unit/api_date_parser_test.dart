import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/time/api_date_parser.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_status.dart';
import 'package:sheikh_go_driver/features/fleet/domain/gps_freshness.dart';

void main() {
  group('parseApiUtcDate', () {
    test('treats timezone-less ISO date-time from SQL/Dapper as UTC', () {
      final parsed = parseApiUtcDate('2026-12-06T10:29:00');
      expect(parsed, isNotNull);
      expect(parsed!.isUtc, isTrue);
      expect(parsed, DateTime.utc(2026, 12, 6, 10, 29, 0));
    });

    test('preserves explicit Z and offset timestamps in UTC', () {
      expect(
        parseApiUtcDate('2026-12-06T10:29:00Z'),
        DateTime.utc(2026, 12, 6, 10, 29, 0),
      );
      expect(
        parseApiUtcDate('2026-12-06T15:29:00+05:00'),
        DateTime.utc(2026, 12, 6, 10, 29, 0),
      );
    });

    test('does not shift date-only strings backward across midnight', () {
      final d = parseApiUtcDate('2026-12-06');
      expect(d, isNotNull);
      expect(d!.year, 2026);
      expect(d.month, 12);
      expect(d.day, 6);
    });

    test('prevents +5h PKT drift in relative freshness and live status', () {
      // Backend sent 10:29:00 without trailing Z; current UTC time is 10:33:00 (4m later).
      final fix = parseApiUtcDate('2026-12-06T10:29:00');
      final nowUtc = DateTime.utc(2026, 12, 6, 10, 33, 0);

      expect(formatRelativeAge(fix, now: nowUtc), '4m ago');
      expect(
        resolveFleetStatus(
          speed: 0,
          ignition: false,
          lastUpdated: fix,
          hasGps: true,
          now: nowUtc,
        ),
        FleetTrackStatus.parked,
      );
    });

    test('GpsPosition.fromJson parses bare ISO timestamp as UTC', () {
      final pos = GpsPosition.fromJson({
        'vehicleId': 42,
        'latitude': 31.5204,
        'longitude': 74.3587,
        'speed': 35,
        'ignition': true,
        'timestamp': '2026-12-06T10:32:30',
      });
      expect(pos.timestamp.isUtc, isTrue);
      expect(pos.timestamp, DateTime.utc(2026, 12, 6, 10, 32, 30));
    });
  });
}
