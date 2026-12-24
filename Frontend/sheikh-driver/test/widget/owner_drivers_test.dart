import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';
import 'package:sheikh_go_driver/core/errors/app_exception.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/attendance/data/attendance_api.dart';
import 'package:sheikh_go_driver/features/attendance/domain/attendance_model.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/drivers/data/drivers_api.dart';
import 'package:sheikh_go_driver/features/drivers/domain/driver_models.dart';
import 'package:sheikh_go_driver/features/drivers/presentation/owner_drivers_screen.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';
import 'package:sheikh_go_driver/shared/widgets/owner_ui.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

DriverListItem _driver(
  int id, {
  String? name,
  String phone = '03000000000',
  String status = 'Available',
  bool active = true,
  int? vehicleId,
  String? plate,
  DateTime? licence,
  String verification = 'Verified',
}) =>
    DriverListItem(
      id: id,
      fullName: name ?? 'Driver $id',
      phone: phone,
      licenseNumber: 'L-$id',
      status: status,
      isActive: active,
      assignedVehicleId: vehicleId,
      assignedVehicleRegistration: plate,
      licenseExpiryDate: licence,
      verificationStatus: verification,
    );

/// Pages like the server, with a cap on the page size.
class _Drivers extends DriversApi {
  _Drivers(this.rows) : super(Dio());

  List<DriverListItem> rows;
  int cap = 100;
  int? failFromPage;
  Completer<void>? gate;
  final pages = <int>[];

  @override
  Future<List<DriverListItem>> list({
    String? q,
    String? status,
    String? licenseExpiry,
    int page = 1,
    int pageSize = 100,
  }) async {
    pages.add(page);
    final all = rows;
    final wait = gate;
    if (wait != null) await wait.future;
    if (failFromPage != null && page >= failFromPage!) {
      throw DioException(requestOptions: RequestOptions());
    }
    final size = pageSize < cap ? pageSize : cap;
    return all.skip((page - 1) * size).take(size).toList();
  }
}

class _Attendance extends AttendanceApi {
  _Attendance(Ref ref, this.onDuty, {this.forbidden = false})
      : super(Dio(), ref);

  /// Driver id: true while clocked in, false after clocking out.
  final Map<int, bool> onDuty;
  final bool forbidden;

  @override
  Future<List<TeamAttendanceRow>> getTeamAttendance({
    DateTime? date,
    String? q,
    int? branchId,
  }) async {
    if (forbidden) throw ForbiddenException.attendance;
    final now = DateTime.now();
    return [
      for (final e in onDuty.entries)
        TeamAttendanceRow(
          driverId: e.key,
          fullName: '',
          attendanceStatus: 'Present',
          attendanceDate: now,
          checkInAt: now,
          checkOutAt: e.value ? null : now,
        ),
    ];
  }
}

class _Company extends PlatformCompanyFilterNotifier {
  _Company(Ref ref) : super(ref, null);

  void pick(int? id) => state = id;
}

const _sosCard = InboxCard(
  key: 'sos:v9',
  kind: InboxKind.sos,
  driverId: 3,
  vehicleIds: {9},
);

