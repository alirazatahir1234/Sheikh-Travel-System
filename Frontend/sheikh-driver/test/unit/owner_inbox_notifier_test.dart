import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';
import 'package:sheikh_go_driver/core/offline/connectivity_provider.dart';
import 'package:sheikh_go_driver/core/providers/app_lifecycle_provider.dart';
import 'package:sheikh_go_driver/features/alerts/data/gps_alerts_api.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/compliance/data/compliance_api.dart';
import 'package:sheikh_go_driver/features/compliance/domain/compliance_models.dart';
import 'package:sheikh_go_driver/features/fleet/data/admin_cross_tenant_api.dart';
import 'package:sheikh_go_driver/features/fleet/data/fleet_api.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';
import 'package:sheikh_go_driver/features/guardian_ai/data/theft_alerts_api.dart';
import 'package:sheikh_go_driver/features/maintenance/data/maintenance_api.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/maintenance_models.dart';
import 'package:sheikh_go_driver/features/sos_dispatch/data/sos_dispatch_api.dart';
import 'package:sheikh_go_driver/features/sos_dispatch/domain/sos_event.dart';
import 'package:sheikh_go_driver/features/sos_dispatch/presentation/sos_dispatch_screen.dart';

import '../helpers/owner_fakes.dart';

class _Sos extends SosDispatchApi {
  _Sos() : super(Dio());
  List<SosEvent> rows = [];
  bool fail = false;
  Completer<void>? gate;
  int calls = 0;
  final resolved = <int>[];

  @override
  Future<List<SosEvent>> events({required bool open}) async {
    calls++;
    final answer = rows;
    if (gate != null) await gate!.future;
    if (fail) throw DioException(requestOptions: RequestOptions());
    return answer.where((e) => e.isOpen == open).toList();
  }

  @override
  Future<void> resolve(int id) async => resolved.add(id);
}

class _Theft extends TheftAlertsApi {
  _Theft() : super(Dio());
  int calls = 0;
  int? status;
  final companies = <int?>[];

  @override
  Future<List<TheftAlert>> active({int? company}) async {
    calls++;
    companies.add(company);
    if (status != null) {
      final o = RequestOptions(path: '/guardian-ai/alerts');
      throw DioException(
        requestOptions: o,
        type: DioExceptionType.badResponse,
        response: Response<dynamic>(requestOptions: o, statusCode: status),
      );
    }
    return const [];
  }
}

class _Service extends MaintenanceApi {
  _Service() : super(Dio());
  bool fail = false;
  Completer<void>? gate;
  int calls = 0;

  @override
  Future<MaintenanceDashboard> getDashboard() async {
    calls++;
    if (gate != null) await gate!.future;
    if (fail) throw DioException(requestOptions: RequestOptions());
    return const MaintenanceDashboard(kpis: MaintenanceKpis.empty);
  }
}

class _Papers extends ComplianceApi {
  _Papers() : super(Dio());
  @override
  Future<List<ComplianceDocument>> list() async => const [];
}

class _Fleet extends FleetApi {
  _Fleet() : super(Dio());
  bool fail = false;
  List<FleetVehicleLocation> rows = [car(1), car(2)];

  @override
  Future<GpsFleetStatusKpis> getFleetStatusLocal() async =>
      GpsFleetStatusKpis.empty;
  @override
  Future<FleetOpsDashboard> getOpsDashboard() async => FleetOpsDashboard.empty;
  @override
  Future<List<FleetVehicleLocation>> getLiveFleet() async =>
      fail ? throw DioException(requestOptions: RequestOptions()) : rows;
  @override
  Future<List<VehicleListItem>> getAllVehicles({int pageSize = 200}) async =>
      throw DioException(requestOptions: RequestOptions());
}

class _Admin extends AdminCrossTenantApi {
  _Admin() : super(Dio());
  bool fail = false;
  Completer<void>? gate;

  /// Vehicles on the server; null gives one per company.
  int? total;

  @override
  Future<List<FleetVehicleLocation>> getVehicles({
    int? companyId,
    int page = 1,
    int pageSize = 200,
  }) async {
    if (gate != null) await gate!.future;
    if (fail) throw DioException(requestOptions: RequestOptions());
    if (total == null) return [car(companyId ?? 99)];
    final from = (page - 1) * pageSize;
    return [
      for (var i = from; i < from + pageSize && i < total!; i++) car(i + 1),
    ];
  }
}

