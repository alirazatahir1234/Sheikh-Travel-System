import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/features/ai/presentation/widgets/ai_assistant_fab.dart';
import 'package:sheikh_go_driver/features/alerts/domain/gps_alert_models.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/platform_company_filter.dart';
import 'package:sheikh_go_driver/features/gps_operator/data/geofence_api.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/geofence_models.dart';
import 'package:sheikh_go_driver/features/gps_operator/presentation/geofence_editor_screen.dart';
import 'package:sheikh_go_driver/features/gps_operator/presentation/geofence_operator_screen.dart';
import 'package:sheikh_go_driver/features/gps_operator/presentation/zone_details_screen.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';

GpsGeofenceItem _circle(
  int id,
  String name, {
  double lat = 31.5,
  double lng = 74.3,
  bool enter = true,
  bool exit = true,
  bool on = true,
  String? category = 'General',
  String? description,
  int vehicles = 1,
}) =>
    GpsGeofenceItem(
      id: id,
      name: name,
      areaType: 'circle',
      centerLat: lat,
      centerLng: lng,
      radiusMeters: 500,
      alertOnEnter: enter,
      alertOnExit: exit,
      isActive: on,
      category: category,
      description: description,
      assignedVehicleCount: vehicles,
    );

const _yard = GpsGeofenceItem(
  id: 2,
  name: 'Main yard',
  areaType: 'polygon',
  centerLat: 31.4,
  centerLng: 74.2,
  radiusMeters: 0,
  geoJson:
      '{"type":"Polygon","coordinates":[[[74.19,31.39],[74.21,31.39],[74.21,31.41],[74.19,31.39]]]}',
  alertOnEnter: true,
);

const _ringRoad = GpsGeofenceItem(
  id: 4,
  name: 'Ring road',
  areaType: 'corridor',
  centerLat: 0,
  centerLng: 0,
  radiusMeters: 0,
  corridorWidthMeters: 400,
  geoJson: '{"type":"LineString","coordinates":[[74.30,31.50],[74.40,31.50]]}',
  appliesToAll: true,
);

GeofenceVehicleState _state(
  int zone,
  int vehicle, {
  bool inside = true,
  Duration since = const Duration(minutes: 25),
  Duration? seen = const Duration(minutes: 1),
}) {
  final now = DateTime.now().toUtc();
  return GeofenceVehicleState(
    geofenceId: zone,
    vehicleId: vehicle,
    isInside: inside,
    vehicleName: 'Van $vehicle',
    registrationNumber: 'ABC-10$vehicle',
    sinceUtc: now.subtract(since + const Duration(seconds: 5)),
    lastPositionUtc: seen == null ? null : now.subtract(seen),
  );
}

GpsAlertEvent _event(int id, int vehicle, String type, Duration ago) =>
    GpsAlertEvent(
      id: id,
      vehicleId: vehicle,
      vehicleName: 'Van $vehicle',
      eventType: type,
      latitude: 0,
      longitude: 0,
      speed: 0,
      message: '',
      timestamp: DateTime.now().toUtc().subtract(ago),
      isAcknowledged: false,
      severity: 'medium',
      status: 'active',
    );

class _Zones extends GeofenceApi {
  _Zones({List<GpsGeofenceItem>? zones, List<GeofenceVehicleState>? states})
      : zones = zones ??
            [
              _circle(1, 'City Hospital'),
              _yard,
              _circle(3, 'Old office', lat: 31.6, lng: 74.4, on: false),
            ],
        vehicleStates = states ??
            [
              _state(1, 1),
              _state(1, 2),
              _state(1, 3, inside: false),
              // The same vehicle can be in two zones.
              _state(2, 2),
              // Left over from before the zone was turned off.
              _state(3, 3),
            ],
        super(Dio());

