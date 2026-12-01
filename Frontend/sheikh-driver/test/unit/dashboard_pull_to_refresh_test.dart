import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/dashboard/data/dashboard_api.dart';
import 'package:sheikh_go_driver/features/dashboard/domain/dashboard_models.dart';
import 'package:sheikh_go_driver/features/dashboard/domain/dashboard_role.dart';
import 'package:sheikh_go_driver/features/dashboard/presentation/dashboard_notifier.dart';

RoleDashboardData _data(String name) => RoleDashboardData(
      role: DashboardRole.driver,
      displayName: name,
      widgets: const [],
      quickActions: const [],
    );

class _FakeApi implements DashboardApi {
  Future<RoleDashboardData> Function() next = () async => _data('first');

  @override
  Future<RoleDashboardData> getRoleDashboard() => next();

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

final _driver = FleetSession(
  accessToken: 'a',
  refreshToken: 'r',
  userId: 7,
  tenantId: 3,
  displayName: 'Driver',
  roles: const [FleetRole.driver],
  permissions: FleetPermissions.driverDefaults,
  authMode: AuthMode.driver,
  driverId: 70,
);

/// Low #22: pull-to-refresh used to swap the whole dashboard for the
/// skeleton, and a failed refresh replaced good data with the error page.
void main() {
  late _FakeApi api;
  late ProviderContainer c;

  setUp(() async {
    api = _FakeApi();
    c = ProviderContainer(overrides: [
      dashboardApiProvider.overrideWithValue(api),
      fleetSessionProvider.overrideWithValue(_driver),
    ]);
    c.listen(dashboardProvider, (_, __) {});
    await c.read(dashboardProvider.future);
  });

  tearDown(() => c.dispose());

  test('the current data stays visible while refreshing', () async {
    final gate = Completer<RoleDashboardData>();
    api.next = () => gate.future;

    final pending = c.read(dashboardProvider.notifier).pullToRefresh();
    final during = c.read(dashboardProvider);
    expect(during.isLoading, isTrue);
    expect(during.valueOrNull?.displayName, 'first');

    gate.complete(_data('second'));
    expect(await pending, isNull);
    expect(c.read(dashboardProvider).valueOrNull?.displayName, 'second');
  });

  test('a failed refresh keeps the old data and reports the error', () async {
    api.next = () async => throw StateError('offline');

    final error = await c.read(dashboardProvider.notifier).pullToRefresh();
    expect(error, isA<StateError>());
    final after = c.read(dashboardProvider);
    expect(after.hasError, isFalse);
    expect(after.isLoading, isFalse);
    expect(after.valueOrNull?.displayName, 'first');
  });
}
