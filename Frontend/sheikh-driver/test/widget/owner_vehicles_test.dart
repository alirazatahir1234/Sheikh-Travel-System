import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/data/admin_cross_tenant_api.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/vehicle_group.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_vehicle_filters.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/owner/owner_vehicles_screen.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';
import 'package:sheikh_go_driver/shared/widgets/owner_ui.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

/// A hub whose state the test sets.
class _Hub extends FakeFleetHub {
  _Hub(super.vehicles, {super.error});

  void show(FleetHubState next) => state = AsyncData(next);
}

/// The first load never ends.
class _SlowHub extends FakeFleetHub {
  _SlowHub() : super(const []);

  @override
  Future<FleetHubState> build() => Completer<FleetHubState>().future;
}

const _longPlace = 'Shop 14, Old Grain Market Road, near the Water Tank, '
    'Test City, Test Province';

/// Two moving, two parked, three without signal.
List<FleetVehicleLocation> _fleet() => [
      car(
        1,
        plate: 'LEA-2023-4567',
        name: 'Test Hiace Grand Cabin 2023',
        driver: 'Muhammad Abdullah Test Khan',
        speed: 62,
        ignition: true,
        address: _longPlace,
      ),
      car(2, plate: 'TST-102', speed: 48, ignition: true, alarm: 'sos'),
      car(3, plate: 'TST-103', driver: null, phone: null),
      car(4, plate: 'TST-104', ignition: true),
      car(5, plate: 'TST-105', age: const Duration(hours: 3)),
      car(6, plate: 'TST-106', tracker: false),
      car(7, plate: 'TST-107', everSeen: false),
    ];

Finder _cards() =>
    find.byWidgetPredicate((w) => w is OwnerCard && w.onTap != null);

/// Number above [label] in the four boxes.
int _count(WidgetTester tester, String label) => tester
    .widget<OwnerChoices<VehicleGroup?>>(
      find.byType(OwnerChoices<VehicleGroup?>),
    )
    .choices
    .singleWhere((c) => c.label == label)
    .count!;