  List<GpsGeofenceItem> zones;
  List<GeofenceVehicleState> vehicleStates;
  List<GeofenceAssignment> members = const [];
  List<GpsAlertEvent> crossings = const [];
  Object? listError;
  Object? statesError;
  final updated = <int>[];

  @override
  Future<List<GpsGeofenceItem>> list({
    String? search,
    String? areaType,
    bool? isActive,
    int? vehicleId,
  }) async {
    if (listError case final e?) throw e;
    return zones;
  }

  @override
  Future<List<GeofenceVehicleState>> states({
    int? geofenceId,
    int? vehicleId,
  }) async {
    if (statesError case final e?) throw e;
    return [
      for (final s in vehicleStates)
        if (geofenceId == null || s.geofenceId == geofenceId) s,
    ];
  }

  @override
  Future<List<GeofenceAssignment>> assignments(int geofenceId) async => members;

  @override
  Future<List<GpsAlertEvent>> events(int geofenceId) async => crossings;

  @override
  Future<void> update(int id, GeofenceDraft draft) async {
    updated.add(id);
    zones = [
      for (final z in zones)
        z.id == id ? _circle(id, draft.name, exit: draft.alertOnExit) : z,
    ];
  }

  @override
  Future<void> delete(int id) async =>
      zones = zones.where((z) => z.id != id).toList();
}

class _Fleet extends FleetHubNotifier {
  @override
  Future<FleetHubState> build() async => FleetHubState(locations: [
        for (var i = 1; i <= 5; i++)
          FleetVehicleLocation(
            vehicleId: i,
            vehicleName: 'Van $i',
            registrationNumber: 'ABC-10$i',
            status: FleetTrackStatus.parked,
            latitude: 31.5,
            longitude: 74.3 + i * 0.0005,
          ),
      ]);
}

FleetSession _session({bool manage = true, bool platform = false}) => FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: 7,
      tenantId: 1,
      displayName: 'Test',
      roles: const ['Admin'],
      permissions: [
        FleetPermissions.gpsView,
        if (manage) FleetPermissions.gpsGeofenceManage,
        if (platform) FleetPermissions.platformTenantsDataRead,
      ],
      authMode: AuthMode.staff,
    );

