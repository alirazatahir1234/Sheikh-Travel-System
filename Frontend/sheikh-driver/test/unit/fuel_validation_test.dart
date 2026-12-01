import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fuel/domain/fuel_model.dart';
import 'package:sheikh_go_driver/features/fuel/domain/fuel_validation.dart';

FuelLog _log(int vehicleId, double? odo) => FuelLog(
      id: 1,
      vehicleId: vehicleId,
      liters: 30,
      pricePerLiter: 280,
      totalCost: 8400,
      fuelDate: DateTime.utc(2026, 11, 30),
      odometerReading: odo,
    );

void main() {
  group('price per liter', () {
    test('0 is refused like the server does', () {
      expect(validatePricePerLiter('0'), isNotNull);
      expect(validatePricePerLiter('-5'), isNotNull);
      expect(validatePricePerLiter(''), 'Required');
      expect(validatePricePerLiter('abc'), isNotNull);
    });
    test('a real price passes, with a comma decimal too', () {
      expect(validatePricePerLiter('280'), isNull);
      expect(validatePricePerLiter('279,5'), isNull);
    });
  });

  group('odometer', () {
    test('0 and non-numbers are refused', () {
      expect(validateOdometer('0'), isNotNull);
      expect(validateOdometer('-1'), isNotNull);
      expect(validateOdometer('45.2'), 'Invalid');
      expect(validateOdometer(' '), 'Required');
    });
    test('a whole positive number passes', () {
      expect(validateOdometer('45210'), isNull);
    });
  });

  group('last reading and warnings', () {
    final history = [
      _log(7, 45000),
      _log(7, 45800),
      _log(9, 120000),
      _log(7, null),
    ];

    test('uses the highest reading of the same vehicle only', () {
      expect(lastOdometerFor(7, history), 45800);
      expect(lastOdometerFor(9, history), 120000);
      expect(lastOdometerFor(3, history), isNull);
      expect(lastOdometerFor(null, history), isNull);
    });

    test('a lower reading asks for confirmation', () {
      final w = odometerWarning(reading: 45100, last: 45800);
      expect(w, contains('lower than the last fill-up'));
      expect(w, contains('45,800 km'));
    });

    test('a jump over 1,500 km asks for confirmation', () {
      expect(odometerWarning(reading: 47301, last: 45800),
          contains('1,501 km more'));
      expect(odometerWarning(reading: 47300, last: 45800), isNull);
    });

    test('a normal reading or no history needs no confirmation', () {
      expect(odometerWarning(reading: 46100, last: 45800), isNull);
      expect(odometerWarning(reading: 10, last: null), isNull);
    });
  });
}
