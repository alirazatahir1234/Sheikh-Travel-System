import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/core/subscription/company_account_pause.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/subscription/presentation/account_paused_screen.dart';

FleetSession _driverSession() => const FleetSession(
      accessToken: 'token',
      refreshToken: 'refresh',
      userId: 2,
      tenantId: 1,
      displayName: 'Driver One',
      roles: [FleetRole.driver],
      permissions: FleetPermissions.driverDefaults,
      authMode: AuthMode.driver,
      driverId: 99,
    );

FleetSession _managerSession() => const FleetSession(
      accessToken: 'token',
      refreshToken: 'refresh',
      userId: 1,
      tenantId: 1,
      displayName: 'Ops Manager',
      roles: [FleetRole.fleetManager],
      permissions: [FleetPermissions.tripView],
      authMode: AuthMode.staff,
    );

Widget _app(FleetSession session) {
  final router = GoRouter(
    initialLocation: accountPausedRoute,
    routes: [
      GoRoute(
        path: accountPausedRoute,
        builder: (_, __) => const AccountPausedScreen(),
      ),
      GoRoute(
        path: '/sos',
        builder: (_, __) => const Scaffold(body: Text('SOS screen')),
      ),
    ],
  );
  return ProviderScope(
    overrides: [fleetSessionProvider.overrideWithValue(session)],
    child: MaterialApp.router(routerConfig: router),
  );
}

void main() {
  testWidgets('says the company is paused and that location sharing continues',
      (tester) async {
    await tester.pumpWidget(_app(_driverSession()));
    await tester.pumpAndSettle();

    expect(find.text('Company account paused'), findsOneWidget);
    expect(find.textContaining('Trips and bookings are unavailable'),
        findsOneWidget);
    expect(find.textContaining('Location sharing continues for safety'),
        findsOneWidget);
    expect(find.byKey(const Key('account-paused-retry')), findsOneWidget);
    expect(find.byKey(const Key('account-paused-sign-out')), findsOneWidget);
  });

  testWidgets('a driver can still open SOS from the paused screen',
      (tester) async {
    await tester.pumpWidget(_app(_driverSession()));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('account-paused-sos')));
    await tester.pumpAndSettle();

    expect(find.text('SOS screen'), findsOneWidget);
  });

  testWidgets('staff, who have no SOS screen, are not offered the button',
      (tester) async {
    await tester.pumpWidget(_app(_managerSession()));
    await tester.pumpAndSettle();

    expect(find.text('Company account paused'), findsOneWidget);
    expect(find.byKey(const Key('account-paused-sos')), findsNothing);
  });
}