final _online = StateProvider<bool>((ref) => true);

void _phone(AppLifecycleState state) =>
    TestWidgetsFlutterBinding.ensureInitialized()
        .handleAppLifecycleStateChanged(state);

Future<void> _settle() async {
  for (var i = 0; i < 30; i++) {
    await Future<void>.delayed(Duration.zero);
  }
}

void main() {
  late FakeAlertsApi alerts;
  late _Sos sos;
  late _Theft theft;
  late _Service service;
  late _Fleet fleet;
  late _Admin admin;
  late ProviderContainer box;

  Future<ProviderContainer> start(FleetSession session) async {
    box = ProviderContainer(
      overrides: [
        fleetSessionProvider.overrideWithValue(session),
        gpsAlertsApiProvider.overrideWithValue(alerts),
        sosDispatchApiProvider.overrideWithValue(sos),
        theftAlertsApiProvider.overrideWithValue(theft),
        maintenanceApiProvider.overrideWithValue(service),
        complianceApiProvider.overrideWithValue(_Papers()),
        fleetApiProvider.overrideWithValue(fleet),
        adminCrossTenantApiProvider.overrideWithValue(admin),
        isOnlineProvider.overrideWith((ref) => ref.watch(_online)),
      ],
    );
    addTearDown(box.dispose);
    box.listen(ownerInboxProvider, (_, __) {});
    await _settle();
    return box;
  }

  OwnerInboxState state() => box.read(ownerInboxProvider);
  OwnerInboxNotifier actions() => box.read(ownerInboxProvider.notifier);

  setUp(() async {
    FlutterSecureStorage.setMockInitialValues({});
    AuthHeaderCache.invalidate();
    await Hive.box<dynamic>('prefs').clear();
    alerts = FakeAlertsApi();
    sos = _Sos();
    theft = _Theft();
    service = _Service();
    fleet = _Fleet();
    admin = _Admin();
  });

  tearDown(() {
    _phone(AppLifecycleState.inactive);
    _phone(AppLifecycleState.resumed);
  });

  test('all checked and nothing waiting: all is well', () async {
    await start(ownerSession());
    expect(state().loading, isFalse);
    expect(state().allWell, isTrue);
  });

  test('who may not see alerts is never told that all is well', () async {
    await start(
      ownerSession(
        permissions: [
          for (final p in ownerPermissions)
            if (p != FleetPermissions.gpsAlertView) p,
        ],
      ),
    );
    expect(state().loading, isFalse);
    expect(state().cards, isEmpty);
    expect(state().allWell, isFalse);
  });

  test('a part that fails is named and never reads as all is well', () async {
    service.fail = true;
    await start(ownerSession());
    expect(state().cards, isEmpty);
    expect(state().allWell, isFalse);
    expect(state().failed, {InboxSource.service});
  });

  test('a lost connection keeps the last known cards', () async {
    alerts.rows = [alertRow(1, 'power_cut', severity: 'critical')];
    await start(ownerSession());
    expect(state().count, 1);
    alerts.fail = true;
    sos.fail = true;
    await actions().refresh();
    expect(state().count, 1);
    expect(state().failed, {InboxSource.sos, InboxSource.alerts});
  });

  test('checks everything as soon as the internet is back', () async {
    alerts.fail = service.fail = true;
    await start(ownerSession());
    expect(state().failed, isNotEmpty);
    box.read(_online.notifier).state = false;
    await _settle();
    alerts.fail = service.fail = false;
    alerts.rows = [alertRow(1, 'harsh_braking')];
    box.read(_online.notifier).state = true;
    await _settle();
    expect(state().failed, isEmpty);
    expect(state().count, 1);
  });

  test('a company without Guardian AI is not a failed check', () async {
    theft.status = 403;
    await start(ownerSession());
    expect(state().allWell, isTrue);
  });

  test('nothing is asked for without the permission', () async {
    await start(ownerSession(permissions: const [FleetPermissions.gpsView]));
    expect(alerts.calls, 0);
    expect(sos.calls, 0);
    expect(theft.calls, 0);
    expect(service.calls, 0);
  });

  test('other roles never load it', () async {
    await start(ownerSession(roles: const [FleetRole.fleetManager]));
    expect(alerts.calls, 0);
    expect(state().allWell, isFalse, skip: 'not shown to them');
  });

  test('more than five full pages gets a plus', () async {
    alerts.rows = [
      for (var i = 0; i < 1100; i++) alertRow(i, 'harsh_braking', vehicle: i),
    ];
    await start(ownerSession());
    expect(state().more, isTrue);
    expect(state().countLabel, '1000+');
  });

  test('Done on an SOS resolves every open call of that vehicle', () async {
    sos.rows = [sosCall(7)];
    alerts.rows = [
      alertRow(1, 'sos', severity: 'critical'),
      alertRow(2, 'sos', severity: 'critical'),
    ];
    await start(ownerSession());
    expect(await actions().resolve(state().cards.single), isTrue);
    expect(sos.resolved, [7]);
    expect(alerts.resolved.toSet(), {1, 2});
    // The server still answers with the old rows: they stay hidden.
    await actions().refresh();
    expect(state().cards, isEmpty);
  });

  test('Done that fails puts the card back', () async {
    alerts.rows = [alertRow(1, 'power_cut', severity: 'critical')];
    await start(ownerSession());
    final card = state().cards.single;
    alerts.fail = true;
    expect(await actions().resolve(card), isFalse);
    expect(state().count, 1);
  });

  test('Undo saves nothing', () async {
    alerts.rows = [alertRow(1, 'harsh_braking')];
    await start(ownerSession());
    final card = state().cards.single;
    final result = actions().acknowledge(card);
    expect(state().cards, isEmpty);
    actions().undo(card);
    expect(await result, DoneResult.undone);
    expect(state().count, 1);
    expect(alerts.acknowledged, isEmpty);
  });

  test('leaving the app saves at once', () async {
    alerts.rows = [alertRow(1, 'harsh_braking'), alertRow(2, 'harsh_braking')];
    await start(ownerSession());
    final result = actions().acknowledge(state().cards.single);
    _phone(AppLifecycleState.inactive);
    _phone(AppLifecycleState.hidden);
    expect(await result, DoneResult.saved);
    expect(alerts.acknowledged.single.toSet(), {1, 2});
  });

  test('a look at the phone notifications does not end the Undo time',
      () async {
    alerts.rows = [alertRow(1, 'harsh_braking')];
    await start(ownerSession());
    final card = state().cards.single;
    final result = actions().acknowledge(card);
    box.read(appForegroundProvider.notifier).state = false;
    _phone(AppLifecycleState.inactive);
    _phone(AppLifecycleState.resumed);
    actions().undo(card);
    expect(await result, DoneResult.undone);
    expect(alerts.acknowledged, isEmpty);
  });

  test('what somebody else has closed meanwhile is done, not failed', () async {
    alerts.rows = [alertRow(1, 'power_cut', severity: 'critical')];
    await start(ownerSession());
    final card = state().cards.single;
    alerts
      ..refuse = true
      ..rows = [
        alertRow(1, 'power_cut', severity: 'critical', status: 'resolved'),
      ];
    expect(await actions().resolve(card), isTrue);
    expect(state().cards, isEmpty);
  });

  test('more than 200 alerts in a card are saved in groups', () async {
    alerts.rows = [for (var i = 1; i <= 450; i++) alertRow(i, 'harsh_braking')];
    await start(ownerSession());
    final result = actions().acknowledge(state().cards.single);
    _phone(AppLifecycleState.inactive);
    _phone(AppLifecycleState.hidden);
    expect(await result, DoneResult.saved);
    expect(alerts.acknowledged.map((ids) => ids.length), [200, 200, 50]);
  });

  test('a slow answer elsewhere never holds back an SOS', () async {
    service.gate = Completer<void>();
    sos.rows = [sosCall(7)];
    alerts.rows = [alertRow(1, 'harsh_braking', vehicle: 2)];
    await start(ownerSession());
    // First check: only the SOS, and nobody is told that this is all.
    expect(state().loading, isTrue);
    expect(state().cards.single.kind, InboxKind.sos);
    service.gate!.complete();
    await _settle();
    expect(state().loading, isFalse);
    expect(state().count, 2);

    // Later: a new one shows while the service answer still hangs.
    service.gate = Completer<void>();
    sos.rows = [sosCall(7), sosCall(8, vehicle: 2)];
    final done = actions().refresh();
    await _settle();
    expect(
      state().cards.where((c) => c.kind == InboxKind.sos),
      hasLength(2),
    );
    service.gate!.complete();
    await done;
  });

  test('a refresh during a running check asks for service again', () async {
    await start(ownerSession());
    expect(service.calls, 1);
    service.gate = Completer<void>();
    final first = actions().refresh();
    await _settle();
    final second = actions().refresh();
    service.gate!.complete();
    service.gate = null;
    await (first, second).wait;
    expect(service.calls, 3);
  });

  group('platform admin', () {
    final adminSession = ownerSession(roles: const [FleetRole.superAdmin]);

    test('all companies: asks to choose one, loads nothing', () async {
      await start(adminSession);
      expect(state().needsCompany, isTrue);
      expect(state().allWell, isFalse);
      expect(alerts.calls, 0);
    });

    test('a company with more than 200 vehicles is loaded whole', () async {
      admin.total = 430;
      await start(adminSession);
      final hub = await box.read(fleetHubProvider.future);
      expect(hub.locations, hasLength(430));
    });

    test('Guardian AI is asked for the chosen company only', () async {
      await start(adminSession);
      await box.read(platformCompanyFilterProvider.notifier).select(7);
      await _settle();
      expect(theft.companies, [7]);
    });

    test('a new company is not "well" before its vehicles are here', () async {
      await start(adminSession);
      final filter = box.read(platformCompanyFilterProvider.notifier);
      await filter.select(1);
      await _settle();
      expect(state().allWell, isTrue);
      admin.gate = Completer<void>();
      await filter.select(2);
      await _settle();
      expect(state().loading, isTrue);
      expect(state().allWell, isFalse);
      admin.gate!.complete();
      await _settle();
      expect(state().allWell, isTrue);
    });

    test('a new company does not wait for the old one', () async {
      await start(adminSession);
      final filter = box.read(platformCompanyFilterProvider.notifier);
      service.gate = Completer<void>();
      await filter.select(1);
      await _settle();
      service.gate = null;
      await filter.select(2);
      await _settle();
      expect(state().loading, isFalse);
    });

    test('a late answer of the old company is thrown away', () async {
      await start(adminSession);
      final filter = box.read(platformCompanyFilterProvider.notifier);
      sos
        ..rows = [sosCall(7)]
        ..gate = Completer<void>();
      await filter.select(1);
      await _settle();
      final old = sos.gate!;
      sos
        ..rows = []
        ..gate = null;
      await filter.select(2);
      old.complete();
      await _settle();
      expect(state().cards, isEmpty);
    });

    test('vehicles of the old company never stay on a failed load', () async {
      await start(adminSession);
      final filter = box.read(platformCompanyFilterProvider.notifier);
      await filter.select(1);
      await _settle();
      expect(
        box.read(fleetHubProvider).value!.locations.map((v) => v.vehicleId),
        [1],
      );
      admin.fail = true;
      fleet.fail = true;
      await filter.select(2);
      await _settle();
      final hub = box.read(fleetHubProvider).value!;
      expect(hub.locations, isEmpty);
      expect(hub.loadError, isNotNull);
    });
  });

  test('a failed fleet refresh keeps the vehicles', () async {
    await start(ownerSession());
    fleet.fail = true;
    await box.read(fleetHubProvider.notifier).refresh();
    final hub = box.read(fleetHubProvider).value!;
    expect(hub.locations, hasLength(2));
    expect(hub.kpis.totalVehicles, 2);
    expect(hub.loadError, isNotNull);
    fleet.fail = false;
    await box.read(fleetHubProvider.notifier).refresh();
    expect(box.read(fleetHubProvider).value!.loadError, isNull);
  });

  test('SOS screen: open tracker SOS also from servers without that filter',
      () async {
    alerts.rows = [
      alertRow(1, 'sos', status: 'active'),
      alertRow(2, 'sos', status: 'acknowledged', acknowledged: true),
      alertRow(3, 'sos', status: 'resolved'),
    ];
    await start(ownerSession());
    final sub = box.listen(trackerSosProvider(true), (_, __) {});
    final rows = await box.read(trackerSosProvider(true).future);
    expect(rows.map((e) => e.id), [1, 2]);
    sub.close();
  });
}
