import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_display.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/fleet_vehicle_tile.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/live_status_dot.dart';

void main() {
  final now = DateTime.now();

  Future<void> pumpTile(WidgetTester tester, FleetVehicleLocation v) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          fleetClockProvider.overrideWith((ref) => Stream.value(now)),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: SingleChildScrollView(
              padding: const EdgeInsets.all(16),
              child: FleetVehicleTile(vehicle: v),
            ),
          ),
        ),
      ),
    );
    // The status dot repeats forever — never pumpAndSettle here.
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 100));
  }

  testWidgets('moving vehicle: company · plate, speed chip, Track live',
      (tester) async {
    await pumpTile(
      tester,
      FleetVehicleLocation(
        vehicleId: 7,
        vehicleName: 'Ali',
        registrationNumber: 'BWY 217',
        companyName: 'Sheikh Travel',
        status: FleetTrackStatus.moving,
        latitude: 32.26,
        longitude: 74.66,
        lastUpdated: now.subtract(const Duration(seconds: 20)),
        speed: 42,
        ignition: true,
        driverName: 'Amjad Ahmed',
        driverPhone: '03001234567',
        hasGps: true,
        address: 'Pasrur, Pasrur, Punjab, Pakistan',
      ),
    );
    expect(tester.takeException(), isNull);
    expect(find.text('Ali'), findsOneWidget);
    expect(find.text('Sheikh Travel · BWY 217'), findsOneWidget);
    expect(find.text('Moving · 42 km/h'), findsOneWidget);
    expect(find.text('42 km/h'), findsOneWidget);
    expect(find.text('ON'), findsOneWidget);
    expect(find.text('Pasrur, Punjab, Pakistan'), findsOneWidget);
    expect(find.text('Driver: Amjad Ahmed'), findsOneWidget);
    expect(find.text('Track live'), findsOneWidget);
    expect(find.byTooltip('Call driver'), findsOneWidget);
    final dot = tester.widget<LiveStatusDot>(find.byType(LiveStatusDot));
    expect(dot.state, LiveDotState.moving);
    expect(dot.pulse, isTrue);
  });

  testWidgets('stale fix shows "Stale" and hides the speed', (tester) async {
    await pumpTile(
      tester,
      FleetVehicleLocation(
        vehicleId: 8,
        vehicleName: 'Hiace',
        registrationNumber: 'LEC-1',
        status: FleetTrackStatus.moving,
        latitude: 32.26,
        longitude: 74.66,
        lastUpdated: now.subtract(const Duration(minutes: 6)),
        speed: 10,
        ignition: true,
        hasGps: true,
      ),
    );
    expect(find.text('Moving · Stale'), findsOneWidget);
    expect(find.text('10 km/h'), findsNothing);
    expect(find.text('6m ago'), findsOneWidget);
    expect(
      tester.widget<LiveStatusDot>(find.byType(LiveStatusDot)).pulse,
      isFalse,
    );
  });

  testWidgets('offline vehicle: warning, Details, no call without phone',
      (tester) async {
    await pumpTile(
      tester,
      FleetVehicleLocation(
        vehicleId: 9,
        vehicleName: 'Toyota Corolla',
        registrationNumber: 'LEC-8825',
        status: FleetTrackStatus.offline,
        latitude: 32.26,
        longitude: 74.66,
        lastUpdated: now.subtract(const Duration(days: 2)),
        driverName: 'Muhammad Tahir',
      ),
    );
    expect(find.text('Offline'), findsOneWidget);
    expect(find.text('Not reporting since 2d'), findsOneWidget);
    expect(find.text('Details'), findsOneWidget);
    expect(find.text('Track live'), findsNothing);
    // The phone button is always there (Figma); greyed out without a number.
    expect(find.byTooltip('Call driver'), findsNothing);
    expect(find.byTooltip('No driver phone'), findsOneWidget);
  });

  testWidgets('stale idle vehicle still reads ignition ON', (tester) async {
    await pumpTile(
      tester,
      FleetVehicleLocation(
        vehicleId: 10,
        vehicleName: 'Every',
        registrationNumber: 'DPT897',
        status: FleetTrackStatus.idle,
        latitude: 32.26,
        longitude: 74.66,
        lastUpdated: now.subtract(const Duration(minutes: 7)),
        ignition: true,
        hasGps: true,
      ),
    );
    expect(find.text('Idle · Stale'), findsOneWidget);
    expect(find.text('ON'), findsOneWidget);
    expect(find.text('—'), findsOneWidget); // speed hidden on a stale fix
  });

  testWidgets('dot does not animate when the phone asks for reduced motion',
      (tester) async {
    await tester.pumpWidget(
      const MediaQuery(
        data: MediaQueryData(disableAnimations: true),
        child: Directionality(
          textDirection: TextDirection.ltr,
          child: Center(child: LiveStatusDot(state: LiveDotState.moving)),
        ),
      ),
    );
    await tester.pump();
    expect(tester.binding.transientCallbackCount, 0);

    await tester.pumpWidget(
      const MediaQuery(
        data: MediaQueryData(),
        child: Directionality(
          textDirection: TextDirection.ltr,
          child: Center(child: LiveStatusDot(state: LiveDotState.moving)),
        ),
      ),
    );
    await tester.pump();
    expect(tester.binding.transientCallbackCount, greaterThan(0));
  });
}
