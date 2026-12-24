import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/core/l10n/l10n.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/dashboard/domain/dashboard_models.dart';
import 'package:sheikh_go_driver/features/dashboard/presentation/dashboard_notifier.dart';
import 'package:sheikh_go_driver/features/dashboard/presentation/owner_home_screen.dart';
import 'package:sheikh_go_driver/features/fleet/data/admin_cross_tenant_api.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';
import 'package:sheikh_go_driver/shared/widgets/sg_ui.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

const _company = 'Example Transport and Logistics Services';
const _driver = 'Muhammad Abdul Rehman Qureshi';
const _place = 'Plot 14, Street 7, Industrial Estate Phase 2, Test City';

FleetSession _session({
  List<String> roles = const [FleetRole.owner],
  List<String> permissions = ownerPermissions,
  bool ai = false,
}) =>
    ownerSession(roles: roles, permissions: permissions).copyWith(
      companyContext: CompanyContext(
        companyId: 1,
        tenantId: 1,
        companyName: _company,
        enabledModuleKeys: [if (ai) 'ai'],
      ),
    );

final _now = DateTime.now();

final _cards = <InboxCard>[
  InboxCard(
    key: 'sos:v1',
    kind: InboxKind.sos,
    done: InboxDone.resolve,
    vehicleIds: const {1},
    plate: 'LEA-2023-4567',
    driverName: _driver,
    driverPhone: '03000000000',
    place: _place,
    time: _now.subtract(const Duration(minutes: 2)),
  ),
  InboxCard(
    key: 'nosignal:2',
    kind: InboxKind.noSignal,
    vehicleIds: const {2},
    plate: 'LEB-2024-7788',
    place: _place,
    time: _now.subtract(const Duration(hours: 3)),
  ),
  InboxCard(
    key: 'fast',
    kind: InboxKind.tooFast,
    done: InboxDone.acknowledge,
    vehicleIds: const {3},
    plate: 'RIZ-2022-1199',
    driverName: _driver,
    speed: 131,
    limit: 80,
    count: 12,
    time: _now.subtract(const Duration(minutes: 40)),
  ),
  InboxCard(
    key: 'service:4',
    kind: InboxKind.service,
    vehicleIds: const {4},
    plate: 'TST-4',
    dueDate: _now.subtract(const Duration(days: 12)),
  ),
  const InboxCard(key: 'papers', kind: InboxKind.papers, count: 3, ended: 3),
];

List<FleetVehicleLocation> _fleet() => [
      car(1, plate: 'LEA-2023-4567', speed: 62, ignition: true),
      car(2, age: const Duration(hours: 3)),
      car(3, speed: 40, ignition: true),
      car(4),
      car(5),
      car(6, tracker: false),
      car(7, alarm: 'sos'),
    ];

/// The old Home's provider; it asks the server twelve things.
class _OldDashboard extends DashboardNotifier {
  _OldDashboard(this.onBuild);
  final VoidCallback onBuild;

  @override
  Future<RoleDashboardData> build() {
    onBuild();
    return Completer<RoleDashboardData>().future;
  }
}

class _LoadingHub extends FakeFleetHub {
  _LoadingHub() : super(const []);

  @override
  Future<FleetHubState> build() => Completer<FleetHubState>().future;
}

class _Home {
  _Home({
    OwnerInboxState inbox = const OwnerInboxState(),
    FakeFleetHub Function()? hub,
    FleetSession? session,
  })  : _inbox = inbox,
        _hub = hub ?? (() => FakeFleetHub(_fleet())),
        session = session ?? _session();

  final OwnerInboxState _inbox;
  final FakeFleetHub Function() _hub;
  final FleetSession session;
  late FakeInbox inbox;
  late FakeFleetHub hub;
  int oldDashboard = 0;
  int hubBuilds = 0;

  List<Override> get overrides => [
        fleetSessionProvider.overrideWithValue(session),
        ownerInboxProvider.overrideWith(() => inbox = FakeInbox(_inbox)),
        fleetHubProvider.overrideWith(() {
          hubBuilds++;
          return hub = _hub();
        }),
        dashboardProvider
            .overrideWith(() => _OldDashboard(() => oldDashboard++)),
        adminCompaniesProvider.overrideWith(
          (ref) async => const [
            AdminCompanyOption(id: 7, name: 'Second Example Company'),
          ],
        ),
      ];

