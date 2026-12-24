import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/data/fleet_api.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/owner/owner_vehicle_screen.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/owner/vehicle_facts.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';
import 'package:sheikh_go_driver/features/maintenance/data/maintenance_api.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/maintenance_models.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_en.dart';
import 'package:sheikh_go_driver/shared/widgets/owner_ui.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

const _longPlate = 'LEA-2023-4567';
const _longName = 'Toyota Hiace Grand Cabin 2023';
const _longDriver = 'Muhammad Abdul Rehman Siddiqui';
const _longPlace =
    'Service Road East, Industrial Estate Phase Two, Test City, Punjab';

class _Fleet extends FleetApi {
  _Fleet() : super(Dio());

  VehicleDetail detail = const VehicleDetail(
    id: 1,
    name: 'Test Van',
    registrationNumber: 'TST-1',
    status: 'Active',
    make: 'Toyota',
    model: 'Hiace',
  );
  bool fail = false;
  String? street;
  final asked = <String>[];

  @override
  Future<VehicleDetail> getVehicle(int id) async {
    asked.add('vehicle $id');
    if (fail) throw DioException(requestOptions: RequestOptions());
    return detail;
  }

  @override
  Future<ReverseGeocodeInfo?> reverseGeocodeInfo(
    double latitude,
    double longitude, {
    bool forceRefresh = false,
  }) async {
    asked.add('street $latitude $longitude');
    return street == null
        ? null
        : ReverseGeocodeInfo(formattedAddress: street!);
  }
}

class _Service extends MaintenanceApi {
  _Service() : super(Dio());

  List<MaintenanceScheduleItem> rows = [];
  bool fail = false;
  int calls = 0;

  @override
  Future<List<MaintenanceScheduleItem>> listSchedules({
    String? status,
    String? search,
    int? vehicleId,
  }) async {
    calls++;
    if (fail) throw DioException(requestOptions: RequestOptions());
    return rows;
  }
}

/// A fleet the test can change, or one that is still loading.
class _Hub extends FakeFleetHub {
  _Hub(super.vehicles, {this.gate});

  final Completer<void>? gate;

  @override
  Future<FleetHubState> build() async {
    if (gate != null) await gate!.future;
    return super.build();
  }

  void show(FleetHubState next) => state = AsyncData(next);
}

MaintenanceScheduleItem _plan({DateTime? due, int vehicle = 1}) =>
    MaintenanceScheduleItem(
      id: 1,
      vehicleId: vehicle,
      serviceTypeName: 'Oil change',
      intervalType: due == null ? 'Mileage' : 'Days',
      intervalValue: 90,
      status: '',
      priority: '',
      isActive: true,
      dueDate: due,
    );

DateTime _inDays(int days) {
  final n = DateTime.now();
  return DateTime(n.year, n.month, n.day + days);
}

FleetVehicleLocation _with(
  FleetVehicleLocation v, {
  double? battery,
  String? company,
}) =>
    FleetVehicleLocation(
      vehicleId: v.vehicleId,
      vehicleName: v.vehicleName,
      registrationNumber: v.registrationNumber,
      status: v.status,
      latitude: v.latitude,
      longitude: v.longitude,
      lastUpdated: v.lastUpdated,
      speed: v.speed,
      ignition: v.ignition,
      hasGps: v.hasGps,
      driverName: v.driverName,
      driverPhone: v.driverPhone,
      address: v.address,
      batteryLevel: battery,
      companyName: company,
    );