void main() {
  setUpAll(loadAppFont);
  setUp(() => FlutterSecureStorage.setMockInitialValues({}));

  Future<List<String>> pump(
    WidgetTester tester, {
    FakeFleetHub? hub,
    VehicleGroup? group,
    FleetSession? session,
    PhoneCase? phone,
    Brightness brightness = Brightness.light,
    Widget? screen,
    List<InboxCard> cards = const [],
  }) =>
      pumpPhone(
        tester,
        screen ?? OwnerVehiclesScreen(group: group),
        phone: phone ??
            // High enough to build every card.
            const PhoneCase('tall', Size(360, 1600), 1, Locale('en')),
        brightness: brightness,
        overrides: [
          fleetHubProvider.overrideWith(() => hub ?? _Hub(_fleet())),
          ownerInboxProvider
              .overrideWith(() => FakeInbox(OwnerInboxState(cards: cards))),
          fleetSessionProvider.overrideWithValue(session ?? ownerSession()),
          adminCompaniesProvider.overrideWith(
            (ref) async => const [
              AdminCompanyOption(id: 7, name: 'Test Transport and Logistics'),
            ],
          ),
        ],
      );

  for (final phone in phoneCases) {
    testWidgets('fits $phone', (tester) async {
      await pump(tester, phone: phone);
      await expectFits(tester);
    });

    testWidgets('filter sheet fits $phone', (tester) async {
      await pump(tester, phone: phone);
      await tester.tap(find.byIcon(Icons.tune_rounded));
      await tester.pumpAndSettle();
      final sheet = find.byType(BottomSheet);
      final scroll = tester.state<ScrollableState>(
        find.descendant(of: sheet, matching: find.byType(Scrollable)).first,
      );
      expect(layoutProblems(tester), isEmpty);
      scroll.position.jumpTo(scroll.position.maxScrollExtent);
      await tester.pump();
      expect(tester.takeException(), isNull);
      expect(layoutProblems(tester), isEmpty);
    });
  }

  testWidgets('fits in dark mode, for a platform admin, with every notice',
      (tester) async {
    final hub = _Hub(
      [
        for (final v in _fleet())
          FleetVehicleLocation(
            vehicleId: v.vehicleId,
            vehicleName: v.vehicleName,
            registrationNumber: v.registrationNumber,
            status: v.status,
            latitude: v.latitude,
            longitude: v.longitude,
            lastUpdated: v.lastUpdated,
            speed: v.speed,
            driverName: v.driverName,
            hasGps: v.hasGps,
            ignition: v.ignition,
            address: v.address,
            companyName: 'Test Transport and Logistics (Private) Limited',
          ),
      ],
      error: 'offline',
    );
    await pump(
      tester,
      hub: hub,
      phone: phoneCases[1],
      brightness: Brightness.dark,
      session: ownerSession(roles: const [FleetRole.superAdmin]),
    );
    expect(find.text('All companies'), findsOneWidget);
    await expectFits(tester);
    expect(
      find.textContaining('Test Transport and Logistics (Private) Limited, '),
      findsWidgets,
    );
  });

  testWidgets('counts add up to all and equal the cards', (tester) async {
    await pump(tester);
    expect(_count(tester, 'All'), 7);
    expect(_cards(), findsNWidgets(7));
    var sum = 0;
    for (final group in ['Moving', 'Parked', 'No signal']) {
      final n = _count(tester, group);
      sum += n;
      await tester.tap(
        find.descendant(
          of: find.byType(OwnerChoices<VehicleGroup?>),
          matching: find.text(group),
        ),
      );
      await tester.pump();
      expect(_cards(), findsNWidgets(n), reason: group);
    }
    expect(sum, 7);
  });

  testWidgets('SOS first, then moving, parked, no signal, no tracker',
      (tester) async {
    await pump(tester);
    final plates = [
      for (final e in find.byType(VehicleLines).evaluate())
        (e.widget as VehicleLines).vehicle.registrationNumber,
    ];
    expect(plates, [
      'TST-102',
      'LEA-2023-4567',
      'TST-103',
      'TST-104',
      'TST-105',
      // Never reported: by plate, under their own heading in No signal.
      'TST-106',
      'TST-107',
    ]);
  });

  testWidgets('No signal: the ones that never reported have a heading',
      (tester) async {
    await pump(tester, group: VehicleGroup.noSignal);
    final heading =
        tester.getTopLeft(find.text('No tracker, or nothing sent yet')).dy;
    expect(tester.getTopLeft(find.text('TST-105')).dy, lessThan(heading));
    expect(tester.getTopLeft(find.text('TST-106')).dy, greaterThan(heading));
    expect(tester.getTopLeft(find.text('TST-107')).dy, greaterThan(heading));
  });

  testWidgets('red and on top while its SOS is on the to-do list',
      (tester) async {
    await pump(
      tester,
      hub: _Hub([car(1, speed: 60, ignition: true), car(2)]),
      cards: const [
        InboxCard(key: 's', kind: InboxKind.sos, vehicleIds: {2}),
      ],
    );
    final first = tester.widget<VehicleLines>(find.byType(VehicleLines).first);
    expect(first.vehicle.vehicleId, 2);
    expect(find.text('Pressed SOS, Parked'), findsOneWidget);
    expect(_count(tester, 'Moving'), 1);
    expect(_count(tester, 'Parked'), 1);
  });

  testWidgets('"Has an alert" and "No alert" ask the to-do list',
      (tester) async {
    await pump(
      tester,
      hub: _Hub([car(1), car(2), car(3)]),
      cards: const [
        InboxCard(key: 'p', kind: InboxKind.powerCut, vehicleIds: {2}),
      ],
    );
    Future<void> choose(String name) async {
      await tester.tap(find.byIcon(Icons.tune_rounded));
      await tester.pumpAndSettle();
      await tester.tap(find.text(name).last);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Close'));
      await tester.pumpAndSettle();
    }

    await choose('Has an alert');
    expect(find.text('TST-2'), findsOneWidget);
    expect(_cards(), findsOneWidget);
    await choose('No alert');
    expect(find.text('TST-2'), findsNothing);
    expect(_cards(), findsNWidgets(2));
  });

  testWidgets('a big number stays in one piece', (tester) async {
    await pump(
      tester,
      phone: phoneCases[1],
      hub: _Hub([for (var i = 1; i <= 2000; i++) car(i)]),
    );
    final number = tester.renderObject<RenderParagraph>(
      find.descendant(
        of: find.text('2000').first,
        matching: find.byType(RichText),
      ),
    );
    expect(number.size.height, lessThan(40));
  });

  testWidgets('words: no tracker, never sent, no driver, engine on',
      (tester) async {
    await pump(tester);
    expect(find.text('No tracker'), findsOneWidget);
    expect(find.text('Never sent a signal'), findsOneWidget);
    expect(find.text('No signal 3\u00a0hours'), findsOneWidget);
    expect(find.text('Engine on, standing'), findsOneWidget);
    expect(find.text('No driver, Test Van'), findsOneWidget);
    expect(find.text('Last seen at Main Road, Test City'), findsOneWidget);
    expect(find.text('62\u00A0km/\u2060h'), findsOneWidget);
  });

  testWidgets('"km/h" stays on one line in a narrow card', (tester) async {
    await pump(tester, phone: phoneCases[1]);
    final state = tester.renderObject<RenderParagraph>(
      find.descendant(
        of: find.text('Pressed SOS, 48\u00A0km/\u2060h'),
        matching: find.byType(RichText),
      ),
    );
    final text = state.text.toPlainText();
    final tops = {
      for (final b in state.getBoxesForSelection(
        TextSelection(
          baseOffset: text.indexOf('48'),
          extentOffset: text.length,
        ),
      ))
        b.top.round(),
    };
    expect(tops, hasLength(1));
  });

  testWidgets('an old speed is not shown', (tester) async {
    await pump(
      tester,
      hub: _Hub([
        car(1, speed: 62, ignition: true, age: const Duration(minutes: 5)),
      ]),
    );
    expect(find.text('Moving, 5\u00a0min ago'), findsOneWidget);
    expect(find.textContaining('km/\u2060h'), findsNothing);
  });

  testWidgets('the group of a link is chosen, and followed when it changes',
      (tester) async {
    final link = ValueNotifier<VehicleGroup?>(VehicleGroup.noSignal);
    addTearDown(link.dispose);
    await pump(
      tester,
      screen: ValueListenableBuilder(
        valueListenable: link,
        builder: (_, g, __) => OwnerVehiclesScreen(group: g),
      ),
    );
    expect(_cards(), findsNWidgets(3));
    link.value = VehicleGroup.moving;
    await tester.pump();
    expect(_cards(), findsNWidgets(2));
    link.value = null;
    await tester.pump();
    expect(_cards(), findsNWidgets(7));
  });

  testWidgets('search by plate and by driver; counts stay for all vehicles',
      (tester) async {
    await pump(tester);
    await tester.enterText(find.byType(TextField), '4567');
    await tester.pump();
    expect(_cards(), findsOneWidget);
    expect(_count(tester, 'All'), 7);
    await tester.enterText(find.byType(TextField), 'abdullah');
    await tester.pump();
    expect(find.text('LEA-2023-4567'), findsOneWidget);
    await tester.enterText(find.byType(TextField), 'nobody');
    await tester.pump();
    expect(find.text('No vehicle here.'), findsOneWidget);
  });

  testWidgets('a filter shortens the list, says so, and leaves others alone',
      (tester) async {
    await pump(tester);
    await tester.tap(find.byIcon(Icons.tune_rounded));
    await tester.pumpAndSettle();
    await tester.tap(find.text('No driver'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Close'));
    await tester.pumpAndSettle();
    expect(_cards(), findsOneWidget);
    expect(find.text('Showing only No driver'), findsOneWidget);
    expect(
      tester
          .widgetList<OwnerRoundButton>(find.byType(OwnerRoundButton))
          .any((b) => b.badge),
      isTrue,
    );
    final box = ProviderScope.containerOf(
      tester.element(find.byType(OwnerVehiclesScreen)),
    );
    expect(
      box.read(fleetHubProvider).requireValue.filters,
      same(FleetVehicleFilters.empty),
    );
    await tester.tap(find.text('Clear'));
    await tester.pump();
    expect(_cards(), findsNWidgets(7));
    expect(find.textContaining('Showing only'), findsNothing);
  });

  testWidgets('"Who drives what" is in the filter sheet, by permission',
      (tester) async {
    final opened = await pump(tester);
    await tester.tap(find.byIcon(Icons.tune_rounded));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Who drives what'));
    await tester.pumpAndSettle();
    expect(opened, ['/fleet/assignments']);
  });

  testWidgets('no "Who drives what" without the right to see it',
      (tester) async {
    final session = ownerSession(roles: const [FleetRole.gpsOperator]);
    expect(session.canSeeFleetAssignments, isFalse);
    await pump(tester, session: session);
    expect(find.text('All companies'), findsNothing);
    await tester.tap(find.byIcon(Icons.tune_rounded));
    await tester.pumpAndSettle();
    expect(find.text('Who drives what'), findsNothing);
  });

  testWidgets('a card opens the vehicle, Map opens the map', (tester) async {
    final opened = await pump(tester);
    await tester.tap(find.text('TST-104'));
    await tester.pumpAndSettle();
    expect(opened, ['/fleet/vehicles/4']);
  });

  for (final phone in [phoneCases[0], phoneCases[3]]) {
    testWidgets('Map button on $phone', (tester) async {
      final opened = await pump(tester, phone: phone);
      // The smallest phone has no title row, only the round button.
      expect(
        find.text('Vehicles'),
        phone == phoneCases[0] ? findsNothing : findsOneWidget,
      );
      await tester.tap(find.byIcon(Icons.map_outlined));
      await tester.pumpAndSettle();
      expect(opened, ['/fleet/map']);
    });
  }

  testWidgets('first load: grey cards, no zeros', (tester) async {
    await pump(tester, hub: _SlowHub());
    expect(find.byType(OwnerSkeleton), findsOneWidget);
    expect(find.text('0'), findsNothing);
    expect(find.text('No vehicles yet'), findsNothing);
  });

  testWidgets('company switch: the old rows are gone, grey cards again',
      (tester) async {
    final hub = _Hub(_fleet());
    await pump(tester, hub: hub);
    hub.show(const FleetHubState(isRefreshing: true));
    await tester.pump();
    expect(_cards(), findsNothing);
    expect(find.byType(OwnerSkeleton), findsOneWidget);
    hub.show(FleetHubState(locations: [car(9)]));
    await tester.pump();
    expect(find.text('TST-9'), findsOneWidget);
  });

  testWidgets('failed load without rows is an error, not "no vehicles"',
      (tester) async {
    final hub = _Hub(const [], error: 'offline');
    await pump(tester, hub: hub);
    expect(find.text('Could not load the vehicles'), findsOneWidget);
    expect(find.text('No vehicles yet'), findsNothing);
    expect(find.text('No vehicle here.'), findsNothing);
    await tester.tap(find.text('Try again'));
    expect(hub.refreshes, 1);
  });

  testWidgets('failed load with rows keeps them and says so', (tester) async {
    final hub = _Hub(_fleet(), error: 'offline');
    await pump(tester, hub: hub);
    expect(_cards(), findsNWidgets(7));
    expect(find.text('Could not check: vehicles'), findsOneWidget);
    await tester.tap(find.text('Try again'));
    expect(hub.refreshes, 1);
  });

  testWidgets('a company without vehicles', (tester) async {
    await pump(tester, hub: _Hub(const []));
    expect(find.text('No vehicles yet'), findsOneWidget);
    expect(find.text('Try again'), findsNothing);
  });

  testWidgets('pull down asks the server again', (tester) async {
    final hub = _Hub(_fleet());
    await pump(tester, hub: hub);
    await tester.fling(find.text('TST-104'), const Offset(0, 500), 1500);
    await tester.pumpAndSettle();
    expect(hub.refreshes, 1);
  });

  testWidgets('a big fleet builds only the cards on screen', (tester) async {
    await pump(
      tester,
      phone: phoneCases[3],
      hub: _Hub([for (var i = 1; i <= 400; i++) car(i)]),
    );
    expect(_count(tester, 'All'), 400);
    expect(find.byType(VehicleLines).evaluate().length, lessThan(20));
  });

  testWidgets('a platform admin sees and changes the company', (tester) async {
    await pump(
      tester,
      session: ownerSession(roles: const [FleetRole.superAdmin]),
    );
    await tester.tap(find.text('All companies'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Test Transport and Logistics'));
    // The choice is saved on the phone first.
    await tester.runAsync(
      () => Future<void>.delayed(const Duration(milliseconds: 50)),
    );
    await tester.pumpAndSettle();
    expect(find.text('All companies'), findsNothing);
    expect(find.text('Test Transport and Logistics'), findsOneWidget);
  });
}
