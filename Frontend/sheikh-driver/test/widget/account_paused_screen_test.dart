import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/core/subscription/company_account_pause.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/gps/services/location_queue.dart';
import 'package:sheikh_go_driver/features/subscription/presentation/account_paused_screen.dart';

/// Counts sign-outs without touching storage or the network.
class _FakeAuthRepository extends ChangeNotifier implements AuthRepository {
  int logoutCalls = 0;

  @override
  Future<void> logout() async => logoutCalls++;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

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

Widget _app(FleetSession session, {_FakeAuthRepository? auth}) {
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
    overrides: [
      fleetSessionProvider.overrideWithValue(session),
      if (auth != null) authRepositoryProvider.overrideWith((_) => auth),
    ],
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

  group('sign-out deletes unsynced work, so it warns first', () {
    setUpAll(() async {
      await LocationQueue.init();
    });

    tearDown(() async {
      await LocationQueue.clear();
    });

    testWidgets('nothing pending: one tap signs out', (tester) async {
      await tester.runAsync(LocationQueue.clear);
      final auth = _FakeAuthRepository();
      await tester.pumpWidget(_app(_driverSession(), auth: auth));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('account-paused-sign-out')));
      await tester.pumpAndSettle();

      expect(find.byType(AlertDialog), findsNothing);
      expect(auth.logoutCalls, 1);
    });

    testWidgets('unsynced GPS points: asks first, and Cancel keeps the session',
        (tester) async {
      await tester.runAsync(() => LocationQueue.enqueue(QueuedLocation(
            vehicleId: 4,
            lat: 31.5,
            lng: 74.3,
            speed: 30,
            ts: DateTime.utc(2026, 12, 1).millisecondsSinceEpoch,
          )));
      final auth = _FakeAuthRepository();
      await tester.pumpWidget(_app(_driverSession(), auth: auth));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('account-paused-sign-out')));
      await tester.pumpAndSettle();

      expect(find.byType(AlertDialog), findsOneWidget);
      expect(find.textContaining('not synced yet'), findsOneWidget);

      await tester.tap(find.byKey(const Key('sign-out-warning-cancel')));
      await tester.pumpAndSettle();
      expect(auth.logoutCalls, 0);

      await tester.tap(find.byKey(const Key('account-paused-sign-out')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('sign-out-warning-confirm')));
      await tester.pumpAndSettle();
      expect(auth.logoutCalls, 1);
    });
  });

  testWidgets('staff, who have no SOS screen, are not offered the button',
      (tester) async {
    await tester.pumpWidget(_app(_managerSession()));
    await tester.pumpAndSettle();

    expect(find.text('Company account paused'), findsOneWidget);
    expect(find.byKey(const Key('account-paused-sos')), findsNothing);
  });
}