void main() {
  late _Drivers api;
  late FakeInbox inbox;

  setUpAll(loadAppFont);

  setUp(() async {
    FlutterSecureStorage.setMockInitialValues({});
    AuthHeaderCache.invalidate();
    await Hive.box<dynamic>('prefs').clear();
    api = _Drivers([_driver(1, name: 'Bilal Test')]);
    inbox = FakeInbox(const OwnerInboxState());
  });

  List<Override> fakes({
    FleetSession? session,
    Map<int, bool> onDuty = const {},
    bool noAttendance = false,
    List<FleetVehicleLocation> cars = const [],
  }) =>
      [
        fleetSessionProvider.overrideWithValue(session ?? ownerSession()),
        driversApiProvider.overrideWithValue(api),
        attendanceApiProvider.overrideWith(
          (ref) => _Attendance(ref, onDuty, forbidden: noAttendance),
        ),
        ownerInboxProvider.overrideWith(() => inbox),
        fleetHubProvider.overrideWith(() => FakeFleetHub(cars)),
      ];

  Future<List<String>> open(
    WidgetTester tester, {
    List<Override>? overrides,
    PhoneCase phone = const PhoneCase('wide', Size(400, 1600), 1, Locale('en')),
    Brightness brightness = Brightness.light,
  }) =>
      pumpPhone(
        tester,
        const OwnerDriversScreen(),
        phone: phone,
        brightness: brightness,
        overrides: overrides ?? fakes(),
      );

  Finder card(String name) => find.ancestor(
        of: find.text(name),
        matching: find.byType(OwnerCard),
      );
  Finder inCard(String name, String text) =>
      find.descendant(of: card(name), matching: find.text(text));
  double top(WidgetTester tester, String text) =>
      tester.getTopLeft(find.text(text)).dy;

  group('fits', () {
    final now = DateTime.now();
    void fill() {
      api.rows = [
        _driver(
          3,
          name: 'Muhammad Abdurrahman Siddiqui Test',
          vehicleId: 9,
          plate: 'LEA-2023-4567',
          licence: now.subtract(const Duration(days: 40)),
          verification: 'Pending',
        ),
        _driver(
          4,
          name: 'Ghulam-Mustafa Khuzaimah Test',
          status: 'Suspended',
          vehicleId: 8,
          plate: 'LEA-2021-9876',
          licence: now.add(const Duration(days: 9)),
        ),
        _driver(5, name: 'Abdulrahmanuddinshah Test', status: 'OnTrip'),
        _driver(6, name: 'Kamran Test', phone: ''),
        _driver(7, name: 'Adnan Test', active: false),
      ];
      inbox = FakeInbox(
        const OwnerInboxState(
          cards: [_sosCard],
          failed: {InboxSource.sos},
        ),
      );
    }

    final cars = [
      car(9, plate: 'LEA-2023-4567', age: const Duration(hours: 3)),
      car(8, plate: 'LEA-2021-9876', everSeen: false),
    ];
    final session = ownerSession(
      permissions: [...ownerPermissions, FleetPermissions.driverCreate],
    );

    for (final phone in phoneCases) {
      testWidgets('$phone', (tester) async {
        fill();
        await open(
          tester,
          phone: phone,
          overrides: fakes(session: session, cars: cars, onDuty: {6: true}),
        );
        expect(find.byType(OwnerCard), findsWidgets);
        await expectFits(tester);
      });
    }

    testWidgets('filter sheet and a filtered list on the smallest phone',
        (tester) async {
      fill();
      final phone = phoneCases[1];
      await open(
        tester,
        phone: phone,
        overrides: fakes(session: session, cars: cars),
      );
      await tester.tap(find.byIcon(Icons.filter_list_rounded));
      await tester.pumpAndSettle();
      final last = find.text('Licence ended or ends soon');
      expect(layoutProblems(tester), isEmpty);
      await tester.scrollUntilVisible(
        last,
        120,
        scrollable: find.byType(Scrollable).last,
      );
      expect(layoutProblems(tester), isEmpty);
      await tester.tap(last);
      await tester.pumpAndSettle();
      expect(find.text('Showing only Licence ended or ends soon'), findsOne);
      await expectFits(tester);
    });

    testWidgets('dark', (tester) async {
      fill();
      await open(
        tester,
        phone: phoneCases[1],
        brightness: Brightness.dark,
        overrides: fakes(session: session, cars: cars),
      );
      await expectFits(tester);
    });
  });

  group('states', () {
    testWidgets('each driver says one thing; "Available" is never shown',
        (tester) async {
      api.rows = [
        _driver(1, name: 'Free'),
        _driver(2, name: 'Clocked in'),
        _driver(4, name: 'Clocked out'),
        _driver(5, name: 'Driving', status: 'OnTrip'),
        _driver(6, name: 'Away', status: 'OnLeave'),
        _driver(7, name: 'Gone', active: false),
      ];
      await open(tester, overrides: fakes(onDuty: {2: true, 4: false}));
      expect(inCard('Clocked in', 'On duty'), findsOne);
      expect(inCard('Clocked out', 'Off duty'), findsOne);
      expect(inCard('Driving', 'On a trip'), findsOne);
      expect(inCard('Away', 'On leave'), findsOne);
      expect(inCard('Gone', 'Not active'), findsOne);
      expect(find.textContaining('Available'), findsNothing);
      // Name and "No vehicle", no state in between.
      expect(
        find.descendant(of: card('Free'), matching: find.byType(Text)),
        findsNWidgets(2),
      );
    });

    testWidgets('SOS is on top and names the driver who pressed it',
        (tester) async {
      api.rows = [
        _driver(1, name: 'Aa', status: 'OnTrip', vehicleId: 9, plate: 'TST-9'),
        _driver(3, name: 'Zz'),
      ];
      inbox = FakeInbox(const OwnerInboxState(cards: [_sosCard]));
      await open(tester);
      expect(inCard('Zz', 'Pressed SOS'), findsOne);
      expect(find.text('Pressed SOS'), findsOne);
      expect(top(tester, 'Zz'), lessThan(top(tester, 'Aa')));
    });

    testWidgets('says so when SOS could not be checked', (tester) async {
      inbox = FakeInbox(const OwnerInboxState(failed: {InboxSource.sos}));
      await open(tester);
      expect(find.text('Could not check SOS'), findsOne);
      expect(find.text('Bilal Test'), findsOne);
      await tester.tap(find.text('Try again'));
      expect(inbox.refreshes, 1);
    });

    testWidgets('no signal of the vehicle is on the plate line',
        (tester) async {
      api.rows = [
        _driver(1, vehicleId: 9, plate: 'TST-9'),
        _driver(2, vehicleId: 8, plate: 'TST-8'),
        _driver(4, vehicleId: 7, plate: 'TST-7'),
        _driver(5),
      ];
      await open(
        tester,
        overrides: fakes(
          cars: [
            car(9, age: const Duration(hours: 3, minutes: 5)),
            car(8, speed: 60, ignition: true),
            car(7, age: const Duration(hours: 5), alarm: 'sos'),
          ],
        ),
      );
      expect(find.text('TST-9, No signal 3\u00a0hours'), findsOne);
      expect(find.text('TST-8'), findsOne);
      // The SOS belongs on the state line only.
      expect(find.text('TST-7, No signal'), findsOne);
      expect(find.text('No vehicle'), findsOne);
    });

    testWidgets('warnings', (tester) async {
      final now = DateTime.now();
      final today = DateTime.utc(now.year, now.month, now.day);
      api.rows = [
        _driver(
          1,
          name: 'Ended',
          licence: today.subtract(const Duration(days: 1)),
        ),
        _driver(2, name: 'Soon', licence: today.add(const Duration(days: 30))),
        _driver(4, name: 'Fine', licence: today.add(const Duration(days: 31))),
        _driver(
          5,
          name: 'Stopped',
          status: 'Suspended',
          vehicleId: 9,
          plate: 'TST-9',
        ),
        _driver(6, name: 'New', verification: 'Pending'),
      ];
      await open(tester);
      expect(inCard('Ended', 'Licence is out of date'), findsOne);
      expect(inCard('Soon', 'Licence ends soon'), findsOne);
      expect(find.textContaining('Licence'), findsNWidgets(2));
      expect(inCard('Stopped', 'Suspended, but still has TST-9'), findsOne);
      expect(inCard('New', 'Not verified yet'), findsOne);
      expect(find.text('Not verified yet'), findsOne);
    });

    testWidgets('a company that verifies nobody is not told on each card',
        (tester) async {
      api.rows = [
        _driver(1, name: 'One', verification: 'Pending'),
        _driver(2, name: 'Two', verification: 'Pending'),
      ];
      await open(tester);
      expect(find.text('Two'), findsOne);
      expect(find.text('Not verified yet'), findsNothing);
    });
  });

  group('loading', () {
    testWidgets('grey cards first, then the drivers', (tester) async {
      api.gate = Completer<void>();
      await open(tester);
      expect(find.byType(OwnerSkeleton), findsOne);
      expect(find.text('No drivers yet'), findsNothing);
      api.gate!.complete();
      await tester.pumpAndSettle();
      expect(find.text('Bilal Test'), findsOne);
      expect(find.byType(OwnerSkeleton), findsNothing);
    });

    testWidgets('no drivers', (tester) async {
      api.rows = [];
      await open(tester);
      expect(find.text('No drivers yet'), findsOne);
      expect(find.text('Could not load'), findsNothing);
    });

    testWidgets('a failed load can be tried again', (tester) async {
      api.failFromPage = 1;
      await open(tester);
      expect(find.text('Could not load'), findsOne);
      expect(find.text('No drivers yet'), findsNothing);
      api.failFromPage = null;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('Bilal Test'), findsOne);
      expect(find.text('Could not load'), findsNothing);
    });

    testWidgets('a failed refresh keeps the drivers and says so',
        (tester) async {
      await open(tester, overrides: fakes(onDuty: {1: true}));
      api.failFromPage = 1;
      await tester.fling(find.text('Drivers'), const Offset(0, 400), 1000);
      await tester.pumpAndSettle();
      expect(inCard('Bilal Test', 'On duty'), findsOne);
      expect(find.text('Could not load'), findsOne);
      expect(inbox.refreshes, 1);
    });

    testWidgets('all pages of a big company, each driver once', (tester) async {
      api.rows = [
        for (var i = 1; i <= 250; i++) _driver(i),
        // The list moved while it was read: the same driver twice.
        _driver(100),
        _driver(400, name: 'Zz last'),
      ];
      await open(tester);
      expect(api.pages, [1, 2, 3, 4]);
      await tester.enterText(find.byType(TextField), 'driver 100');
      await tester.pump();
      expect(find.text('Driver 100'), findsOne);
      await tester.enterText(find.byType(TextField), 'zz last');
      await tester.pump();
      expect(find.text('Zz last'), findsOne);
    });

    testWidgets('a server that sends smaller pages', (tester) async {
      api
        ..cap = 50
        ..rows = [for (var i = 1; i <= 120; i++) _driver(i)];
      await open(tester);
      await tester.enterText(find.byType(TextField), 'driver 120');
      await tester.pump();
      expect(find.text('Driver 120'), findsOne);
    });

    testWidgets('first page shows while the next one is on its way',
        (tester) async {
      final second = Completer<void>();
      api = _SlowSecondPage(
        [for (var i = 1; i <= 150; i++) _driver(i)],
        second,
      );
      await open(tester);
      expect(find.text('Driver 1'), findsOne);
      await tester.enterText(find.byType(TextField), 'driver 150');
      await tester.pump();
      expect(find.text('No driver here.'), findsNothing);
      expect(find.byType(OwnerSkeleton), findsOne);
      second.complete();
      await tester.pumpAndSettle();
      expect(find.text('Driver 150'), findsOne);
    });

    testWidgets('attendance that is not allowed costs only the duty line',
        (tester) async {
      await open(tester, overrides: fakes(noAttendance: true));
      expect(find.text('Bilal Test'), findsOne);
      expect(find.text('Could not load'), findsNothing);
      // Asking who is on duty must not answer "nobody".
      await tester.tap(find.byIcon(Icons.filter_list_rounded));
      await tester.pumpAndSettle();
      await tester.tap(find.text('On duty'));
      await tester.pumpAndSettle();
      expect(find.text('Could not load'), findsOne);
      expect(find.text('No driver here.'), findsNothing);
    });
  });

  testWidgets('search by name or plate', (tester) async {
    api.rows = [
      _driver(1, name: 'Bilal Test'),
      _driver(2, name: 'Kamran Test', vehicleId: 9, plate: 'LEA-2023-4567'),
    ];
    await open(tester);
    await tester.enterText(find.byType(TextField), 'lea 2023');
    await tester.pump();
    expect(find.text('Kamran Test'), findsOne);
    expect(find.text('Bilal Test'), findsNothing);
    await tester.enterText(find.byType(TextField), 'nobody');
    await tester.pump();
    expect(find.text('No driver here.'), findsOne);
  });

  testWidgets('filter: notice, dot and Clear', (tester) async {
    api.rows = [
      _driver(1, name: 'Bilal Test'),
      _driver(2, name: 'Kamran Test', status: 'OnTrip'),
    ];
    await open(tester);
    bool dot() =>
        tester.widget<OwnerRoundButton>(find.byType(OwnerRoundButton)).badge;
    expect(dot(), isFalse);
    await tester.tap(find.byIcon(Icons.filter_list_rounded));
    await tester.pumpAndSettle();
    await tester.tap(find.text('On a trip').last);
    await tester.pumpAndSettle();
    expect(find.text('Showing only On a trip'), findsOne);
    expect(dot(), isTrue);
    expect(find.text('Bilal Test'), findsNothing);
    expect(find.text('Kamran Test'), findsOne);
    await tester.tap(find.text('Clear'));
    await tester.pump();
    expect(dot(), isFalse);
    expect(find.text('Bilal Test'), findsOne);
  });

  testWidgets('call only with a phone number; the card opens the driver',
      (tester) async {
    final called = <Object?>[];
    const channel = MethodChannel('plugins.flutter.io/url_launcher');
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(channel, (
      call,
    ) async {
      if (call.method == 'launch') {
        called.add((call.arguments as Map<Object?, Object?>)['url']);
      }
      return true;
    });
    addTearDown(
      () => tester.binding.defaultBinaryMessenger
          .setMockMethodCallHandler(channel, null),
    );
    api.rows = [
      _driver(1, name: 'Bilal Test', phone: '0300 1112222'),
      _driver(2, name: 'Kamran Test', phone: ' '),
    ];
    final opened = await open(tester);
    expect(find.byIcon(Icons.call_rounded), findsOne);
    expect(find.bySemanticsLabel('Call Bilal Test'), findsOne);
    await tester.tap(find.byIcon(Icons.call_rounded));
    await tester.pumpAndSettle();
    expect(called, ['tel:03001112222']);
    expect(opened, isEmpty);
    await tester.tap(find.text('Kamran Test'));
    await tester.pumpAndSettle();
    expect(opened, ['/more/drivers/2']);
  });

  group('Add', () {
    testWidgets('is hidden without the permission', (tester) async {
      await open(tester);
      expect(find.text('Add'), findsNothing);
    });

    testWidgets('opens the form; the list is fresh after it', (tester) async {
      final opened = await open(
        tester,
        overrides: fakes(
          session: ownerSession(
            permissions: [...ownerPermissions, FleetPermissions.driverCreate],
          ),
        ),
      );
      await tester.tap(find.text('Add'));
      await tester.pumpAndSettle();
      expect(opened, ['/more/drivers/new']);
      api.rows = [...api.rows, _driver(2, name: 'New Test')];
      Navigator.of(tester.element(find.byType(SizedBox).first)).pop();
      await tester.pumpAndSettle();
      expect(find.text('New Test'), findsOne);
    });
  });

  group('platform admin', () {
    late _Company company;
    List<Override> admin() => [
          ...fakes(
            session: ownerSession(
              roles: const [FleetRole.superAdmin],
              permissions: [
                ...ownerPermissions,
                FleetPermissions.driverCreate,
              ],
            ),
          ),
          platformCompanyFilterProvider
              .overrideWith((ref) => company = _Company(ref)),
        ];

    testWidgets('all companies: asks to choose one, loads nothing',
        (tester) async {
      await open(tester, overrides: admin());
      expect(find.text('Choose a company to see its drivers'), findsOne);
      expect(find.text('Add'), findsNothing);
      expect(api.pages, isEmpty);
      await expectFits(tester);
    });

    testWidgets('another company clears the list at once', (tester) async {
      await open(tester, overrides: admin());
      company.pick(1);
      await tester.pumpAndSettle();
      expect(find.text('Bilal Test'), findsOne);

      // Company 2 answers late, company 1 even later.
      api.rows = [_driver(8, name: 'Old company')];
      final late = api.gate = Completer<void>();
      company.pick(3);
      await tester.pump();
      expect(find.text('Bilal Test'), findsNothing);
      expect(find.byType(OwnerSkeleton), findsOne);
      api
        ..rows = [_driver(9, name: 'New company')]
        ..gate = null;
      company.pick(2);
      await tester.pumpAndSettle();
      expect(find.text('New company'), findsOne);
      late.complete();
      await tester.pumpAndSettle();
      expect(find.text('Old company'), findsNothing);
      expect(find.text('New company'), findsOne);
    });
  });
}

class _SlowSecondPage extends _Drivers {
  _SlowSecondPage(super.rows, this.second);

  final Completer<void> second;

  @override
  Future<List<DriverListItem>> list({
    String? q,
    String? status,
    String? licenseExpiry,
    int page = 1,
    int pageSize = 100,
  }) async {
    if (page == 2) await second.future;
    return super.list(page: page, pageSize: pageSize);
  }
}
