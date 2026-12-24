import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/l10n/l10n.dart';
import 'package:sheikh_go_driver/features/alerts/data/gps_alerts_api.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner/inbox_card_view.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_alerts_screen.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/data/admin_cross_tenant_api.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';
import 'package:sheikh_go_driver/features/sos_dispatch/data/sos_dispatch_api.dart';
import 'package:sheikh_go_driver/features/sos_dispatch/domain/sos_event.dart';
import 'package:sheikh_go_driver/shared/widgets/owner_ui.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

/// Tall enough to build every card at once.
const _tall = PhoneCase('tall', Size(400, 6000), 1, Locale('en'));

const _longDriver = 'Muhammad Abdullah Khan';
const _longPlate = 'LEA-2023-4567';
const _longPlace =
    'Plot 14, Main Boulevard, Industrial Area Phase 2, Test City';

DateTime _ago(int minutes) =>
    DateTime.now().subtract(Duration(minutes: minutes));

InboxCard _sos({
  String key = 'sos:v1',
  Set<int> vehicles = const {1},
  String? phone = '03000000000',
  double? lat,
  double? lng,
  List<int> alertIds = const [],
}) =>
    InboxCard(
      key: key,
      kind: InboxKind.sos,
      done: InboxDone.resolve,
      vehicleIds: vehicles,
      plate: vehicles.isEmpty ? null : _longPlate,
      driverName: _longDriver,
      driverPhone: phone,
      place: _longPlace,
      time: _ago(2),
      sosIds: const [7],
      alertIds: alertIds,
      latitude: lat,
      longitude: lng,
    );

InboxCard _alert(
  String key,
  InboxKind kind,
  String type, {
  int vehicle = 1,
  InboxDone done = InboxDone.acknowledge,
  List<int> ids = const [11],
}) =>
    InboxCard(
      key: key,
      kind: kind,
      type: type,
      done: done,
      vehicleIds: {vehicle},
      plate: vehicle == 1 ? _longPlate : 'TST-$vehicle',
      company: 'Sample Transport and Logistics Company',
      driverName: _longDriver,
      driverPhone: '03000000000',
      time: _ago(125),
      count: ids.length,
      alertIds: ids,
      speed: kind == InboxKind.tooFast ? 128 : null,
      limit: kind == InboxKind.tooFast ? 80 : null,
      zone: 'Industrial Area Warehouse Number 14',
    );

final _power = _alert(
  'power:1',
  InboxKind.powerCut,
  'power_cut',
  done: InboxDone.resolve,
);
final _speed =
    _alert('speed:1', InboxKind.tooFast, 'speed_exceeded', ids: [11, 12, 13]);
final _braking = _alert('brake:2', InboxKind.hardBraking, 'harsh_braking',
    vehicle: 2, ids: [21]);
final _silent = InboxCard(
  key: 'nosignal:3',
  kind: InboxKind.noSignal,
  vehicleIds: const {3},
  plate: 'TST-3',
  place: _longPlace,
  time: _ago(190),
);
const _silentMany = InboxCard(
  key: 'nosignal',
  kind: InboxKind.noSignal,
  vehicleIds: {3, 4, 5},
  count: 3,
);
final _theft = InboxCard(
  key: 'theft:4',
  kind: InboxKind.theft,
  vehicleIds: const {4},
  plate: 'TST-4',
  time: _ago(4),
);
final _service = InboxCard(
  key: 'service:1',
  kind: InboxKind.service,
  vehicleIds: const {1},
  plate: _longPlate,
  dueDate: DateTime.now().subtract(const Duration(days: 12)),
);
const _papers = InboxCard(
  key: 'papers',
  kind: InboxKind.papers,
  count: 5,
  ended: 2,
  endingSoon: 3,
);