void main() {
  setUp(() {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(
            SystemChannels.platform_views, (_) async => 1);
  });

  late _Zones api;
  late ProviderContainer container;

  Future<void> open(
    WidgetTester tester, {
    _Zones? zones,
    bool manage = true,
    bool platform = false,
    Size size = const Size(390, 844),
    Locale locale = const Locale('en'),
    double textScale = 1,
    ThemeData? theme,
  }) async {
    tester.view
      ..physicalSize = size
      ..devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    api = zones ?? _Zones();
    container = ProviderContainer(overrides: [
      geofenceApiProvider.overrideWithValue(api),
      fleetHubProvider.overrideWith(_Fleet.new),
      fleetSessionProvider
          .overrideWithValue(_session(manage: manage, platform: platform)),
      platformCompanyFilterProvider
          .overrideWith((ref) => PlatformCompanyFilterNotifier(ref, null)),
    ]);
    addTearDown(container.dispose);
    await tester.pumpWidget(UncontrolledProviderScope(
      container: container,
      child: MaterialApp(
        theme: theme ?? AppTheme.light,
        locale: locale,
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        builder: (context, child) => MediaQuery.withClampedTextScaling(
          minScaleFactor: textScale,
          maxScaleFactor: textScale,
          child: child!,
        ),
        home: Builder(
          builder: (context) => TextButton(
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(builder: (_) => const GeofenceOperatorScreen()),
            ),
            child: const Text('menu'),
          ),
        ),
      ),
    ));
    await tester.tap(find.text('menu'));
    await tester.pumpAndSettle();
  }

  Future<void> tap(WidgetTester tester, String text) async {
    await tester.ensureVisible(find.text(text));
    await tester.tap(find.text(text));
    await tester.pumpAndSettle();
  }

  GoogleMap map(WidgetTester tester) =>
      tester.widget<GoogleMap>(find.byType(GoogleMap));

  group('list', () {
    testWidgets('each zone with its alerts and how many are inside',
        (tester) async {
      await open(tester);
      expect(find.text('My zones'), findsOneWidget);
      // ABC-102 is in two zones and counts once; the zone that is off does not.
      expect(find.text('3 zones, 2 vehicles inside now'), findsOneWidget);
      expect(find.text('Alerts: in and out'), findsOneWidget);
      expect(find.text('Alerts: in only'), findsOneWidget);
      expect(find.text('Turned off'), findsOneWidget);
      expect(find.text('2'), findsOneWidget);
      expect(find.text('1'), findsOneWidget);
      expect(find.text('–'), findsOneWidget);
      expect(find.text('off'), findsOneWidget);
    });

    testWidgets('one box finds a zone by name or by a vehicle inside it',
        (tester) async {
      await open(tester);
      Future<void> search(String text) async {
        await tester.enterText(find.byType(TextField), text);
        await tester.pump();
      }

      await search('yard');
      expect(find.text('Main yard'), findsOneWidget);
      expect(find.text('City Hospital'), findsNothing);
      await search('abc-101');
      expect(find.text('City Hospital'), findsOneWidget);
      expect(find.text('Main yard'), findsNothing);
      // Outside zone 1, and only an old state in the zone that is off.
      await search('abc-103');
      expect(find.textContaining('Nothing found'), findsOneWidget);
      await tester.tap(find.byTooltip('Clear'));
      await tester.pump();
      expect(find.text('City Hospital'), findsOneWidget);
      expect(find.text('Main yard'), findsOneWidget);
    });

    testWidgets('looking is allowed without the right to change',
        (tester) async {
      await open(tester, manage: false);
      expect(find.text('Add a zone'), findsNothing);
      await tap(tester, 'City Hospital');
      expect(find.byType(ZoneDetailsScreen), findsOneWidget);
      expect(find.text('Change'), findsNothing);
    });

    testWidgets('no zones: says what a zone is for', (tester) async {
      await open(tester, zones: _Zones(zones: [], states: []));
      expect(find.text('No zones yet'), findsOneWidget);
      expect(find.text('Map'), findsNothing);
      await tap(tester, 'Add your first zone');
      expect(find.byType(GeofenceEditorScreen), findsOneWidget);
    });

    testWidgets('no zones and no right to add one', (tester) async {
      await open(tester, zones: _Zones(zones: [], states: []), manage: false);
      expect(find.text('Add your first zone'), findsNothing);
      expect(find.textContaining('Ask your admin'), findsOneWidget);
    });

    testWidgets('all companies: a company must be picked before adding',
        (tester) async {
      await open(tester, platform: true);
      expect(find.text('Add a zone'), findsNothing);
      await tap(tester, 'Pick a company first');
      expect(find.byType(GeofenceEditorScreen), findsNothing);
      container.read(platformCompanyFilterProvider.notifier).state = 7;
      await tester.pump();
      expect(find.text('Add a zone'), findsOneWidget);
    });

    testWidgets('the add-on is not enabled', (tester) async {
      await open(
        tester,
        zones: _Zones()
          ..listError = const GeofencingDisabledException('Not in your plan.'),
      );
      expect(find.text('Not in your plan.'), findsOneWidget);
      expect(find.text('Add a zone'), findsNothing);
      api.listError = null;
      await tap(tester, 'Check again');
      expect(find.text('City Hospital'), findsOneWidget);
    });

    testWidgets(
        'a failed start can be tried again; a failed refresh keeps '
        'the zones', (tester) async {
      await open(tester, zones: _Zones()..listError = Exception('No network'));
      expect(find.text('No network'), findsOneWidget);
      api.listError = null;
      await tap(tester, 'Try again');
      expect(find.text('City Hospital'), findsOneWidget);

      api.listError = Exception('No network');
      await tester.fling(
          find.text('City Hospital'), const Offset(0, 400), 1000);
      await tester.pumpAndSettle();
      expect(find.text('No network'), findsOneWidget);
      expect(find.text('City Hospital'), findsOneWidget);
    });

    testWidgets('without counts the zones still show', (tester) async {
      await open(tester, zones: _Zones()..statesError = Exception('down'));
      expect(find.text('3 zones'), findsOneWidget);
      expect(find.text('–'), findsNWidgets(3));
      expect(find.text('City Hospital'), findsOneWidget);
    });

    testWidgets('the assistant button is away while this screen is open',
        (tester) async {
      await open(tester);
      expect(container.read(aiFabSuppressedProvider), isTrue);
      await tester.tap(find.byTooltip('Back'));
      await tester.pumpAndSettle();
      expect(find.text('menu'), findsOneWidget);
      expect(container.read(aiFabSuppressedProvider), isFalse);
    });
  });

  group('map', () {
    testWidgets('a name picks a zone, Open opens it, back is the list',
        (tester) async {
      await open(tester);
      await tap(tester, 'Map');
      expect(map(tester).circles, hasLength(2));
      expect(map(tester).polygons, hasLength(1));
      expect(find.text('2 vehicles inside now'), findsOneWidget);

      await tap(tester, 'Main yard');
      expect(find.text('1 vehicle inside now'), findsOneWidget);
      await tap(tester, 'Old office');
      expect(find.text('Turned off'), findsOneWidget);
      map(tester).circles.first.onTap!(); // the area itself
      await tester.pumpAndSettle();
      expect(find.text('2 vehicles inside now'), findsOneWidget);

      await tap(tester, 'Open');
      expect(
        tester
            .widget<ZoneDetailsScreen>(find.byType(ZoneDetailsScreen))
            .zone
            .name,
        'City Hospital',
      );
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.text('Open'), findsOneWidget);
      await tester.binding.handlePopRoute(); // Android's back button
      await tester.pumpAndSettle();
      expect(find.text('Add a zone'), findsOneWidget);
    });

    testWidgets('inside the app the phone\'s back button goes to the list',
        (tester) async {
      // Like the app: the screen replaces the menu, above the bottom bar.
      final router = GoRouter(
        initialLocation: '/more',
        routes: [
          ShellRoute(
            builder: (_, __, child) => Scaffold(body: child),
            routes: [
              GoRoute(path: '/more', builder: (_, __) => const Text('more')),
              GoRoute(
                path: '/gps/geofences',
                builder: (_, __) => const GeofenceOperatorScreen(),
              ),
            ],
          ),
        ],
      );
      addTearDown(router.dispose);
      // Newer Androids ask in advance whether the app wants the back button.
      bool? wantsBack;
      final messenger = tester.binding.defaultBinaryMessenger;
      messenger.setMockMethodCallHandler(SystemChannels.platform, (call) async {
        if (call.method == 'SystemNavigator.setFrameworkHandlesBack') {
          wantsBack = call.arguments as bool;
        }
        return null;
      });
      addTearDown(() =>
          messenger.setMockMethodCallHandler(SystemChannels.platform, null));
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pumpWidget(ProviderScope(
        overrides: [
          geofenceApiProvider.overrideWithValue(_Zones()),
          fleetHubProvider.overrideWith(_Fleet.new),
          fleetSessionProvider.overrideWithValue(_session(manage: true)),
        ],
        child: MaterialApp.router(
          theme: AppTheme.light,
          supportedLocales: AppLocalizations.supportedLocales,
          localizationsDelegates: AppLocalizations.localizationsDelegates,
          routerConfig: router,
        ),
      ));
      router.go('/gps/geofences');
      await tester.pumpAndSettle();
      expect(find.byTooltip('Back'), findsNothing);
      await tester.tap(find.byIcon(Icons.map_outlined));
      await tester.pumpAndSettle();
      expect(find.byType(GoogleMap), findsOneWidget);
      expect(wantsBack, isTrue);
      // From one zone to the map, and from the map to the list.
      await tester.tap(find.text('Open'));
      await tester.pumpAndSettle();
      expect(find.byType(ZoneDetailsScreen), findsOneWidget);
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.byType(ZoneDetailsScreen), findsNothing);
      expect(find.byType(GoogleMap), findsOneWidget);
      expect(wantsBack, isTrue);
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.byType(GoogleMap), findsNothing);
      expect(find.text('My zones'), findsOneWidget);
      expect(wantsBack, isFalse);
    });

    testWidgets('names stand above their zones and clear of the edges',
        (tester) async {
      await open(tester);
      await tap(tester, 'Map');
      for (final name in ['Main yard', 'Old office']) {
        final at = tester.getRect(find.text(name));
        expect(at.top, greaterThan(68));
        expect(at.left, greaterThan(0));
        expect(at.right, lessThan(390));
        expect(at.bottom, lessThan(844 - 120));
        expect(
          tester
              .renderObject<RenderParagraph>(find.text(name))
              .didExceedMaxLines,
          isFalse,
          reason: '$name is not cut short',
        );
      }
      // North is up, east is right.
      expect(tester.getCenter(find.text('Old office')).dy,
          lessThan(tester.getCenter(find.text('Main yard')).dy));
      expect(tester.getCenter(find.text('Old office')).dx,
          greaterThan(tester.getCenter(find.text('Main yard')).dx));
    });

    testWidgets('names never cover each other; zooming in shows the rest',
        (tester) async {
      await open(
        tester,
        zones: _Zones(zones: [
          _circle(1, 'North gate'),
          _circle(2, 'South gate', lat: 31.503),
          _circle(3, 'Airport', lat: 32.5, lng: 74.9),
        ], states: []),
      );
      await tap(tester, 'Map');
      expect(find.text('North gate'), findsNWidgets(2)); // name and card
      expect(find.text('South gate'), findsNothing);
      expect(find.text('Airport'), findsOneWidget);
      map(tester).onCameraMove!(
          const CameraPosition(target: LatLng(31.5, 74.3), zoom: 15.5));
      await tester.pump();
      expect(find.text('South gate'), findsOneWidget);
    });

    testWidgets('a corridor is a line, inside the first view', (tester) async {
      await open(tester, zones: _Zones(zones: const [_ringRoad], states: []));
      await tap(tester, 'Map');
      expect(map(tester).polylines, hasLength(2));
      expect(map(tester).polygons, isEmpty);
      expect(map(tester).circles, isEmpty);
      final start = map(tester).initialCameraPosition.target;
      expect(start.latitude, closeTo(31.5, 0.001));
      expect(start.longitude, closeTo(74.35, 0.001));
      map(tester).polylines.first.onTap!();
      await tap(tester, 'Open');
      expect(find.byType(ZoneDetailsScreen), findsOneWidget);
      expect(find.text('All vehicles'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    testWidgets('a zone whose shape cannot be read does not break the map',
        (tester) async {
      await open(
        tester,
        zones: _Zones(zones: const [
          GpsGeofenceItem(
            id: 9,
            name: 'Broken',
            areaType: 'polygon',
            centerLat: 0,
            centerLng: 0,
            radiusMeters: 0,
            geoJson: '{bad',
          ),
        ], states: []),
      );
      await tap(tester, 'Map');
      expect(map(tester).polygons, isEmpty);
      expect(find.text('Broken'), findsOneWidget); // on the card
      expect(tester.takeException(), isNull);
    });
  });

  group('one zone', () {
    testWidgets('who is inside, since when, and whose position is old',
        (tester) async {
      await open(
        tester,
        zones: _Zones(states: [
          _state(1, 3, inside: false, since: const Duration(hours: 2)),
          _state(1, 2, seen: const Duration(hours: 3)),
          _state(1, 1),
          _state(1, 4,
              inside: false, since: const Duration(days: 1), seen: null),
        ])
          ..members = const [
            GeofenceAssignment(
                id: 1, vehicleId: 5, registrationNumber: 'ABC-105'),
            GeofenceAssignment(id: 2, vehicleId: 1),
            GeofenceAssignment(id: 3, branchName: 'Lahore'),
          ],
      );
      await tap(tester, 'City Hospital');
      final numbers = tester
          .widgetList<Text>(find
              .byWidgetPredicate((w) => w is Text && w.style?.fontSize == 34))
          .map((t) => t.data);
      expect(numbers, ['2', '2']);

      expect(find.text('Inside for 25 min'), findsOneWidget);
      expect(find.text('Last seen 3 h ago'), findsOneWidget);
      double y(String text) => tester.getTopLeft(find.text(text)).dy;
      expect(y('ABC-101'), lessThan(y('ABC-102')));
      expect(y('ABC-102'), lessThan(y('ABC-103')));

      // Pulled up, the list has more room.
      final before = y('City Hospital');
      await tester.drag(find.text('ABC-101'), const Offset(0, -400));
      await tester.pumpAndSettle();
      expect(find.text('Outside for 2 h'), findsOneWidget);
      expect(find.text('No position yet'), findsNWidgets(2)); // 104 and 105
      expect(find.text('ABC-105'), findsOneWidget);
      expect(find.text('Lahore'), findsOneWidget);
      expect(find.text('Branch'), findsOneWidget);
      expect(y('City Hospital'), lessThan(before));
      expect(tester.takeException(), isNull);
    });

    testWidgets('a driver assignment is a driver, not a department',
        (tester) async {
      await open(
        tester,
        zones: _Zones(states: [])
          ..members = const [
            GeofenceAssignment(id: 1, driverId: 4, driverName: 'Driver One'),
          ],
      );
      await tap(tester, 'City Hospital');
      expect(find.text('Driver One'), findsOneWidget);
      expect(find.text('Driver'), findsOneWidget);
      expect(find.text('Department'), findsNothing);
    });

    testWidgets('a zone that watches nothing says so', (tester) async {
      await open(
        tester,
        zones: _Zones(zones: [_circle(1, 'Empty', vehicles: 0)], states: []),
      );
      await tap(tester, 'Empty');
      expect(find.textContaining('Not assigned to any'), findsOneWidget);
    });

    testWidgets('the vehicles stand on the map, dark when inside',
        (tester) async {
      await open(tester);
      await tap(tester, 'City Hospital');
      final handle = tester.ensureSemantics();
      expect(map(tester).circles, hasLength(1));
      Color dot(String plate) => ((tester
              .widget<DecoratedBox>(find.descendant(
                of: find.byWidgetPredicate(
                    (w) => w is Semantics && w.properties.label == plate),
                matching: find.byType(DecoratedBox),
              ))
              .decoration) as BoxDecoration)
          .color!;
      expect(dot('ABC-101'), AppColors.primary);
      expect(dot('ABC-103'), isNot(AppColors.primary));
      // Not watched by this zone.
      expect(
        find.byWidgetPredicate(
            (w) => w is Semantics && w.properties.label == 'ABC-104'),
        findsNothing,
      );
      handle.dispose();
    });

    testWidgets('in and out: newest first, by plate', (tester) async {
      await open(
        tester,
        zones: _Zones()
          ..crossings = [
            _event(2, 1, 'geofence_enter', const Duration(minutes: 25)),
            _event(1, 4, 'geofence_exit', const Duration(hours: 2)),
            _event(3, 77, 'geofence_exit', const Duration(hours: 3)),
          ],
      );
      await tap(tester, 'City Hospital');
      await tap(tester, 'In and out');
      expect(find.text('ABC-101 came in'), findsOneWidget);
      expect(find.text('25 min ago'), findsOneWidget);
      // Plate from the fleet; the server only names the vehicle.
      expect(find.text('ABC-104 went out'), findsOneWidget);
      expect(find.text('Van 77 went out'), findsOneWidget);
      expect(find.textContaining(RegExp(r'^\d+:\d\d [AP]M$')), findsWidgets);
    });

    testWidgets('nothing came in or went out, and why', (tester) async {
      await open(
        tester,
        zones: _Zones(zones: [
          _circle(1, 'Watched'),
          _circle(2, 'Quiet', enter: false, exit: false),
        ]),
      );
      await tap(tester, 'Watched');
      await tap(tester, 'In and out');
      expect(find.textContaining('in the last 7 days'), findsOneWidget);
      await tester.tap(find.byTooltip('Back'));
      await tester.pumpAndSettle();
      await tap(tester, 'Quiet');
      expect(find.text('No alerts'), findsOneWidget);
      await tap(tester, 'In and out');
      expect(find.textContaining('is not recorded'), findsOneWidget);
    });

    testWidgets('a zone that is off counts nobody', (tester) async {
      await open(tester);
      await tap(tester, 'Old office');
      expect(find.text('–'), findsNWidgets(2));
      expect(find.textContaining('vehicles are not watched'), findsOneWidget);
      expect(find.text('ABC-103'), findsNothing);
    });

    testWidgets('type and note show, "General" does not', (tester) async {
      await open(
        tester,
        zones: _Zones(zones: [
          _circle(1, 'A', category: 'Depot', description: 'Gate code at desk'),
          _circle(2, 'B'),
        ], states: []),
      );
      await tap(tester, 'A');
      expect(find.text('Depot · Gate code at desk'), findsOneWidget);
      expect(find.textContaining('No vehicle here yet'), findsOneWidget);
      await tester.tap(find.byTooltip('Back'));
      await tester.pumpAndSettle();
      await tap(tester, 'B');
      expect(find.textContaining('General'), findsNothing);
    });

    testWidgets('what the change screen saved shows here and in the list',
        (tester) async {
      await open(tester);
      await tap(tester, 'City Hospital');
      await tap(tester, 'Change');
      expect(find.byType(GeofenceEditorScreen), findsOneWidget);
      await tester.enterText(
          find.widgetWithText(TextField, 'City Hospital'), 'Clinic');
      await tap(tester, 'Goes out');
      await tap(tester, 'Save zone');
      expect(api.updated, [1]);
      expect(find.byType(GeofenceEditorScreen), findsNothing);
      expect(find.text('Clinic'), findsOneWidget);
      expect(find.text('Alerts: in only'), findsOneWidget);
      await tester.tap(find.byTooltip('Back'));
      await tester.pumpAndSettle();
      expect(find.text('Clinic'), findsOneWidget);
      expect(find.text('City Hospital'), findsNothing);
    });

    testWidgets('after deleting it the list is back', (tester) async {
      await open(tester);
      await tap(tester, 'City Hospital');
      await tap(tester, 'Change');
      await tester.tap(find.byTooltip('Delete zone'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Delete'));
      await tester.pumpAndSettle();
      expect(find.byType(ZoneDetailsScreen), findsNothing);
      expect(find.text('Add a zone'), findsOneWidget);
      expect(find.text('City Hospital'), findsNothing);
      expect(find.text('Main yard'), findsOneWidget);
    });

    testWidgets('could not load: try again', (tester) async {
      await open(tester);
      api.statesError = Exception('No network');
      await tap(tester, 'City Hospital');
      expect(find.text('No network'), findsOneWidget);
      api.statesError = null;
      await tap(tester, 'Try again');
      expect(find.text('ABC-101'), findsOneWidget);
    });

    testWidgets('pulling down asks the server again', (tester) async {
      await open(tester);
      await tap(tester, 'City Hospital');
      expect(find.text('ABC-101'), findsOneWidget);
      api.vehicleStates = [_state(1, 5)];
      await tester.fling(find.text('ABC-101'), const Offset(0, 350), 1000);
      await tester.pumpAndSettle();
      expect(find.text('ABC-105'), findsOneWidget);
      expect(find.text('ABC-101'), findsNothing);
      await tester.tap(find.byTooltip('Back'));
      await tester.pumpAndSettle();
      // The list says the same as the zone did.
      expect(find.text('3 zones, 1 vehicle inside now'), findsOneWidget);
    });
  });

  testWidgets('no English word is left in Urdu', (tester) async {
    void noEnglish(String where) {
      final latin = [
        for (final t in tester.widgetList<Text>(find.byType(Text)))
          if (t.data != null &&
              RegExp('[A-Za-z]{2}').hasMatch(
                // Urdu writes the time of day with AM and PM.
                t.data!.replaceAll(RegExp(r'ABC-\d+|\b[AP]M\b'), ''),
              ))
            t.data!,
      ];
      expect(latin, isEmpty, reason: where);
    }

    await open(
      tester,
      locale: const Locale('ur'),
      zones: _Zones(zones: [_circle(1, 'ہسپتال')])
        ..crossings = [
          _event(2, 1, 'geofence_enter', const Duration(minutes: 25)),
        ],
    );
    noEnglish('list');
    await tester.tap(find.byIcon(Icons.map_outlined));
    await tester.pumpAndSettle();
    noEnglish('map');
    // On a button this word means "open it", not "is open".
    await tester.tap(find.text('کھولیں'));
    await tester.pumpAndSettle();
    expect(find.byType(ZoneDetailsScreen), findsOneWidget);
    noEnglish('one zone, vehicles');
    await tester.tap(find.text('آنا جانا'));
    await tester.pumpAndSettle();
    noEnglish('one zone, in and out');
    await tester.tap(find.byIcon(Icons.edit_outlined));
    await tester.pumpAndSettle();
    noEnglish('change');
  });

  for (final (locale, scale, size) in [
    (const Locale('ur'), 1.0, const Size(360, 640)),
    (const Locale('ur'), 1.5, const Size(320, 640)),
    (const Locale('ar'), 1.5, const Size(320, 640)),
    (const Locale('en'), 2.0, const Size(320, 640)),
  ]) {
    testWidgets('fits a small phone: $locale, text x$scale', (tester) async {
      await open(
        tester,
        locale: locale,
        textScale: scale,
        size: size,
        theme: AppTheme.dark,
        zones: _Zones(zones: [
          _circle(1, 'Mian Muhammad Munshi Hospital, Bilal Ganj'),
          _yard,
        ])
          ..crossings = [
            _event(2, 1, 'geofence_enter', const Duration(minutes: 25)),
          ],
      );
      expect(tester.takeException(), isNull);
      await tester.tap(find.byIcon(Icons.map_outlined));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      // The names on the map are first; the card at the bottom is last.
      await tester
          .tap(find.text('Mian Muhammad Munshi Hospital, Bilal Ganj').last);
      await tester.pumpAndSettle();
      expect(find.byType(ZoneDetailsScreen), findsOneWidget);
      expect(tester.takeException(), isNull);
      await tester.scrollUntilVisible(
        find.text('ABC-101'),
        80,
        scrollable: find
            .descendant(
              of: find.byType(CustomScrollView),
              matching: find.byType(Scrollable),
            )
            .first,
      );
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);

      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();
      expect(find.byType(TextField), findsOneWidget);
      await tester.pumpWidget(const SizedBox());
      await open(tester,
          locale: locale,
          textScale: scale,
          size: size,
          zones: _Zones(zones: [], states: []));
      expect(tester.takeException(), isNull);
    });
  }
}
