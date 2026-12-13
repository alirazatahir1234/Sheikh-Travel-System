import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/data/admin_cross_tenant_api.dart';
import 'package:sheikh_go_driver/features/fleet/data/fleet_api.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';
import 'package:sheikh_go_driver/features/fleet/services/fleet_realtime_service.dart';

/// Company filter and FleetHub data die with the session: after A signs out
/// and B signs in on the same phone, nothing of A's fleet is visible to B.

const _superAdminA = FleetSession(
  accessToken: 'a',
  refreshToken: 'ra',
  userId: 10,
  tenantId: 1,
  displayName: 'Platform Admin A',
  roles: [FleetRole.superAdmin],
  permissions: [FleetPermissions.gpsView, FleetPermissions.vehicleView],
  authMode: AuthMode.staff,
);

const _managerB = FleetSession(
  accessToken: 'b',
  refreshToken: 'rb',
  userId: 20,
  tenantId: 2,
  displayName: 'Fleet Manager B',
  roles: [FleetRole.fleetManager],
  permissions: [FleetPermissions.gpsView, FleetPermissions.vehicleView],
  authMode: AuthMode.staff,
);

FleetVehicleLocation _vehicle(int id) => FleetVehicleLocation(
      vehicleId: id,
      vehicleName: 'V$id',
      registrationNumber: 'REG-$id',
      status: FleetTrackStatus.parked,
    );

/// Tenant B's roster (normal fleet API).
class _FakeFleetApi extends FleetApi {
  _FakeFleetApi() : super(Dio());

  @override
  Future<GpsFleetStatusKpis> getFleetStatusLocal() async =>
      GpsFleetStatusKpis.empty;

  @override
  Future<FleetOpsDashboard> getOpsDashboard() async => FleetOpsDashboard.empty;

  @override
  Future<List<FleetVehicleLocation>> getLiveFleet() async => [_vehicle(201)];
}

/// Super Admin A's cross-company roster; [gate] holds a load open.
class _FakeAdminApi extends AdminCrossTenantApi {
  _FakeAdminApi() : super(Dio());

  Completer<void>? gate;

  @override
  Future<List<FleetVehicleLocation>> getVehicles({
    int? companyId,
    int page = 1,
    int pageSize = 200,
  }) async {
    final g = gate;
    if (g != null) await g.future;
    return [_vehicle(101), _vehicle(102)];
  }
}

Set<int> _ids(AsyncValue<FleetHubState>? v) =>
    v?.valueOrNull?.locations.map((l) => l.vehicleId).toSet() ?? <int>{};

Future<void> _settle() async {
  for (var i = 0; i < 5; i++) {
    await Future<void>.delayed(Duration.zero);
  }
}

void main() {
  late StateProvider<FleetSession?> current;
  late _FakeAdminApi adminApi;
  late ProviderContainer container;

  setUp(() async {
    FlutterSecureStorage.setMockInitialValues({});
    AuthHeaderCache.invalidate();
    final prefs = Hive.box<dynamic>('prefs');
    await prefs.deleteAll(
      prefs.keys
          .where(
              (k) => k is String && k.startsWith(platformCompanyFilterHiveKey))
          .toList(),
    );
    current = StateProvider<FleetSession?>((_) => _superAdminA);
    adminApi = _FakeAdminApi();
    container = ProviderContainer(
      overrides: [
        fleetSessionProvider.overrideWith((ref) => ref.watch(current)),
        fleetApiProvider.overrideWithValue(_FakeFleetApi()),
        adminCrossTenantApiProvider.overrideWithValue(adminApi),
      ],
    );
  });

  tearDown(() async {
    container.dispose();
    await FleetRealtimeService.instance.disconnect();
  });

  test('sessionScopeKeyProvider is tenantId:userId, null when signed out',
      () async {
    expect(container.read(sessionScopeKeyProvider), '1:10');
    container.read(current.notifier).state = null;
    expect(container.read(sessionScopeKeyProvider), isNull);
    container.read(current.notifier).state = _managerB;
    expect(container.read(sessionScopeKeyProvider), '2:20');
  });

  test('sign-out then another account: none of A\'s fleet reaches B', () async {
    // A (Super Admin) opens the fleet screen.
    final subA = container.listen(fleetHubProvider, (_, __) {});
    await container.read(fleetHubProvider.future);
    expect(_ids(container.read(fleetHubProvider)), {101, 102});
    expect(FleetRealtimeService.instance.identity, '1:10');
    expect(FleetRealtimeService.instance.wantsConnection, isTrue);

    await _settle(); // filter _restore
    await container.read(platformCompanyFilterProvider.notifier).select(7);
    expect(Hive.box<dynamic>('prefs').get('$platformCompanyFilterHiveKey:1:10'),
        7);
    expect(container.read(platformCompanyFilterProvider), 7);

    // Sign out: the shell unmounts, the session goes.
    subA.close();
    container.read(current.notifier).state = null;
    await container.pump();
    await _settle();

    expect(container.exists(fleetHubProvider), isFalse);
    expect(FleetRealtimeService.instance.wantsConnection, isFalse);
    expect(FleetRealtimeService.instance.identity, isNull);
    expect(container.read(platformCompanyFilterProvider), isNull);
    await _settle();
    expect(
      await const FlutterSecureStorage()
          .read(key: platformCompanyFilterStorageKey),
      isNull,
    );

    // B (normal manager, another tenant) signs in on the same phone.
    container.read(current.notifier).state = _managerB;
    final seen = <AsyncValue<FleetHubState>>[];
    final subB = container.listen(
      fleetHubProvider,
      (_, next) => seen.add(next),
      fireImmediately: true,
    );
    await container.read(fleetHubProvider.future);
    await _settle();

    expect(_ids(container.read(fleetHubProvider)), {201});
    for (final v in seen) {
      expect(_ids(v).intersection({101, 102}), isEmpty);
    }
    expect(container.read(platformCompanyFilterProvider), isNull);
    expect(FleetRealtimeService.instance.identity, '2:20');
    subB.close();
  });

  test('a fleet load started for A never lands after the switch to B',
      () async {
    final sub = container.listen(fleetHubProvider, (_, __) {});
    await container.read(fleetHubProvider.future);
    expect(_ids(container.read(fleetHubProvider)), {101, 102});

    // A's refresh is still in flight when the account changes while the
    // fleet screen stays mounted.
    adminApi.gate = Completer<void>();
    final pending = container.read(fleetHubProvider.notifier).refresh();
    container.read(current.notifier).state = _managerB;
    await container.pump();
    await container.read(fleetHubProvider.future);
    expect(_ids(container.read(fleetHubProvider)), {201});

    adminApi.gate!.complete();
    await pending;
    await _settle();
    expect(_ids(container.read(fleetHubProvider)), {201});
    sub.close();
  });

  test('signed out: a mounted fleet screen gets an empty state', () async {
    container.read(current.notifier).state = null;
    final sub = container.listen(fleetHubProvider, (_, __) {});
    final hub = await container.read(fleetHubProvider.future);
    expect(hub.locations, isEmpty);
    expect(FleetRealtimeService.instance.wantsConnection, isFalse);
    sub.close();
  });
}
