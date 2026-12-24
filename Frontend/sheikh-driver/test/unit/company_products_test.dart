import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/subscription/company_products.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';

CompanyContext _company(List<String> keys) => CompanyContext(
      companyId: 1,
      tenantId: 1,
      companyName: 'Nexus Travels',
      enabledModuleKeys: keys,
    );

void main() {
  group('CompanyContext.isWithoutFleet', () {
    test('is true for TravelNexus or Cargo without GPS & Fleet', () {
      final travel = _company(['dashboard', 'users', 'travel-agency']);
      final both = _company(['dashboard', 'travel-agency', 'cargo-clearance']);

      expect(travel.isWithoutFleet, isTrue);
      expect(travel.productNames, ['TravelNexus']);
      expect(both.isWithoutFleet, isTrue);
      expect(both.productNames, ['TravelNexus', 'Cargo & Customs']);
    });

    test('is false as soon as the company has GPS or Fleet', () {
      expect(
          _company(['gps-tracking', 'travel-agency']).isWithoutFleet, isFalse);
      expect(
          _company(['vehicles', 'drivers', 'cargo-clearance']).isWithoutFleet,
          isFalse);
    });

    test('is false when the modules are unknown or name no product', () {
      expect(_company([]).isWithoutFleet, isFalse);
      expect(_company(['dashboard', 'users']).isWithoutFleet, isFalse);
    });

    test('survives being stored and restored with the session', () {
      final restored =
          CompanyContext.fromJson(_company(['cargo-clearance']).toJson());

      expect(restored.isWithoutFleet, isTrue);
    });
  });

  group('noGpsRedirect', () {
    test('sends every page of a company without GPS & Fleet to the notice', () {
      for (final location in ['/dashboard', '/fleet', '/trips/7', '/more']) {
        expect(
          noGpsRedirect(
              isWithoutFleet: true, isLoggedIn: true, location: location),
          noGpsRoute,
          reason: location,
        );
      }
    });

    test('the notice stays, and is left once the company has GPS', () {
      expect(
        noGpsRedirect(
            isWithoutFleet: true, isLoggedIn: true, location: noGpsRoute),
        isNull,
      );
      expect(
        noGpsRedirect(
            isWithoutFleet: false, isLoggedIn: true, location: noGpsRoute),
        '/dashboard',
      );
    });

    test('leaves GPS companies and signed-out users alone', () {
      expect(
        noGpsRedirect(
            isWithoutFleet: false, isLoggedIn: true, location: '/fleet'),
        isNull,
      );
      expect(
        noGpsRedirect(
            isWithoutFleet: true, isLoggedIn: false, location: '/login'),
        isNull,
      );
    });
  });
}
