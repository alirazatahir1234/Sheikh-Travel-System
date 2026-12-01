import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/alerts/domain/gps_alert_models.dart';
import 'package:sheikh_go_driver/features/earnings/domain/earnings_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';

/// M093: parsers must not invent now() or 0,0 for missing fields.
void main() {
  final epoch = DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);

  group('GpsPosition coordinates', () {
    test('a reading with no coordinates is not a valid fix', () {
      final p = GpsPosition.fromJson({'vehicleId': 5});
      expect(p.hasCoordinates, isFalse);
      expect(p.isGpsValid, isFalse);
    });

    test('an explicit 0,0 is treated as no fix, not the Gulf of Guinea', () {
      final p = GpsPosition.fromJson(
          {'vehicleId': 5, 'latitude': 0, 'longitude': 0, 'isGpsValid': true});
      expect(p.hasCoordinates, isFalse);
      expect(p.isGpsValid, isFalse);
    });

    test('real coordinates stay valid', () {
      final p = GpsPosition.fromJson({
        'vehicleId': 5,
        'latitude': 24.86,
        'longitude': 67.01,
        'isGpsValid': true,
      });
      expect(p.hasCoordinates, isTrue);
      expect(p.isGpsValid, isTrue);
    });
  });

  group('timestamps default to the epoch sentinel, never now()', () {
    test('alert without a timestamp reads as very old, not fresh', () {
      final e = GpsAlertEvent.fromJson({'id': 1});
      expect(e.timestamp, epoch);
    });

    test('earnings day without a date is not today', () {
      final d = EarningsDay.fromJson({'amount': 10});
      expect(d.date, epoch);
    });
  });
}