final _all = [
  _sos(),
  _sos(key: 'sos:e9', vehicles: {}, lat: 31.5, lng: 74.3),
  _theft,
  _power,
  _alert(
    'zone:1',
    InboxKind.leftZone,
    'geofence_after_hours_exit',
    done: InboxDone.resolve,
    ids: [31],
  ),
  _silent,
  _speed,
  _braking,
  _alert('battery:1', InboxKind.lowBattery, 'low_battery', ids: [41]),
  _alert('other:1', InboxKind.vehicleAlert, 'low_fuel', ids: [51, 52]),
  _service,
  _papers,
];

InboxCard _engine(int vehicle, {int count = 14}) => InboxCard(
      key: 'engine:$vehicle',
      kind: InboxKind.engine,
      type: 'ignition_on',
      vehicleIds: {vehicle},
      plate: 'TST-$vehicle',
      time: _ago(6),
      count: count,
      alertIds: [900 + vehicle],
    );

List<Override> _overrides({
  OwnerInboxNotifier? inbox,
  FleetSession? session,
  List<InboxCard> engine = const [],
  bool engineFails = false,
  FutureOr<List<InboxCard>> Function(Ref)? done,
}) =>
    [
      fleetSessionProvider.overrideWithValue(session ?? ownerSession()),
      fleetHubProvider.overrideWith(
        () => FakeFleetHub([car(1, plate: _longPlate), car(2)]),
      ),
      if (inbox != null) ownerInboxProvider.overrideWith(() => inbox),
      ownerEngineTodayProvider
          .overrideWith((ref) async => engineFails ? throw 'down' : engine),
      ownerDoneProvider.overrideWith(done ?? (ref) async => const []),
    ];

OwnerInboxState _state(List<InboxCard> cards) => OwnerInboxState(cards: cards);

/// Buttons on cards; the "Done" choice at the top is not one of them.
Finder _button(String label) => find.widgetWithText(OwnerButton, label);

Finder _card(String key) => find.byKey(ValueKey(key));

Finder _in(String key, String label) =>
    find.descendant(of: _card(key), matching: _button(label));

/// The "Done" choice at the top.
Future<void> _openDone(WidgetTester tester) async {
  tester.state<ScrollableState>(find.byType(Scrollable)).position.jumpTo(0);
  await tester.pump();
  await tester.tap(
    find.descendant(
      of: find.byType(OwnerChoices<bool>),
      matching: find.text(L10n.current.owDone),
    ),
  );
  await tester.pump();
  await tester.pump(const Duration(milliseconds: 100));
}

class _SosApi extends SosDispatchApi {
  _SosApi() : super(Dio());

  @override
  Future<List<SosEvent>> events({required bool open}) async => const [];
}