void main() {
  final l10n = AppLocalizationsEn();
  late _Fleet api;
  late _Service service;

  setUpAll(loadAppFont);

  setUp(() {
    api = _Fleet();
    service = _Service();
    AuthHeaderCache.invalidate();
    // The map's platform view never finishes loading, so no native map call
    // follows; the widget and what it is given can still be checked.
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(
      SystemChannels.platform_views,
      (_) => Completer<Object?>().future,
    );
  });

  Future<List<String>> open(
    WidgetTester tester, {
    List<FleetVehicleLocation>? cars,
    FleetHubNotifier? hub,
    OwnerInboxState inbox = const OwnerInboxState(),
    FleetSession? session,
    PhoneCase? phone,
    Brightness brightness = Brightness.light,
  }) async {
    final opened = await pumpPhone(
      tester,
      const OwnerVehicleScreen(vehicleId: 1),
      phone: phone ?? phoneCases[3],
      brightness: brightness,
      overrides: [
        fleetSessionProvider.overrideWithValue(session ?? ownerSession()),
        fleetHubProvider.overrideWith(() => hub ?? FakeFleetHub(cars ?? [])),
        ownerInboxProvider.overrideWith(() => FakeInbox(inbox)),
        fleetApiProvider.overrideWithValue(api),
        maintenanceApiProvider.overrideWithValue(service),
      ],
    );
    await tester.pump();
    return opened;
  }

  /// Taps [text] and gives the place it opened.
  Future<String?> tap(
    WidgetTester tester,
    List<String> opened,
    String text,
  ) async {
    await tester.ensureVisible(find.text(text));
    await tester.pump();
    await tester.tap(find.text(text));
    await tester.pumpAndSettle();
    return opened.lastOrNull;
  }

  FleetVehicleLocation long({
    double speed = 62,
    bool? ignition = true,
    Duration age = const Duration(seconds: 20),
    bool tracker = true,
    bool everSeen = true,
  }) =>
      _with(
        car(
          1,
          plate: _longPlate,
          name: _longName,
          speed: speed,
          ignition: ignition,
          age: age,
          tracker: tracker,
          everSeen: everSeen,
          driver: _longDriver,
          address: _longPlace,
        ),
        battery: 87,
        company: 'Test Goods Transport Company',
      );

  group('fits', () {
    const sos = OwnerInboxState(
      cards: [
        InboxCard(
          key: 'sos:1',
          kind: InboxKind.sos,
          vehicleIds: {1},
          driverName: _longDriver,
        ),
      ],
    );

    for (final phone in phoneCases) {
      testWidgets('every state on $phone', (tester) async {
        service.rows = [_plan(due: _inDays(-12))];
        final cars = [
          long(),
          long(age: const Duration(minutes: 5)),
          long(age: const Duration(hours: 3)),
          long(everSeen: false),
          long(tracker: false),
        ];
        for (final v in cars) {
          await open(tester, cars: [v], inbox: sos, phone: phone);
          expect(find.text(_longPlate), findsOneWidget);
          await expectFits(tester, reason: '$phone ${v.status}');
          await tester.pumpWidget(const SizedBox());
        }
        await open(tester, phone: phone);
        expect(find.byType(OwnerEmpty), findsOneWidget);
        await expectFits(tester);
        await tester.pumpWidget(const SizedBox());
        await open(tester, hub: FakeFleetHub([], error: 'x'), phone: phone);
        await expectFits(tester);
      });
    }

    testWidgets('platform admin, dark', (tester) async {
      api.fail = true;
      service.fail = true;
      await open(
        tester,
        hub: FakeFleetHub([long()], error: 'x'),
        inbox: sos,
        session: ownerSession(roles: [FleetRole.superAdmin]),
        phone: phoneCases[1],
        brightness: Brightness.dark,
      );
      expect(find.text(_longPlate), findsOneWidget);
      await expectFits(tester);
    });
  });

  group('what it says', () {
    testWidgets('live: speed, street and age', (tester) async {
      await open(
        tester,
        cars: [_with(car(1, speed: 62, ignition: true), battery: 87)],
      );
      expect(find.text('TST-1'), findsOneWidget);
      expect(find.text('Test Van, Toyota Hiace'), findsOneWidget);
      expect(find.text('62\u00a0km/\u2060h'), findsOneWidget);
      expect(
        find.text('Main Road, Test City, 20\u00a0seconds ago'),
        findsOneWidget,
      );
      expect(find.text('On'), findsOneWidget);
      expect(find.text('87%'), findsOneWidget);
    });

    testWidgets('stale: no speed, engine and battery are "last known"',
        (tester) async {
      await open(
        tester,
        cars: [
          _with(
            car(
              1,
              speed: 62,
              ignition: true,
              age: const Duration(minutes: 5),
            ),
            battery: 87,
          ),
        ],
      );
      expect(find.textContaining('km/\u2060h'), findsNothing);
      expect(find.text('Moving, 5\u00a0min ago'), findsOneWidget);
      // The age is said once.
      expect(find.text('Main Road, Test City'), findsOneWidget);
      expect(find.text('On, last known'), findsOneWidget);
      expect(find.text('87%, last known'), findsOneWidget);
    });

    testWidgets('no signal: last place, still on the map', (tester) async {
      await open(
        tester,
        cars: [
          car(1, speed: 62, ignition: true, age: const Duration(hours: 3)),
        ],
      );
      expect(find.textContaining('km/\u2060h'), findsNothing);
      expect(find.text('No signal 3\u00a0hours'), findsOneWidget);
      expect(
        find.text('Last seen at Main Road, Test City'),
        findsOneWidget,
      );
      expect(find.text('On, last known'), findsOneWidget);
      expect(find.text(l10n.owTrackerBattery), findsNothing);
      expect(find.byType(GoogleMap), findsOneWidget);
    });

    testWidgets('no tracker and never seen: a panel, live is off with a reason',
        (tester) async {
      for (final (v, word, reason) in [
        (car(1, tracker: false), l10n.owNoTracker, l10n.owFollowNeedsTracker),
        (car(1, everSeen: false), l10n.owNeverSent, l10n.owFollowNeedsSignal),
      ]) {
        final opened = await open(tester, cars: [v]);
        expect(find.byType(GoogleMap), findsNothing);
        expect(find.text(word), findsNWidgets(2), reason: word);
        expect(find.text(reason), findsOneWidget);
        await tester.tap(find.text(l10n.owFollowLive));
        await tester.pump();
        expect(opened, isEmpty);
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets('engine: nothing reported, or a wire that contradicts',
        (tester) async {
      await open(tester, cars: [car(1, ignition: null)]);
      expect(find.text(l10n.owNotReported), findsOneWidget);
      await tester.pumpWidget(const SizedBox());
      await open(tester, cars: [car(1, ignition: false, speed: 50)]);
      expect(find.text(l10n.owNotReported), findsOneWidget);
      expect(find.text(l10n.owOff), findsNothing);
    });

    testWidgets('the street is looked up once when the server sent none',
        (tester) async {
      api.street = 'Canal Road, Test City';
      final hub = _Hub([car(1, address: null)]);
      await open(tester, hub: hub);
      expect(find.textContaining('Canal Road, Test City'), findsOneWidget);
      hub.show(
        FleetHubState(
          locations: [car(1, address: null).copyWith(latitude: 31.5101)],
        ),
      );
      await tester.pump();
      expect(
        api.asked.where((a) => a.startsWith('street')),
        ['street 31.51 74.31'],
      );
    });

    testWidgets('bare coordinates are never shown as a place', (tester) async {
      await open(tester, cars: [car(1, address: '31.5100, 74.3100')]);
      expect(find.textContaining('31.5'), findsNothing);
      expect(find.text('20\u00a0seconds ago'), findsOneWidget);
    });

    testWidgets('open SOS on top, opens its alerts', (tester) async {
      final opened = await open(
        tester,
        cars: [car(1, alarm: 'sos')],
        inbox: const OwnerInboxState(
          cards: [
            InboxCard(
              key: 'sos:1',
              kind: InboxKind.sos,
              vehicleIds: {1},
              driverName: 'Test Driver',
            ),
            InboxCard(key: 'sos:2', kind: InboxKind.sos, vehicleIds: {2}),
          ],
        ),
      );
      final notice = find.widgetWithText(
        OwnerNotice,
        l10n.owPressedSos('Test Driver'),
      );
      expect(notice, findsOneWidget);
      expect(find.text('1 to do'), findsOneWidget);
      await tester.tap(
        find.descendant(of: notice, matching: find.text(l10n.owOpen)),
      );
      await tester.pumpAndSettle();
      expect(opened, ['/alerts?vehicleId=1']);
    });
  });

  group('next service', () {
    Future<void> expectService(WidgetTester tester, String value) async {
      await open(tester, cars: [car(1)]);
      final row = find.widgetWithText(OwnerRow, l10n.owNextService);
      expect(
        find.descendant(of: row, matching: find.text(value)),
        findsOneWidget,
      );
    }

    testWidgets('earliest date of this vehicle', (tester) async {
      service.rows = [
        _plan(due: _inDays(40)),
        _plan(due: _inDays(12)),
        _plan(due: _inDays(2), vehicle: 9),
      ];
      await expectService(tester, 'In 12\u00a0days');
    });

    testWidgets('late', (tester) async {
      service.rows = [_plan(due: _inDays(-12))];
      await expectService(tester, '12\u00a0days late');
    });

    testWidgets('nothing planned', (tester) async {
      await expectService(tester, l10n.owNotSet);
    });

    testWidgets('planned by kilometres: no made-up date, not "Not set"',
        (tester) async {
      service.rows = [_plan()];
      await expectService(tester, l10n.owOpen);
    });

    testWidgets('failed: says so, and tries again', (tester) async {
      service.fail = true;
      await expectService(tester, l10n.owCouldNotLoad);
      service
        ..fail = false
        ..rows = [_plan(due: _inDays(3))];
      await tester.ensureVisible(find.text(l10n.owTryAgain));
      await tester.tap(find.text(l10n.owTryAgain));
      await tester.pump();
      await tester.pump();
      expect(find.text('In 3\u00a0days'), findsOneWidget);
      expect(find.text(l10n.owCouldNotLoad), findsNothing);
    });

    test('a passed date from the last service record is not "late"', () {
      expect(nextServiceDate(recorded: _inDays(-30)), isNull);
      expect(nextServiceDate(recorded: _inDays(5)), _inDays(5));
      expect(
        nextServiceDate(planned: [null, _inDays(-3)], recorded: _inDays(5)),
        _inDays(-3),
      );
    });
  });

  group('alerts row', () {
    Future<void> expectAlerts(
      WidgetTester tester,
      OwnerInboxState inbox,
      String value,
    ) async {
      await open(tester, cars: [car(1)], inbox: inbox);
      final row = find.widgetWithText(OwnerRow, l10n.alerts);
      expect(
        find.descendant(of: row, matching: find.text(value)),
        findsOneWidget,
      );
      await tester.pumpWidget(const SizedBox());
    }

    testWidgets('counts this vehicle only, and never hides a failed check',
        (tester) async {
      await expectAlerts(tester, const OwnerInboxState(), l10n.owNothingToDo);
      await expectAlerts(
        tester,
        const OwnerInboxState(
          cards: [
            InboxCard(key: 'a', kind: InboxKind.tooFast, vehicleIds: {1}),
            InboxCard(key: 'b', kind: InboxKind.noSignal, vehicleIds: {1, 2}),
            InboxCard(key: 'c', kind: InboxKind.tooFast, vehicleIds: {2}),
          ],
        ),
        '2 to do',
      );
      await expectAlerts(
        tester,
        const OwnerInboxState(failed: {InboxSource.alerts}),
        l10n.owCouldNotLoad,
      );
    });
  });

  group('loading and errors', () {
    testWidgets('grey cards first, then the vehicle', (tester) async {
      final gate = Completer<void>();
      await open(tester, hub: _Hub([car(1)], gate: gate));
      expect(find.byType(OwnerSkeleton), findsOneWidget);
      expect(find.text(l10n.owVehicleGone), findsNothing);
      gate.complete();
      await tester.pump();
      await tester.pump();
      expect(find.text('TST-1'), findsOneWidget);
    });

    testWidgets('not in the list: says so and goes to the list',
        (tester) async {
      final opened = await open(tester, cars: [car(2)]);
      expect(find.text(l10n.owVehicleGone), findsOneWidget);
      expect(api.asked, isEmpty);
      await tester.tap(find.text(l10n.owSeeList));
      await tester.pumpAndSettle();
      expect(opened, ['/fleet']);
    });

    testWidgets('fleet did not load: not "gone", can try again',
        (tester) async {
      final hub = FakeFleetHub([], error: 'x');
      await open(tester, hub: hub);
      expect(find.text(l10n.owVehicleGone), findsNothing);
      expect(find.text(l10n.owCouldNotLoad), findsOneWidget);
      await tester.tap(find.text(l10n.owTryAgain));
      expect(hub.refreshes, 1);
    });

    testWidgets('a failed refresh keeps the vehicle and says so',
        (tester) async {
      api.fail = true;
      await open(tester, cars: [car(1)]);
      expect(find.text('TST-1'), findsOneWidget);
      expect(find.text(l10n.owCouldNotLoad), findsOneWidget);
      expect(find.text(l10n.owTryAgain), findsOneWidget);
    });

    testWidgets('after a company switch the old vehicle is gone',
        (tester) async {
      final hub = _Hub([car(1)]);
      await open(tester, hub: hub);
      hub.show(const FleetHubState(isRefreshing: true));
      await tester.pump();
      expect(find.text('TST-1'), findsNothing);
      expect(find.byType(OwnerSkeleton), findsOneWidget);
      hub.show(FleetHubState(locations: [car(2)]));
      await tester.pump();
      expect(find.text(l10n.owVehicleGone), findsOneWidget);
    });
  });

  group('driver', () {
    testWidgets('call only with a phone', (tester) async {
      await open(tester, cars: [car(1)]);
      expect(find.text('Test Driver'), findsOneWidget);
      expect(find.text(l10n.owCall), findsOneWidget);
      await tester.pumpWidget(const SizedBox());
      await open(tester, cars: [car(1, phone: '')]);
      expect(find.text('Test Driver'), findsOneWidget);
      expect(find.text(l10n.owCall), findsNothing);
      await tester.pumpWidget(const SizedBox());
      await open(tester, cars: [car(1, driver: null, phone: null)]);
      expect(find.text(l10n.owNoDriver), findsOneWidget);
      expect(find.text(l10n.owCall), findsNothing);
    });

    testWidgets('the number of the driver before is never used',
        (tester) async {
      VehicleDetail recorded(String driver) => VehicleDetail(
            id: 1,
            name: 'Test Van',
            registrationNumber: 'TST-1',
            status: 'Active',
            driverName: driver,
            driverPhone: '03110000000',
          );
      api.detail = recorded('Old Driver');
      await open(tester, cars: [car(1, phone: null)]);
      expect(find.text(l10n.owCall), findsNothing);
      await tester.pumpWidget(const SizedBox());
      api.detail = recorded('Test Driver');
      await open(tester, cars: [car(1, phone: null)]);
      expect(find.text(l10n.owCall), findsOneWidget);
    });
  });

  group('buttons', () {
    testWidgets('open the right pages', (tester) async {
      for (final (text, to) in [
        (l10n.owFollowLive, '/fleet/vehicles/1/live'),
        (l10n.owPastTrips, '/fleet/vehicles/1/history'),
        (l10n.owNextService, '/fleet/maintenance'),
        (l10n.owPapers, '/documents'),
        (l10n.alerts, '/alerts?vehicleId=1'),
        (l10n.owMoreDetails, '/fleet/vehicles/1/details'),
      ]) {
        final opened = await open(tester, cars: [car(1)]);
        expect(await tap(tester, opened, text), to);
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets('map: a still picture; a tap opens the big map',
        (tester) async {
      final opened = await open(tester, cars: [car(1)]);
      await tester.runAsync(
        () => Future<void>.delayed(const Duration(milliseconds: 200)),
      );
      await tester.pump();
      final map = tester.widget<GoogleMap>(find.byType(GoogleMap));
      expect(map.liteModeEnabled, isTrue);
      expect(map.scrollGesturesEnabled, isFalse);
      expect(map.markers.single.position, const LatLng(31.51, 74.31));
      final before = tester.getTopLeft(find.byType(GoogleMap)).dy;
      await tester.drag(
        find.byType(OwnerVehicleScreen),
        const Offset(0, -80),
      );
      await tester.pump();
      expect(tester.getTopLeft(find.byType(GoogleMap)).dy, lessThan(before));
      await tester.drag(find.byType(OwnerVehicleScreen), const Offset(0, 200));
      await tester.pumpAndSettle();
      await tester.tapAt(tester.getCenter(find.byType(GoogleMap)));
      await tester.pumpAndSettle();
      expect(opened, ['/fleet/map?vehicleId=1']);
    });

    testWidgets('back goes to the list when there is nothing behind',
        (tester) async {
      final opened = await open(tester, cars: [car(1)]);
      await tester.tap(find.byTooltip(l10n.owBack));
      await tester.pumpAndSettle();
      expect(opened, ['/fleet']);
    });
  });

  group('permissions', () {
    FleetSession without(String permission) => ownerSession(
          permissions: [
            for (final p in ownerPermissions)
              if (p != permission) p,
          ],
        );

    testWidgets('no GPS.View: no live, trips, map, alerts or street call',
        (tester) async {
      final opened = await open(
        tester,
        cars: [car(1, address: null)],
        session: without(FleetPermissions.gpsView),
      );
      for (final t in [l10n.owFollowLive, l10n.owPastTrips, l10n.alerts]) {
        expect(find.text(t), findsNothing, reason: t);
      }
      await tester.tapAt(tester.getCenter(find.byType(GoogleMap)));
      await tester.pumpAndSettle();
      expect(opened, isEmpty);
      expect(api.asked, ['vehicle 1']);
    });

    testWidgets('no Vehicle.View: no record call, papers or details',
        (tester) async {
      await open(
        tester,
        cars: [car(1)],
        session: without(FleetPermissions.vehicleView),
      );
      expect(api.asked, isEmpty);
      expect(find.text(l10n.owPapers), findsNothing);
      expect(find.text(l10n.owMoreDetails), findsNothing);
      expect(find.text(l10n.owFollowLive), findsOneWidget);
    });

    testWidgets('no Maintenance.View: no call; a recorded date has no tap',
        (tester) async {
      final session = without(FleetPermissions.maintenanceView);
      await open(tester, cars: [car(1)], session: session);
      expect(service.calls, 0);
      expect(find.text(l10n.owNextService), findsNothing);
      await tester.pumpWidget(const SizedBox());
      api.detail = VehicleDetail(
        id: 1,
        name: 'Test Van',
        registrationNumber: 'TST-1',
        status: 'Active',
        nextServiceDue: _inDays(9),
      );
      await open(tester, cars: [car(1)], session: session);
      expect(find.text('In 9\u00a0days'), findsOneWidget);
      expect(
        tester
            .widget<OwnerRow>(
              find.widgetWithText(OwnerRow, l10n.owNextService),
            )
            .onTap,
        isNull,
      );
    });

    testWidgets('lock is for the super admin only', (tester) async {
      await open(tester, cars: [car(1)]);
      expect(find.text(l10n.owLockStopEngine), findsNothing);
      await tester.pumpWidget(const SizedBox());
      await open(
        tester,
        cars: [car(1)],
        session: ownerSession(roles: [FleetRole.superAdmin]),
      );
      expect(find.text(l10n.owLockStopEngine), findsOneWidget);
    });

    testWidgets('all companies: only what the live row knows', (tester) async {
      await open(
        tester,
        cars: [car(1)],
        session: ownerSession(roles: [FleetRole.superAdmin]),
      );
      final box = ProviderScope.containerOf(
        tester.element(find.byType(OwnerVehicleScreen)),
      );
      expect(box.read(platformCompanyFilterProvider), isNull);
      expect(api.asked, isEmpty);
      expect(service.calls, 0);
      for (final t in [
        l10n.owNextService,
        l10n.owPapers,
        l10n.alerts,
        l10n.owMoreDetails,
        l10n.owPastTrips,
      ]) {
        expect(find.text(t), findsNothing, reason: t);
      }
      expect(find.text(l10n.owChooseCompany), findsOneWidget);
      expect(find.text(l10n.owFollowLive), findsOneWidget);

      await tester.runAsync(
        () => box.read(platformCompanyFilterProvider.notifier).select(7),
      );
      await tester.pump();
      await tester.pump();
      expect(api.asked, ['vehicle 1']);
      expect(find.text(l10n.owChooseCompany), findsNothing);
      expect(find.text(l10n.owPastTrips), findsOneWidget);
    });
  });
}