  Future<List<String>> pump(
    WidgetTester tester, {
    PhoneCase phone = const PhoneCase('360', Size(360, 640), 1, Locale('en')),
    Brightness brightness = Brightness.light,
  }) =>
      pumpPhone(
        tester,
        const OwnerHomeScreen(),
        phone: phone,
        brightness: brightness,
        overrides: overrides,
      );
}

void main() {
  setUpAll(loadAppFont);
  setUp(() {
    // The map view never finishes loading: nothing to draw in a test.
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(
      SystemChannels.platform_views,
      (_) => Completer<Object?>().future,
    );
    FlutterSecureStorage.setMockInitialValues({});
  });
  tearDown(() => Hive.box<dynamic>('prefs').clear());

  for (final phone in phoneCases) {
    testWidgets('fits $phone', (tester) async {
      await _Home(
        session: _session(roles: const [FleetRole.tenantAdmin], ai: true),
        inbox: OwnerInboxState(
          cards: _cards,
          failed: const {InboxSource.service, InboxSource.papers},
        ),
      ).pump(tester, phone: phone);
      expect(find.text(_company), findsOneWidget);
      await expectFits(tester);
    });

    testWidgets('platform admin fits $phone', (tester) async {
      await _Home(
        session: _session(roles: const [FleetRole.superAdmin], ai: true),
        inbox: const OwnerInboxState(needsCompany: true),
        hub: () => FakeFleetHub([for (var i = 1; i < 1300; i++) car(i)]),
      ).pump(tester, phone: phone);
      await expectFits(tester);
    });

    testWidgets('trouble and empty fit $phone', (tester) async {
      await _Home(
        inbox: const OwnerInboxState(failed: {InboxSource.vehicles}),
        hub: () => FakeFleetHub(const [], error: 'no network'),
      ).pump(tester, phone: phone);
      await expectFits(tester);
    });
  }

  testWidgets('dark mode fits', (tester) async {
    await _Home(inbox: OwnerInboxState(cards: _cards))
        .pump(tester, brightness: Brightness.dark);
    await expectFits(tester);
  });

  testWidgets('first load: grey bar, no number, not "Nothing needs you now"',
      (tester) async {
    await _Home(
      inbox: const OwnerInboxState(loading: true),
      hub: () => _LoadingHub(),
    ).pump(tester);
    expect(find.byType(SgSkeleton), findsNWidgets(2));
    expect(find.textContaining('need'), findsNothing);
    expect(find.text('Nothing needs you now'), findsNothing);
    expect(find.text('0'), findsNothing);
    expect(find.text('Moving'), findsNothing);
  });

  testWidgets('an SOS is shown while the rest is still being checked',
      (tester) async {
    await _Home(
      inbox: const OwnerInboxState(
        loading: true,
        cards: [
          InboxCard(
            key: 'sos:1',
            kind: InboxKind.sos,
            vehicleIds: {1},
            driverName: 'Test Driver',
          ),
        ],
      ),
    ).pump(tester);
    expect(find.text('Test Driver pressed SOS'), findsOneWidget);
    expect(find.text('Nothing needs you now'), findsNothing);
  });

  testWidgets('nothing waiting: Nothing needs you now', (tester) async {
    await _Home().pump(tester);
    expect(find.text('Nothing needs you now'), findsOneWidget);
    expect(find.textContaining('See all'), findsNothing);
  });

  testWidgets('one thing', (tester) async {
    await _Home(inbox: OwnerInboxState(cards: _cards.take(1).toList()))
        .pump(tester);
    expect(find.text('1 thing needs you'), findsOneWidget);
    expect(find.textContaining('See all'), findsNothing);
  });

  testWidgets('three rows, the number is all cards, SOS first', (tester) async {
    await _Home(inbox: OwnerInboxState(cards: _cards)).pump(tester);
    expect(find.text('5 things need you'), findsOneWidget);
    expect(find.text('See all 5'), findsOneWidget);
    expect(find.text('$_driver pressed SOS'), findsOneWidget);
    expect(find.text('No signal for 3\u00a0hours'), findsOneWidget);
    expect(find.text('Too fast: 131\u00a0km/\u2060h, 12\u00a0times'),
        findsOneWidget);
    expect(find.text('Service is late'), findsNothing);
    expect(
      tester.getTopLeft(find.textContaining('pressed SOS')).dy,
      lessThan(tester.getTopLeft(find.textContaining('No signal for')).dy),
    );
  });

  testWidgets('exactly three: no See all', (tester) async {
    await _Home(inbox: OwnerInboxState(cards: _cards.take(3).toList()))
        .pump(tester);
    expect(find.text('3 things need you'), findsOneWidget);
    expect(find.textContaining('See all'), findsNothing);
  });

  testWidgets('more alerts than the app reads: 1000+', (tester) async {
    await _Home(
      inbox: OwnerInboxState(
        more: true,
        cards: [
          for (var i = 0; i < 1000; i++)
            InboxCard(key: '$i', kind: InboxKind.tooFast, vehicleIds: {i}),
        ],
      ),
    ).pump(tester);
    expect(find.text('1000+ things need you'), findsOneWidget);
    expect(find.text('See all 1000+'), findsOneWidget);
  });

  testWidgets('a failed check never reads as Nothing needs you now',
      (tester) async {
    final home = _Home(
      inbox: const OwnerInboxState(failed: {InboxSource.service}),
    );
    await home.pump(tester);
    expect(find.text('Nothing needs you now'), findsNothing);
    expect(find.text('Could not check everything'), findsOneWidget);
    expect(find.text('Could not check: service'), findsOneWidget);

    await tester.tap(find.text('Try again'));
    await tester.pump();
    expect(home.inbox.refreshes, 1);
    expect(home.hub.refreshes, 1);
  });

  testWidgets('a failed check keeps the cards that are known', (tester) async {
    await _Home(
      inbox: OwnerInboxState(
        cards: _cards.take(2).toList(),
        failed: const {InboxSource.papers},
      ),
    ).pump(tester);
    expect(find.text('2 things need you'), findsOneWidget);
    expect(find.text('Could not check: papers'), findsOneWidget);
  });

  testWidgets('counts add up to all vehicles and open their list',
      (tester) async {
    Finder count(String label) => find.ancestor(
          of: find.text(label),
          matching: find.byType(InkWell),
        );
    int number(String label) => int.parse(
          tester
              .widget<Text>(
                find
                    .descendant(of: count(label), matching: find.byType(Text))
                    .first,
              )
              .data!,
        );
    for (final (label, route, expected) in [
      ('Moving', '/fleet?status=moving', 2),
      ('Parked', '/fleet?status=parked', 3),
      ('No signal', '/fleet?status=offline', 2),
    ]) {
      final opened = await _Home().pump(tester);
      expect(number(label), expected, reason: label);
      expect(
        number('Moving') + number('Parked') + number('No signal'),
        _fleet().length,
      );
      expect(tester.getSize(count(label)).height, greaterThanOrEqualTo(64));
      await tester.tap(find.text(label));
      await tester.pumpAndSettle();
      expect(opened, [route]);
      await tester.pumpWidget(const SizedBox());
    }
  });

  testWidgets('vehicles that did not load are never zeros', (tester) async {
    final home = _Home(hub: () => FakeFleetHub(const [], error: 'no network'));
    await home.pump(tester);
    expect(find.text('Could not load the vehicles'), findsOneWidget);
    expect(find.text('0'), findsNothing);
    expect(find.text('Moving'), findsNothing);
    await tester.tap(find.text('Try again'));
    await tester.pump();
    expect(home.hub.refreshes, 1);
  });

  testWidgets('a failed refresh keeps the vehicles', (tester) async {
    await _Home(
      hub: () => FakeFleetHub(_fleet(), error: 'no network'),
      session: _session(roles: const [FleetRole.superAdmin]),
      inbox: const OwnerInboxState(needsCompany: true),
    ).pump(tester);
    expect(find.text('Moving'), findsOneWidget);
    expect(find.text('Could not load the vehicles'), findsOneWidget);
  });

  testWidgets('vehicles that failed are mentioned once', (tester) async {
    for (final rows in [_fleet(), <FleetVehicleLocation>[]]) {
      final home = _Home(
        hub: () => FakeFleetHub(rows, error: 'no network'),
        inbox: const OwnerInboxState(failed: {InboxSource.vehicles}),
      );
      await home.pump(tester);
      expect(find.text('Could not check: vehicles'), findsOneWidget);
      expect(find.text('Could not load the vehicles'), findsNothing);
      expect(find.text('0'), findsNothing);
      expect(find.text('Moving'), rows.isEmpty ? findsNothing : findsOneWidget);
      await tester.tap(find.text('Try again'));
      await tester.pump();
      expect(home.hub.refreshes, 1);
      await tester.pumpWidget(const SizedBox());
    }
  });

  testWidgets('failed vehicles are not left unsaid during the first check',
      (tester) async {
    await _Home(
      hub: () => FakeFleetHub(const [], error: 'no network'),
      inbox: const OwnerInboxState(
        loading: true,
        failed: {InboxSource.vehicles},
      ),
    ).pump(tester);
    expect(find.text('Could not load the vehicles'), findsOneWidget);
  });

  testWidgets('a company without vehicles', (tester) async {
    await _Home(hub: () => FakeFleetHub(const [])).pump(tester);
    expect(find.text('No vehicles yet'), findsOneWidget);
    expect(find.byType(GoogleMap), findsNothing);
  });

  testWidgets('no GPS.View: no map, no counts, no vehicle request',
      (tester) async {
    final home = _Home(
      session: _session(
        permissions: const [
          FleetPermissions.vehicleView,
          FleetPermissions.maintenanceView,
        ],
      ),
      inbox: OwnerInboxState(cards: _cards.skip(3).toList()),
    );
    final opened = await home.pump(tester);
    expect(home.hubBuilds, 0);
    expect(find.text('Moving'), findsNothing);
    expect(find.byType(GoogleMap), findsNothing);
    // No Alerts tab either, so the card opens its own screen.
    await tester.tap(find.text('Service is late'));
    await tester.pumpAndSettle();
    expect(opened, ['/fleet/maintenance']);
  });

  testWidgets('the old dashboard is never asked', (tester) async {
    final home = _Home(inbox: OwnerInboxState(cards: _cards));
    await home.pump(tester);
    await tester.drag(find.byType(Scrollable).first, const Offset(0, 400));
    await tester.pump(const Duration(seconds: 1));
    await tester.pump(const Duration(seconds: 1));
    expect(home.inbox.refreshes, 1);
    expect(home.hub.refreshes, 1);
    expect(home.oldDashboard, 0);
  });

  testWidgets('map: hidden on tight phones, opens the real map',
      (tester) async {
    final opened = await _Home().pump(tester);
    expect(find.byType(GoogleMap), findsOneWidget);
    await tester.tap(find.byType(OwnerHomeMap));
    await tester.pumpAndSettle();
    expect(opened, ['/fleet/map']);
    await tester.pumpWidget(const SizedBox());

    await _Home().pump(tester, phone: phoneCases.first);
    expect(find.byType(GoogleMap), findsNothing);
    expect(find.text('Moving'), findsOneWidget);
  });

  testWidgets('map: whole zoom step on Android, so no vehicle is cut off',
      (tester) async {
    await _Home(hub: () => FakeFleetHub([for (var i = 1; i < 30; i++) car(i)]))
        .pump(tester);
    final camera =
        tester.widget<GoogleMap>(find.byType(GoogleMap)).initialCameraPosition;
    expect(camera.zoom, camera.zoom.floorToDouble());
    // All 28 steps of 0.01 degrees are inside, with room for a dot.
    final world = 256 * math.pow(2, camera.zoom);
    final map = tester.getSize(find.byType(GoogleMap));
    expect(0.28 / 360 * world, lessThan(map.width - 24));
    expect(0.28 / 360 * world / 0.85, lessThan(map.height - 24));
    expect(camera.target.latitude, closeTo(31.65, 0.001));
  });

  testWidgets('map: other vehicles at once, moves of the same ones later',
      (tester) async {
    Set<String> ids() => {
          for (final m
              in tester.widget<GoogleMap>(find.byType(GoogleMap)).markers)
            m.markerId.value,
        };
    double firstLat() => tester
        .widget<GoogleMap>(find.byType(GoogleMap))
        .markers
        .firstWhere((m) => m.markerId.value == '8')
        .position
        .latitude;
    Future<void> show(List<FleetVehicleLocation> v) => tester.pumpWidget(
          MaterialApp(
            theme: AppTheme.light,
            localizationsDelegates: AppLocalizations.localizationsDelegates,
            home: OwnerHomeMap(vehicles: v),
          ),
        );
    // The dots are drawn by the engine, outside the test clock.
    await tester.runAsync(() async {
      await show([car(1), car(2)]);
      await Future<void>.delayed(const Duration(milliseconds: 200));
    });
    await tester.pump();
    expect(ids(), {'1', '2'});

    await show([car(8), car(9)]);
    expect(ids(), {'8', '9'});

    final before = firstLat();
    await show([car(8).copyWith(latitude: 30), car(9)]);
    expect(firstLat(), before);
    await tester.pump(const Duration(seconds: 21));
    expect(firstLat(), 30);
  });

  testWidgets('Ask AI only for those who already have it', (tester) async {
    await _Home(session: _session(ai: true)).pump(tester);
    expect(find.text('Ask AI'), findsNothing);
    await tester.pumpWidget(const SizedBox());

    final opened = await _Home(
      session: _session(roles: const [FleetRole.tenantAdmin], ai: true),
    ).pump(tester);
    await tester.tap(find.text('Ask AI'));
    await tester.pumpAndSettle();
    expect(opened, ['/ai']);
  });

  testWidgets('an owner sees the company name, not a button', (tester) async {
    await _Home().pump(tester);
    expect(find.text(_company), findsOneWidget);
    expect(find.byIcon(Icons.expand_more_rounded), findsNothing);
  });

  testWidgets('platform admin chooses a company', (tester) async {
    await _Home(
      session: _session(roles: const [FleetRole.superAdmin]),
      inbox: const OwnerInboxState(needsCompany: true),
    ).pump(tester);
    expect(find.text('All companies'), findsOneWidget);
    expect(find.text('Nothing needs you now'), findsNothing);
    // Counts and map are for all companies together.
    expect(find.text('Moving'), findsOneWidget);

    await tester.tap(find.text('Choose company'));
    await tester.pumpAndSettle();
    await tester.runAsync(() async {
      await tester.tap(find.text('Second Example Company'));
      await Future<void>.delayed(const Duration(milliseconds: 200));
    });
    await tester.pumpAndSettle();
    expect(find.text('Second Example Company'), findsOneWidget);
    expect(find.text('All companies'), findsNothing);

    await tester.tap(find.text('Second Example Company'));
    await tester.pumpAndSettle();
    expect(find.byType(BottomSheet), findsOneWidget);
  });

  testWidgets('Alerts and counts switch tab; map and AI can go back',
      (tester) async {
    final home = _Home(
      session: _session(roles: const [FleetRole.tenantAdmin], ai: true),
      inbox: OwnerInboxState(cards: _cards),
    );
    final router = GoRouter(
      routes: [
        GoRoute(path: '/', builder: (_, __) => const OwnerHomeScreen()),
        for (final path in ['/alerts', '/fleet', '/fleet/map', '/ai'])
          GoRoute(path: path, builder: (_, __) => Text('at $path')),
      ],
    );
    addTearDown(router.dispose);
    await tester.pumpWidget(
      ProviderScope(
        overrides: home.overrides,
        child: MaterialApp.router(
          theme: AppTheme.light,
          localizationsDelegates: AppLocalizations.localizationsDelegates,
          routerConfig: router,
        ),
      ),
    );
    for (final (what, path, back) in [
      (find.textContaining('pressed SOS'), '/alerts', false),
      (find.text('See all 5'), '/alerts', false),
      (find.text('Parked'), '/fleet', false),
      (find.byType(OwnerHomeMap), '/fleet/map', true),
      (find.text('Ask AI'), '/ai', true),
    ]) {
      router.go('/');
      await tester.pumpAndSettle();
      await tester.ensureVisible(what);
      await tester.pumpAndSettle();
      await tester.tap(what);
      await tester.pumpAndSettle();
      expect(find.text('at $path'), findsOneWidget);
      expect(router.canPop(), back, reason: path);
    }
  });
}
