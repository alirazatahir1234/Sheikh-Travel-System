import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/errors/app_exception.dart';
import 'package:sheikh_go_driver/features/alerts/domain/gps_alert_models.dart';
import 'package:sheikh_go_driver/features/anomalies/domain/fleet_anomaly.dart';
import 'package:sheikh_go_driver/features/anomalies/presentation/anomalies_screen.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/sos_dispatch/domain/sos_event.dart';
import 'package:sheikh_go_driver/features/sos_dispatch/presentation/sos_dispatch_screen.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';

FleetSession _session(List<String> permissions) => FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: 1,
      tenantId: 1,
      displayName: 'Test',
      roles: const [FleetRole.fleetManager],
      permissions: permissions,
      authMode: AuthMode.staff,
    );

Widget _app(Widget screen, List<Override> overrides, List<String> perms) =>
    ProviderScope(
      overrides: [
        fleetSessionProvider.overrideWithValue(_session(perms)),
        ...overrides,
      ],
      child: MaterialApp(
        locale: const Locale('en'),
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        home: screen,
      ),
    );

SosEvent _sos() => SosEvent.fromJson({
      'id': 9,
      'createdAt': DateTime.now().toUtc().toIso8601String(),
      'status': 'Open',
      'driverName': 'Test Driver',
      'driverPhone': '03000000000',
      'latitude': null,
      'longitude': null,
    });

void main() {
  group('SOS alerts', () {
    testWidgets('open SOS shows the driver, call and resolve', (tester) async {
      await tester.pumpWidget(_app(const SosDispatchScreen(), [
        sosEventsProvider.overrideWith((ref, open) async => [_sos()]),
        trackerSosProvider
            .overrideWith((ref, open) async => const <GpsAlertEvent>[]),
      ], [
        FleetPermissions.gpsAlertView,
        FleetPermissions.gpsAlertResolve,
      ]));
      await tester.pumpAndSettle();
      expect(find.text('Test Driver'), findsOneWidget);
      expect(find.text('Call driver'), findsOneWidget);
      expect(find.text('No location was sent'), findsOneWidget);
      expect(find.text('Resolve'), findsOneWidget);
    });

    testWidgets('no resolve button without the permission', (tester) async {
      await tester.pumpWidget(_app(const SosDispatchScreen(), [
        sosEventsProvider.overrideWith((ref, open) async => [_sos()]),
        trackerSosProvider
            .overrideWith((ref, open) async => const <GpsAlertEvent>[]),
      ], [
        FleetPermissions.gpsAlertView,
      ]));
      await tester.pumpAndSettle();
      expect(find.text('Resolve'), findsNothing);
    });

    testWidgets('a failed load never reads as "No open SOS"', (tester) async {
      await tester.pumpWidget(_app(const SosDispatchScreen(), [
        sosEventsProvider.overrideWith(
            (ref, open) async => throw const ValidationException('offline')),
        trackerSosProvider
            .overrideWith((ref, open) async => const <GpsAlertEvent>[]),
      ], [
        FleetPermissions.gpsAlertView,
      ]));
      await tester.pumpAndSettle();
      expect(find.text('No open SOS'), findsNothing);
      expect(find.text('Try again'), findsOneWidget);
    });
  });

  group('Driving anomalies', () {
    FleetAnomaly anomaly() => FleetAnomaly.fromJson({
          'id': 4,
          'vehicleId': 2,
          'vehicleName': 'Test Van',
          'anomalyType': 'off_route',
          'severity': 'High',
          'createdAtUtc': DateTime.now().toUtc().toIso8601String(),
          'isReviewed': false,
        });

    testWidgets('names the event and offers review to editors only',
        (tester) async {
      Future<void> pump(List<String> perms) async {
        await tester.pumpWidget(_app(
          AnomaliesScreen(key: ValueKey(perms.length)),
          [
            anomaliesProvider.overrideWith((ref, _) async => [anomaly()])
          ],
          perms,
        ));
        await tester.pumpAndSettle();
      }

      await pump(
          [FleetPermissions.vehicleView, FleetPermissions.vehicleUpdate]);
      expect(find.text('Off route'), findsOneWidget);
      expect(find.text('Test Van'), findsOneWidget);
      expect(find.text('Mark as reviewed'), findsOneWidget);

      await tester.pumpWidget(const SizedBox());
      await pump([FleetPermissions.vehicleView]);
      expect(find.text('Off route'), findsOneWidget);
      expect(find.text('Mark as reviewed'), findsNothing);
    });

    testWidgets('empty list explains itself', (tester) async {
      await tester.pumpWidget(_app(
        const AnomaliesScreen(),
        [
          anomaliesProvider
              .overrideWith((ref, _) async => const <FleetAnomaly>[])
        ],
        const [FleetPermissions.vehicleView],
      ));
      await tester.pumpAndSettle();
      expect(find.text('No driving anomalies'), findsOneWidget);
    });
  });
}