void main() {
  setUpAll(loadAppFont);
  setUp(() async {
    FlutterSecureStorage.setMockInitialValues({});
    await Hive.box<dynamic>('prefs').clear();
  });

  group('fits', () {
    final engine = [for (var i = 1; i <= 7; i++) _engine(i)];
    final state = OwnerInboxState(
      cards: _all,
      more: true,
      failed: const {InboxSource.service, InboxSource.papers},
    );

    for (final phone in phoneCases) {
      testWidgets('To do on $phone', (tester) async {
        await pumpPhone(
          tester,
          const OwnerAlertsScreen(),
          phone: phone,
          overrides: _overrides(inbox: FakeInbox(state), engine: engine),
        );
        await expectFits(tester);
      });

      testWidgets('one vehicle, and Done, on $phone', (tester) async {
        await pumpPhone(
          tester,
          const OwnerAlertsScreen(vehicleId: 1, type: 'overspeed'),
          phone: phone,
          overrides: _overrides(
            inbox: FakeInbox(_state(_all)),
            done: (_) => _all,
          ),
        );
        await expectFits(tester);
        await _openDone(tester);
        await expectFits(tester);
      });

      testWidgets('empty and all companies on $phone', (tester) async {
        await pumpPhone(
          tester,
          const OwnerAlertsScreen(type: 'power_cut'),
          phone: phone,
          overrides: _overrides(inbox: FakeInbox(_state(const []))),
        );
        await expectFits(tester);
        await tester.pumpWidget(const SizedBox());
        await pumpPhone(
          tester,
          const OwnerAlertsScreen(),
          phone: phone,
          overrides: _overrides(
            inbox: FakeInbox(const OwnerInboxState(needsCompany: true)),
          ),
        );
        await expectFits(tester);
      });
    }

    testWidgets('dark mode', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: phoneCases[1],
        brightness: Brightness.dark,
        overrides: _overrides(inbox: FakeInbox(state), engine: engine),
      );
      await expectFits(tester);
    });
  });

  group('To do', () {
    testWidgets('one card for each counted thing, in the same order',
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(inbox: FakeInbox(_state(_all))),
      );
      final shown = tester
          .widgetList<InboxCardView>(find.byType(InboxCardView))
          .map((w) => w.card.key);
      expect(shown, _all.map((c) => c.key));
      expect(find.text('Also today'), findsNothing);
    });

    testWidgets('loading shows grey cards, not "Nothing to do"',
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(
          inbox: FakeInbox(const OwnerInboxState(loading: true)),
        ),
      );
      expect(find.byType(OwnerSkeleton), findsOneWidget);
      expect(find.text('Nothing to do'), findsNothing);
    });

    testWidgets('nothing waiting', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(inbox: FakeInbox(_state(const []))),
      );
      expect(find.text('Nothing to do'), findsOneWidget);
      expect(find.text('Show all'), findsNothing);
    });

    testWidgets('a failed check is named and never reads as "Nothing to do"',
        (tester) async {
      final inbox = FakeInbox(
        const OwnerInboxState(failed: {InboxSource.sos, InboxSource.service}),
      );
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(inbox: inbox),
      );
      expect(find.text('Could not check: SOS, service'), findsOneWidget);
      expect(find.text('Nothing to do'), findsNothing);
      await tester.tap(find.text('Try again'));
      await tester.pump();
      expect(inbox.refreshes, 1);
    });

    testWidgets('a failed check keeps the last known cards', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(
            OwnerInboxState(cards: [_power], failed: const {InboxSource.sos}),
          ),
        ),
      );
      expect(find.text('Could not check: SOS'), findsOneWidget);
      expect(_card('power:1'), findsOneWidget);
    });

    testWidgets('says so when there are more alerts than it reads',
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(OwnerInboxState(cards: [_speed], more: true)),
        ),
      );
      expect(find.text('There are more alerts than these'), findsOneWidget);
    });

    testWidgets('pull to refresh checks again', (tester) async {
      final inbox = FakeInbox(_state([_power]));
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(inbox: inbox),
      );
      await tester.fling(find.text('Alerts'), const Offset(0, 400), 1000);
      await tester.pumpAndSettle();
      expect(inbox.refreshes, 1);
    });

    testWidgets('all companies: asks for one, then opens the list of them',
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: [
          ..._overrides(
            inbox: FakeInbox(const OwnerInboxState(needsCompany: true)),
            session: ownerSession(roles: const [FleetRole.superAdmin]),
          ),
          adminCompaniesProvider.overrideWith(
            (ref) async => const [
              AdminCompanyOption(
                id: 5,
                name: 'Sample Transport',
                isActive: true,
                activeVehicleCount: 3,
              ),
            ],
          ),
        ],
      );
      expect(
        find.text('Choose a company to see what needs you'),
        findsOneWidget,
      );
      expect(find.text('Nothing to do'), findsNothing);
      expect(find.text('All SOS calls'), findsNothing);
      await tester.tap(find.text('Choose'));
      await tester.pumpAndSettle();
      expect(find.text('Sample Transport'), findsOneWidget);
    });
  });

  group('buttons', () {
    /// Buttons of a card and where they lead.
    final routes = <(InboxCard, String, String)>[
      (_power, 'See vehicle', '/fleet/vehicles/1'),
      (_silent, 'See vehicle', '/fleet/vehicles/3'),
      (_silentMany, 'See list', '/fleet?status=offline'),
      (_service, 'See service', '/fleet/maintenance'),
      (_papers, 'See papers', '/documents'),
      (_theft, 'Open security', '/guardian-ai'),
      (_sos(), 'See vehicle', '/fleet/vehicles/1'),
      (_sos(phone: null), 'See vehicle', '/fleet/vehicles/1'),
    ];
    for (final (card, label, route) in routes) {
      testWidgets('${card.kind.name}: $label opens $route', (tester) async {
        final opened = await pumpPhone(
          tester,
          const OwnerAlertsScreen(),
          phone: _tall,
          overrides: _overrides(inbox: FakeInbox(_state([card]))),
        );
        await tester.tap(_button(label));
        await tester.pumpAndSettle();
        expect(opened, [route]);
      });
    }

    testWidgets('comes back to the list', (tester) async {
      final inbox = FakeInbox(_state([_papers]));
      final router = GoRouter(
        routes: [
          GoRoute(path: '/', builder: (_, __) => const OwnerAlertsScreen()),
          GoRoute(
            path: '/documents',
            builder: (context, _) => TextButton(
              onPressed: () => context.pop(),
              child: const Text('BACK'),
            ),
          ),
        ],
      );
      addTearDown(router.dispose);
      await tester.pumpWidget(
        ProviderScope(
          overrides: _overrides(inbox: inbox),
          child: MaterialApp.router(
            supportedLocales: AppLocalizations.supportedLocales,
            localizationsDelegates: AppLocalizations.localizationsDelegates,
            routerConfig: router,
          ),
        ),
      );
      await tester.pumpAndSettle();
      await tester.tap(_button('See papers'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('BACK'));
      await tester.pumpAndSettle();
      expect(find.text('Alerts'), findsOneWidget);
    });

    testWidgets('a card with several alerts asks which one', (tester) async {
      final rows = [
        alertRow(12, 'speed_exceeded', speed: 128, at: _ago(5)),
        alertRow(11, 'speed_exceeded', speed: 117, at: _ago(50)),
      ];
      final card = buildInbox(InboxRows(alerts: rows)).single;
      final opened = await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: phoneCases[1],
        overrides: _overrides(inbox: FakeInbox(_state([card]))),
      );
      await tester.tap(find.textContaining('Too fast'));
      await tester.pumpAndSettle();
      expect(find.byType(OwnerRow), findsNWidgets(4)); // two links below
      expect(layoutProblems(tester), isEmpty);
      await tester.tap(find.textContaining('117'));
      await tester.pumpAndSettle();
      expect(opened, ['/alerts/11']);
    });

    testWidgets('SOS: red Call button rings the driver', (tester) async {
      final calls = <String>[];
      const channel = MethodChannel('plugins.flutter.io/url_launcher');
      final messenger =
          TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
      messenger.setMockMethodCallHandler(channel, (call) async {
        calls.add('${(call.arguments as Map)['url']}');
        return true;
      });
      addTearDown(() => messenger.setMockMethodCallHandler(channel, null));
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(inbox: FakeInbox(_state([_sos()]))),
      );
      final call = _button('Call $_longDriver');
      expect(tester.widget<OwnerButton>(call).kind, OwnerButtonKind.danger);
      expect(_button('See on map'), findsNothing);
      await tester.tap(call);
      await tester.pump();
      expect(calls, ['tel:03000000000']);
    });

    testWidgets('SOS without a vehicle shows where the phone was',
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state([_sos(vehicles: {}, lat: 31.5, lng: 74.3)])),
        ),
      );
      expect(_button('See on map'), findsOneWidget);
      expect(_button('See vehicle'), findsNothing);
    });

    testWidgets('the body opens the alert only when the card is one alert',
        (tester) async {
      final opened = await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(inbox: FakeInbox(_state([_speed, _braking]))),
      );
      await tester
          .tap(find.text('Too fast: 128\u00a0km/\u2060h, 3\u00a0times'));
      await tester.pumpAndSettle();
      expect(opened, isEmpty);
      await tester.tap(find.text('Hard braking'));
      await tester.pumpAndSettle();
      expect(opened, ['/alerts/21']);
    });

    testWidgets('links at the end follow the permissions', (tester) async {
      Future<List<String>> pump(List<String> permissions) async {
        await tester.pumpWidget(const SizedBox());
        return pumpPhone(
          tester,
          const OwnerAlertsScreen(),
          phone: _tall,
          overrides: _overrides(
            inbox: FakeInbox(_state(const [])),
            session: ownerSession(permissions: permissions),
          ),
        );
      }

      var opened = await pump(ownerPermissions);
      await tester.tap(find.text('Driving events'));
      await tester.pumpAndSettle();
      expect(opened, ['/alerts/anomalies']);
      opened = await pump(const [FleetPermissions.gpsAlertView]);
      expect(find.text('Driving events'), findsNothing);
      await tester.tap(find.text('All SOS calls'));
      await tester.pumpAndSettle();
      expect(opened, ['/alerts/sos']);
      await pump(const [FleetPermissions.gpsView]);
      expect(find.text('All SOS calls'), findsNothing);
      expect(find.text('Driving events'), findsNothing);
    });
  });

  group('Done button', () {
    testWidgets('asks first for an SOS and a power cut', (tester) async {
      final sos = _sos();
      final inbox = FakeInbox(_state([sos, _power]));
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: const PhoneCase('mid', Size(400, 900), 1, Locale('en')),
        overrides: _overrides(inbox: inbox),
      );
      await tester.tap(_in(sos.key, 'Done'));
      await tester.pumpAndSettle();
      expect(find.text('Is this SOS over?'), findsOneWidget);
      await tester.tap(find.text('Not yet'));
      await tester.pumpAndSettle();
      expect(inbox.resolvedKeys, isEmpty);
      expect(_card(sos.key), findsOneWidget);

      await tester.tap(_in(_power.key, 'Done'));
      await tester.pumpAndSettle();
      expect(find.text('Is this sorted out?'), findsOneWidget);
      await tester.tap(find.text('Yes, done'));
      await tester.pumpAndSettle();
      expect(inbox.resolvedKeys, [_power.key]);
      expect(inbox.acknowledgedKeys, isEmpty);
      expect(_card(_power.key), findsNothing);
    });

    testWidgets('a failed save keeps the card and says so', (tester) async {
      final inbox = FakeInbox(_state([_power]), resolves: false);
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(inbox: inbox),
      );
      await tester.tap(_in(_power.key, 'Done'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Yes, done'));
      await tester.pumpAndSettle();
      expect(find.text('Could not save. Try again.'), findsOneWidget);
      expect(_in(_power.key, 'Done'), findsOneWidget);
      expect(tester.widget<OwnerButton>(_in(_power.key, 'Done')).busy, isFalse);
    });

    testWidgets('is busy while it saves', (tester) async {
      final inbox = _SlowInbox(_state([_power]));
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(inbox: inbox),
      );
      await tester.tap(_in(_power.key, 'Done'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Yes, done'));
      await tester.pump();
      await tester.pump(const Duration(seconds: 1));
      expect(tester.widget<OwnerButton>(_in(_power.key, 'Done')).busy, isTrue);
      // The screen may be gone when the answer comes.
      await tester.pumpWidget(const SizedBox());
      inbox.answer.complete(false);
      await tester.pump();
      expect(tester.takeException(), isNull);
    });

    testWidgets('is missing without the permission', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state(_all), canClose: false),
        ),
      );
      expect(_button('Done'), findsNothing);
    });

    testWidgets('is missing on cards that close by themselves', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state([_silent, _service, _papers, _theft])),
        ),
      );
      expect(_button('Done'), findsNothing);
      expect(
        find.text('Closes by itself when the signal returns'),
        findsOneWidget,
      );
    });
  });

  group('Undo, with the real list', () {
    late FakeAlertsApi api;

    Future<void> pump(WidgetTester tester) => pumpPhone(
          tester,
          const OwnerAlertsScreen(),
          phone: _tall,
          overrides: [
            ..._overrides(
              session: ownerSession(
                permissions: const [
                  FleetPermissions.gpsView,
                  FleetPermissions.gpsAlertView,
                  FleetPermissions.gpsAlertAcknowledge,
                ],
              ),
            ),
            gpsAlertsApiProvider.overrideWithValue(api),
            sosDispatchApiProvider.overrideWithValue(_SosApi()),
          ],
        );

    setUp(() {
      final day = DateTime.now();
      api = FakeAlertsApi([
        for (var v = 1; v <= 3; v++)
          alertRow(v, 'harsh_braking', vehicle: v, at: day),
      ]);
    });

    Finder cards() => find.byType(InboxCardView);

    /// "Done" on the first card.
    Future<void> done(WidgetTester tester) async {
      await tester.tap(_button('Done').first);
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 400));
    }

    testWidgets('speed and braking need no question; saved after 5 seconds',
        (tester) async {
      await pump(tester);
      expect(cards(), findsNWidgets(3));
      await done(tester);
      expect(find.text('Marked as done'), findsOneWidget);
      expect(cards(), findsNWidgets(2));
      expect(api.acknowledged, isEmpty);
      await tester.pump(const Duration(seconds: 6));
      await tester.pumpAndSettle();
      expect(api.acknowledged, hasLength(1));
      expect(find.text('Marked as done'), findsNothing);
    });

    testWidgets('Undo brings the card back and saves nothing', (tester) async {
      await pump(tester);
      await done(tester);
      await tester.tap(find.text('Undo'));
      await tester.pumpAndSettle(const Duration(seconds: 6));
      expect(cards(), findsNWidgets(3));
      expect(api.acknowledged, isEmpty);
    });

    testWidgets('several in a row: Undo is for the last one, the others save',
        (tester) async {
      await pump(tester);
      await done(tester);
      await done(tester);
      final last = tester.widget<InboxCardView>(cards()).card.key;
      await done(tester);
      expect(cards(), findsNothing);
      await tester.tap(find.text('Undo'));
      await tester.pump();
      expect(tester.widget<InboxCardView>(cards()).card.key, last);
      await tester.pump(const Duration(seconds: 6));
      expect(api.acknowledged, hasLength(2));
      expect(cards(), findsOneWidget);
    });

    testWidgets('a failed save brings the card back and says so',
        (tester) async {
      await pump(tester);
      await done(tester);
      api.fail = true;
      await tester.pump(const Duration(seconds: 6));
      await tester.pumpAndSettle();
      expect(find.text('Could not save. Try again.'), findsOneWidget);
      expect(cards(), findsNWidgets(3));
    });

    testWidgets('leaving the screen neither loses it nor breaks',
        (tester) async {
      await pump(tester);
      await done(tester);
      unawaited(tester.element(cards().first).push('/elsewhere'));
      await tester.pumpAndSettle();
      await tester.pump(const Duration(seconds: 6));
      expect(tester.takeException(), isNull);
      expect(api.acknowledged, hasLength(1));
    });
  });

  group('filter', () {
    testWidgets('one vehicle, until "Show all"', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(vehicleId: 2),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state(_all)),
          engine: [_engine(1), _engine(2)],
        ),
      );
      await tester.pump();
      expect(find.text('Showing only TST-2'), findsOneWidget);
      expect(
        tester
            .widgetList<InboxCardView>(find.byType(InboxCardView))
            .map((w) => w.card.key),
        ['brake:2', 'engine:2'],
      );
      await tester.tap(find.text('Show all'));
      await tester.pump();
      expect(find.text('Showing only TST-2'), findsNothing);
      expect(find.byType(InboxCardView), findsNWidgets(_all.length + 2));
    });

    const types = {
      'sos': ['sos:v1', 'sos:e9'],
      'power_cut': ['theft:4', 'power:1'],
      'tow': ['theft:4'],
      'low_battery': ['battery:1'],
      'gps_offline': ['nosignal:3'],
      'overspeed': ['speed:1'],
    };
    for (final MapEntry(key: type, value: keys) in types.entries) {
      testWidgets('type $type', (tester) async {
        await pumpPhone(
          tester,
          OwnerAlertsScreen(type: type),
          phone: _tall,
          overrides: _overrides(
            inbox: FakeInbox(_state(_all)),
            engine: [_engine(1)],
          ),
        );
        expect(
          tester
              .widgetList<InboxCardView>(find.byType(InboxCardView))
              .map((w) => w.card.key),
          keys,
        );
        expect(find.textContaining('Showing only'), findsOneWidget);
      });
    }

    testWidgets('a type owners never get finds nothing, with a way out',
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(type: 'something_else'),
        phone: _tall,
        overrides: _overrides(inbox: FakeInbox(_state(_all))),
      );
      expect(find.text('Showing only some alerts'), findsOneWidget);
      expect(find.text('Nothing to do'), findsOneWidget);
      expect(find.text('Nothing needs you now'), findsNothing);
      await tester.tap(find.text('Show all'));
      await tester.pump();
      expect(find.byType(InboxCardView), findsNWidgets(_all.length));
    });

    testWidgets('empty after a failed check does not say "Nothing to do"',
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(type: 'sos'),
        overrides: _overrides(
          inbox: FakeInbox(
            OwnerInboxState(cards: [_power], failed: const {InboxSource.sos}),
          ),
        ),
      );
      expect(find.text('Nothing to do'), findsNothing);
      expect(find.text('Show all'), findsOneWidget);
    });

    testWidgets('a new link replaces the old filter', (tester) async {
      final link = ValueNotifier<int?>(2);
      addTearDown(link.dispose);
      await pumpPhone(
        tester,
        ValueListenableBuilder(
          valueListenable: link,
          builder: (_, id, __) => OwnerAlertsScreen(vehicleId: id),
        ),
        phone: _tall,
        overrides: _overrides(inbox: FakeInbox(_state(_all))),
      );
      await tester.tap(find.text('Show all'));
      await tester.pump();
      link.value = 3;
      await tester.pump();
      expect(find.byType(InboxCardView), findsOneWidget);
      expect(_card('nosignal:3'), findsOneWidget);
      link.value = null;
      await tester.pump();
      expect(find.byType(InboxCardView), findsNWidgets(_all.length));
    });
  });

  group('engine today', () {
    testWidgets('five at first, below the counted cards, times on tap',
        (tester) async {
      final opened = await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state([_power])),
          engine: [for (var i = 1; i <= 7; i++) _engine(i)],
        ),
      );
      expect(find.text('Engine on and off, 14\u00a0times'), findsNWidgets(5));
      expect(
        tester.getTopLeft(find.text('Also today')).dy,
        greaterThan(tester.getBottomLeft(_card('power:1')).dy),
      );
      // Only the power cut can be closed.
      expect(_button('Done'), findsOneWidget);
      await tester.tap(find.text('Show all'));
      await tester.pump();
      expect(find.text('Engine on and off, 14\u00a0times'), findsNWidgets(7));
      await tester.tap(_in('engine:2', 'See times'));
      await tester.pumpAndSettle();
      expect(opened, ['/fleet/vehicles/2/history?preset=today']);
    });

    testWidgets('stays quiet when it fails, and does not count',
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(
          inbox: FakeInbox(_state(const [])),
          engineFails: true,
        ),
      );
      expect(find.text('Also today'), findsNothing);
      expect(find.text('Nothing to do'), findsOneWidget);
    });

    testWidgets('no times without the GPS permission', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state(const [])),
          engine: [_engine(1)],
          session: ownerSession(
            permissions: const [FleetPermissions.gpsAlertView],
          ),
        ),
      );
      expect(find.text('Engine on and off, 14\u00a0times'), findsOneWidget);
      expect(_button('See times'), findsNothing);
    });
  });

  group('Done', () {
    testWidgets('lists what was dealt with, without buttons', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state([_power])),
          engine: [_engine(1)],
          done: (_) => [_speed, _sos()],
        ),
      );
      await _openDone(tester);
      expect(find.byType(InboxCardView), findsNWidgets(2));
      expect(find.textContaining('2\u00a0hours ago'), findsOneWidget);
      expect(find.byType(OwnerButton), findsNothing);
      expect(find.text('Also today'), findsNothing);
    });

    testWidgets('empty', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(inbox: FakeInbox(_state([_power]))),
      );
      await _openDone(tester);
      expect(find.text('Nothing here yet'), findsOneWidget);
    });

    testWidgets('loading, then failed, then there', (tester) async {
      var gate = Completer<List<InboxCard>>();
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(
          inbox: FakeInbox(_state(const [])),
          done: (_) => gate.future,
        ),
      );
      await _openDone(tester);
      expect(find.byType(OwnerSkeleton), findsOneWidget);
      gate.completeError('down');
      await tester.pump();
      await tester.pump();
      expect(find.text('Could not load'), findsOneWidget);
      expect(find.text('Nothing here yet'), findsNothing);
      gate = Completer()..complete([_speed]);
      await tester.tap(find.text('Try again'));
      await tester.pump();
      await tester.pump();
      expect(find.byType(InboxCardView), findsOneWidget);
      expect(find.text('Could not load'), findsNothing);
    });

    testWidgets('pull to refresh; a failed one keeps the old list',
        (tester) async {
      var loads = 0;
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        overrides: _overrides(
          inbox: FakeInbox(_state(const [])),
          done: (_) async => ++loads == 1 ? [_speed] : throw 'down',
        ),
      );
      await _openDone(tester);
      await tester.fling(find.text('Alerts'), const Offset(0, 400), 1000);
      await tester.pumpAndSettle();
      expect(loads, 2);
      expect(find.text('Could not load'), findsOneWidget);
      expect(find.byType(InboxCardView), findsOneWidget);
    });

    testWidgets('the vehicle filter counts here too', (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(vehicleId: 2),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state(_all)),
          done: (_) => [_speed],
        ),
      );
      await _openDone(tester);
      expect(find.text('Nothing here yet'), findsOneWidget);
      await tester.tap(find.text('Show all'));
      await tester.pump();
      expect(find.byType(InboxCardView), findsOneWidget);
    });

    testWidgets("another company's list never stays, not even after a failure",
        (tester) async {
      await pumpPhone(
        tester,
        const OwnerAlertsScreen(),
        phone: _tall,
        overrides: _overrides(
          inbox: FakeInbox(_state(const [])),
          session: ownerSession(roles: const [FleetRole.superAdmin]),
          done: (ref) async => ref.watch(platformCompanyFilterProvider) == null
              ? [_speed]
              : throw 'down',
        ),
      );
      await _openDone(tester);
      expect(find.byType(InboxCardView), findsOneWidget);
      final box = ProviderScope.containerOf(
        tester.element(find.byType(OwnerAlertsScreen)),
      );
      await tester.runAsync(
        () => box.read(platformCompanyFilterProvider.notifier).select(8),
      );
      await tester.pump();
      expect(find.byType(InboxCardView), findsNothing);
      await tester.pump();
      expect(find.byType(InboxCardView), findsNothing);
      expect(find.text('Could not load'), findsOneWidget);
    });
  });
}

/// Resolving waits for [answer].
class _SlowInbox extends FakeInbox {
  _SlowInbox(super.initial);

  final answer = Completer<bool>();

  @override
  Future<bool> resolve(InboxCard card) => answer.future;
}

extension on Element {
  Future<void> push(String route) => GoRouter.of(this).push<void>(route);
}
