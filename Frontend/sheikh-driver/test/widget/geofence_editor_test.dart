import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
// ignore: depend_on_referenced_packages
import 'package:google_maps_flutter_platform_interface/google_maps_flutter_platform_interface.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/gps_operator/data/geofence_api.dart';
import 'package:sheikh_go_driver/features/gps_operator/data/place_search_api.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/geofence_models.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/place_suggestion.dart';
import 'package:sheikh_go_driver/features/gps_operator/presentation/geofence_editor_screen.dart';
import 'package:sheikh_go_driver/features/gps_operator/presentation/place_search_screen.dart';
import 'package:sheikh_go_driver/features/gps_operator/presentation/zone_editor_parts.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';

const _liberty = PlaceSuggestion(
  label: 'Liberty Market, Lahore',
  name: 'Liberty Market',
  lat: 31.5103,
  lng: 74.3447,
);
const _airport = PlaceSuggestion(
  label: 'Sialkot Airport, Sialkot',
  name: 'Sialkot Airport',
  lat: 32.5356,
  lng: 74.3639,
);

class _Places extends PlaceSearchApi {
  _Places() : super(Dio(), apiKey: 'test');

  @override
  Future<List<PlaceSuggestion>> search(
    String text, {
    ({double lat, double lng})? near,
    CancelToken? cancelToken,
  }) async =>
      [text.startsWith('Sialkot') ? _airport : _liberty];
}

class _Zones extends GeofenceApi {
  _Zones({this.members = const [], this.failMembers = false}) : super(Dio());

  final List<int> members;
  bool failMembers;
  final created = <GeofenceDraft>[];
  final updated = <GeofenceDraft>[];

  @override
  Future<void> create(GeofenceDraft draft) async => created.add(draft);

  @override
  Future<void> update(int id, GeofenceDraft draft) async => updated.add(draft);

  @override
  Future<List<GeofenceAssignment>> assignments(int geofenceId) async {
    if (failMembers) throw Exception('offline');
    return [for (final v in members) GeofenceAssignment(id: v, vehicleId: v)];
  }
}

class _Fleet extends FleetHubNotifier {
  _Fleet(this.answer);
  final Future<FleetHubState> answer;

  @override
  Future<FleetHubState> build() => answer;
}

/// The plugin's plain version, which tests get, lacks this one.
class _Maps extends MethodChannelGoogleMapsFlutter {
  @override
  Future<void> updateGroundOverlays(
    GroundOverlayUpdates groundOverlayUpdates, {
    required int mapId,
  }) async {}
}

FleetVehicleLocation _vehicle(int id, {int? tenantId}) => FleetVehicleLocation(
      vehicleId: id,
      vehicleName: 'Van $id',
      registrationNumber: 'ABC-10$id',
      status: FleetTrackStatus.parked,
      latitude: 31.5,
      longitude: 74.3,
      tenantId: tenantId,
    );

void main() {
  setUp(() {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(
            SystemChannels.platform_views, (_) async => 1);
  });

  late _Zones zones;
  bool? result;

  Future<void> open(
    WidgetTester tester, {
    GpsGeofenceItem? existing,
    _Zones? api,
    Future<FleetHubState>? fleet,
    Size size = const Size(390, 844),
    Locale locale = const Locale('en'),
    double textScale = 1,
  }) async {
    tester.view
      ..physicalSize = size
      ..devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    zones = api ?? _Zones();
    result = null;
    await tester.pumpWidget(ProviderScope(
      overrides: [
        placeSearchApiProvider.overrideWithValue(_Places()),
        geofenceApiProvider.overrideWithValue(zones),
        fleetHubProvider.overrideWith(() => _Fleet(fleet ??
            Future.value(FleetHubState(
              locations: [_vehicle(1), _vehicle(2), _vehicle(3)],
            )))),
      ],
      child: MaterialApp(
        theme: AppTheme.light,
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
            onPressed: () async => result = await Navigator.of(context)
                .push<bool>(MaterialPageRoute(
                    builder: (_) => GeofenceEditorScreen(existing: existing))),
            child: const Text('open'),
          ),
        ),
      ),
    ));
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();
  }

  GoogleMap map(WidgetTester tester) =>
      tester.widget<GoogleMap>(find.byType(GoogleMap, skipOffstage: false));

  Future<void> tap(WidgetTester tester, String text) async {
    final target = find.text(text);
    await tester.ensureVisible(target);
    await tester.tap(target);
    await tester.pumpAndSettle();
  }

  Future<void> choosePlace(WidgetTester tester, PlaceSuggestion place,
      {String from = 'Search a place or address'}) async {
    await tap(tester, from);
    await tester.enterText(find.byType(TextField), place.name!);
    await tester.pump(PlaceSearchScreen.debounce);
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(ListTile, place.name!));
    await tester.pumpAndSettle();
  }

  testWidgets('search, Next, Save: a zone that watches every vehicle',
      (tester) async {
    await open(tester);
    expect(find.text('Where is the zone?'), findsOneWidget);
    expect(map(tester).circles, isEmpty);

    await choosePlace(tester, _liberty);
    expect(map(tester).circles.single.center, const LatLng(31.5103, 74.3447));
    expect(find.text('500 m'), findsNWidgets(2)); // the size and its button

    await tap(tester, 'Next');
    expect(find.text('All vehicles (3)'), findsOneWidget);
    await tap(tester, 'Save zone');

    final draft = zones.created.single;
    expect(draft.name, 'Liberty Market');
    expect(draft.areaType, 'circle');
    expect(draft.centerLat, 31.5103);
    expect(draft.radiusMeters, 500);
    expect(draft.vehicleIds, unorderedEquals([1, 2, 3]));
    expect(draft.alertOnEnter, isTrue);
    expect(draft.alertOnExit, isTrue);
    expect(draft.isActive, isTrue);
    expect(find.text('Your zone is on'), findsOneWidget);
    expect(find.textContaining('out of Liberty Market'), findsOneWidget);

    await tap(tester, 'Done');
    expect(result, isTrue);
  });

  testWidgets('the pin puts the zone in the middle of the map', (tester) async {
    await open(tester);
    final middle = map(tester).initialCameraPosition.target;
    await tap(tester, 'Put the zone at the pin');
    expect(map(tester).circles.single.center, middle);
    await tap(tester, 'Next');
    expect(find.widgetWithText(TextField, 'New zone'), findsOneWidget);
  });

  testWidgets('sizes: buttons, + and -, and dragging the dot', (tester) async {
    await open(tester);
    await choosePlace(tester, _liberty);
    double radius() => map(tester).circles.single.radius;

    await tap(tester, 'Area');
    expect(radius(), 2000);
    await tester.tap(find.byTooltip('Bigger'));
    await tester.pumpAndSettle();
    expect(radius(), 2500);
    await tap(tester, 'Building');
    await tester.tap(find.byTooltip('Smaller'));
    await tester.pumpAndSettle();
    expect(radius(), 50);
    expect(
      tester.widget<IconButton>(find.byType(IconButton).at(1)).onPressed,
      isNull,
      reason: 'nothing is smaller than 50 m',
    );

    await tap(tester, 'Street');
    final dot = find.byKey(const ValueKey('zone-edge'));
    final before = tester.getCenter(dot);
    await tester.drag(dot, const Offset(30, -20));
    await tester.pumpAndSettle();
    expect(radius(), greaterThan(500));
    expect(radius() % 10, 0);
    expect(before, isNot(tester.getCenter(dot)));
    expect(find.text('Drag the white dot to resize'), findsNothing);
  });

  testWidgets('own shape: corners by tapping, undo, drag, and Next waits for 3',
      (tester) async {
    await open(tester);
    await choosePlace(tester, _liberty);
    await tap(tester, 'Free');
    expect(map(tester).circles, isEmpty);

    FilledButton next() =>
        tester.widget<FilledButton>(find.widgetWithText(FilledButton, 'Next'));
    expect(next().onPressed, isNull);
    List<LatLng> points() => map(tester).polygons.single.points;
    // Quickly, one after the other, and not in order around the area.
    for (final at in const [
      Offset(120, 180),
      Offset(280, 340),
      Offset(120, 340),
      Offset(280, 180),
    ]) {
      await tester.tapAt(at);
      await tester.pump(const Duration(milliseconds: 50));
    }
    await tester.pumpAndSettle();
    expect(points(), hasLength(4));
    expect(
      tester.getCenter(find.byKey(const ValueKey('zone-corner-0'))),
      within(distance: 0.5, from: const Offset(120, 180)),
    );
    // Neighbours share a side of the square: the lines do not cross.
    for (var i = 0; i < 4; i++) {
      final a = points()[i], b = points()[(i + 1) % 4];
      expect(
        (a.latitude - b.latitude).abs() < 1e-9 ||
            (a.longitude - b.longitude).abs() < 1e-9,
        isTrue,
      );
    }
    await tap(tester, 'Undo');
    expect(points(), hasLength(3));
    expect(next().onPressed, isNotNull);

    final before = points().first;
    await tester.drag(
        find.byKey(const ValueKey('zone-corner-0')), const Offset(-20, 10));
    await tester.pumpAndSettle();
    expect(points().first.longitude, lessThan(before.longitude));
    expect(points().first.latitude, lessThan(before.latitude));
    await tap(tester, 'Undo');
    expect(points().first, before);

    // Moving or pinching the map is not a tap.
    await tester.dragFrom(const Offset(200, 260), const Offset(60, 0));
    final one = await tester.startGesture(const Offset(150, 250), pointer: 7);
    final two = await tester.startGesture(const Offset(250, 250), pointer: 8);
    await one.up();
    await two.up();
    await tester.pumpAndSettle();
    expect(points(), hasLength(3));

    await tap(tester, 'Start again');
    expect(map(tester).polygons, isEmpty);
    await tap(tester, 'Undo');
    expect(points(), hasLength(3));

    await tap(tester, 'Next');
    await tap(tester, 'Save zone');
    final draft = zones.created.single;
    expect(draft.areaType, 'polygon');
    expect(draft.radiusMeters, 0);
    expect(draft.geoJson, contains('Polygon'));
  });

  testWidgets('the box stays straight when a corner is dragged',
      (tester) async {
    await open(tester);
    await choosePlace(tester, _liberty);
    await tap(tester, 'Box');
    final before = map(tester).polygons.single.points;
    for (var i = 0; i < 4; i++) {
      await tester.drag(
          find.byKey(ValueKey('zone-corner-$i')), const Offset(-15, 12));
      await tester.pumpAndSettle();
      final b = map(tester).polygons.single.points;
      expect({for (final p in b) p.latitude}, hasLength(2));
      expect({for (final p in b) p.longitude}, hasLength(2));
    }
    expect(map(tester).polygons.single.points, isNot(before));
  });

  testWidgets('going back keeps the shape; a new place starts there',
      (tester) async {
    await open(tester);
    await choosePlace(tester, _liberty);
    await tap(tester, 'Area');
    await tester.tap(find.byTooltip('Back'));
    await tester.pumpAndSettle();
    expect(find.text('Where is the zone?'), findsOneWidget);
    await tap(tester, 'Put the zone at the pin');
    expect(map(tester).circles.single.center, const LatLng(31.5103, 74.3447));
    expect(map(tester).circles.single.radius, 2000);
    await tap(tester, 'Next');
    expect(find.widgetWithText(TextField, 'Liberty Market'), findsOneWidget);

    await tester.tap(find.byTooltip('Back'));
    await tester.pumpAndSettle();
    await choosePlace(tester, _airport, from: 'Liberty Market');
    expect(map(tester).circles.single.center, const LatLng(32.5356, 74.3639));
    await tap(tester, 'Next');
    expect(find.widgetWithText(TextField, 'Sialkot Airport'), findsOneWidget);
  });

  testWidgets('a name the user typed is not replaced by the next place',
      (tester) async {
    await open(tester);
    await choosePlace(tester, _liberty);
    await tap(tester, 'Next');
    await tester.enterText(find.byType(TextField).first, 'Head office');
    await tester.tap(find.byTooltip('Back'));
    await tester.pumpAndSettle();
    await choosePlace(tester, _airport, from: 'Liberty Market');
    await tap(tester, 'Next');
    expect(find.widgetWithText(TextField, 'Head office'), findsOneWidget);
  });

  testWidgets('no name, no saving; no alerts is said and allowed',
      (tester) async {
    await open(tester);
    await choosePlace(tester, _liberty);
    await tap(tester, 'Next');
    await tester.enterText(find.byType(TextField).first, '  ');
    await tester.pump();
    await tap(tester, 'Give the zone a name');
    expect(zones.created, isEmpty);

    await tester.enterText(find.byType(TextField).first, 'Yard');
    await tap(tester, 'Comes in');
    await tap(tester, 'Goes out');
    expect(find.textContaining('Alerts are off'), findsOneWidget);
    await tap(tester, 'Save zone');
    expect(zones.created.single.alertOnEnter, isFalse);
    expect(zones.created.single.alertOnExit, isFalse);
    expect(find.text('Your zone is on'), findsNothing);
    expect(find.text('Zone saved'), findsOneWidget);
  });

  testWidgets('a keyboard closing after the search does not cover the zone',
      (tester) async {
    await open(tester, size: const Size(360, 640));
    await tap(tester, 'Search a place or address');
    await tester.enterText(find.byType(TextField), _liberty.name!);
    await tester.pump(PlaceSearchScreen.debounce);
    tester.view.viewInsets = const FakeViewPadding(bottom: 290);
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(ListTile, _liberty.name!));
    await tester.pumpAndSettle();
    final squeezed = tester.getSize(find.byType(MeasureHeight)).height;
    tester.view.viewInsets = FakeViewPadding.zero;
    await tester.pumpAndSettle();
    final sheet = tester.getSize(find.byType(MeasureHeight)).height;
    expect(sheet, greaterThan(squeezed));
    expect(map(tester).padding.bottom, sheet);
  });

  testWidgets('the map moves only after it knows how much the sheet covers',
      (tester) async {
    final maps = GoogleMapsFlutterPlatform.instance;
    GoogleMapsFlutterPlatform.instance = _Maps();
    addTearDown(() => GoogleMapsFlutterPlatform.instance = maps);
    final calls = <String>[];
    tester.binding.defaultBinaryMessenger.allMessagesHandler =
        (channel, handler, message) async {
      if (!channel.startsWith('plugins.flutter.io/google_maps_')) {
        return handler?.call(message);
      }
      const codec = StandardMethodCodec();
      final call = codec.decodeMethodCall(message);
      final options = call.method == 'map#update'
          ? (call.arguments as Map)['options'] as Map
          : const <Object?, Object?>{};
      if (options.containsKey('padding')) calls.add('padding');
      if (call.method.startsWith('camera#')) calls.add('camera');
      return codec.encodeSuccessEnvelope(null);
    };
    addTearDown(
        () => tester.binding.defaultBinaryMessenger.allMessagesHandler = null);
    await open(tester);
    calls.clear();
    await choosePlace(tester, _liberty);
    expect(calls, contains('padding'));
    expect(calls.last, 'camera');
  });

  testWidgets('the keyboard does not hide the name or the save button',
      (tester) async {
    await open(tester, size: const Size(360, 640));
    await choosePlace(tester, _liberty);
    await tap(tester, 'Next');
    final name = find.byType(TextField).first;
    await tester.ensureVisible(name);
    await tester.tap(name);
    tester.view.viewInsets = const FakeViewPadding(bottom: 290);
    await tester.pumpAndSettle();
    expect(tester.getRect(name).bottom, lessThanOrEqualTo(350));
    expect(
      tester.getRect(find.widgetWithText(FilledButton, 'Save zone')).bottom,
      lessThanOrEqualTo(350),
    );
    await tester.enterText(name, 'Yard');
    await tester.tap(find.text('Save zone'));
    await tester.pumpAndSettle();
    expect(zones.created.single.name, 'Yard');
    expect(tester.takeException(), isNull);
  });

  testWidgets('chosen vehicles are the ones saved', (tester) async {
    await open(tester);
    await choosePlace(tester, _liberty);
    await tap(tester, 'Next');
    await tap(tester, 'All vehicles (3)');
    await tap(tester, 'All vehicles (3)'); // all off
    await tap(tester, 'ABC-102');
    await tap(tester, 'Use these (1)');
    expect(find.text('ABC-102'), findsOneWidget);
    await tap(tester, 'Save zone');
    expect(zones.created.single.vehicleIds, [2]);
  });

  testWidgets('no saving before the vehicles have loaded', (tester) async {
    final fleet = Completer<FleetHubState>();
    await open(tester, fleet: fleet.future);
    await choosePlace(tester, _liberty);
    await tap(tester, 'Next');
    await tap(tester, 'Save zone');
    expect(zones.created, isEmpty);

    fleet.complete(FleetHubState(locations: [_vehicle(1)]));
    await tester.pumpAndSettle();
    await tap(tester, 'Save zone');
    expect(zones.created.single.vehicleIds, [1]);
  });

  testWidgets('vehicles of several companies are never all chosen by default',
      (tester) async {
    await open(
      tester,
      fleet: Future.value(FleetHubState(
        locations: [_vehicle(1, tenantId: 7), _vehicle(2, tenantId: 8)],
      )),
    );
    await choosePlace(tester, _liberty);
    await tap(tester, 'Next');
    expect(find.textContaining('None selected'), findsOneWidget);
    await tap(tester, 'Save zone');
    expect(zones.created.single.vehicleIds, isEmpty);
  });

  group('an existing zone', () {
    const yard = GpsGeofenceItem(
      id: 5,
      name: 'Yard',
      areaType: 'circle',
      centerLat: 31.5,
      centerLng: 74.3,
      radiusMeters: 325,
      category: 'Depot',
      description: 'Main gate',
      color: '#123456',
      alertOnEnter: true,
    );

    testWidgets('opens on its alerts and saves what it had', (tester) async {
      await open(tester, existing: yard, api: _Zones(members: [2, 99]));
      expect(find.text('Vehicles chosen: 2'), findsOneWidget);
      await tap(tester, 'Goes out');
      await tap(tester, 'Save zone');
      final draft = zones.updated.single;
      expect(draft.name, 'Yard');
      expect(draft.category, 'Depot');
      expect(draft.description, 'Main gate');
      expect(draft.color, '#123456');
      expect(draft.radiusMeters, 325);
      expect(draft.vehicleIds, unorderedEquals([2, 99]));
      expect(draft.alertOnExit, isTrue);
      expect(result, isTrue);
    });

    testWidgets('its size can be changed and Back returns to the alerts',
        (tester) async {
      await open(tester, existing: yard);
      await tap(tester, 'Change size or shape');
      await tester.tap(find.byTooltip('Bigger'));
      await tester.pumpAndSettle();
      await tester.tap(find.byTooltip('Back'));
      await tester.pumpAndSettle();
      await tap(tester, 'Save zone');
      expect(zones.updated.single.radiusMeters, 350);
    });

    testWidgets('its vehicles stay as they are when they could not be loaded',
        (tester) async {
      final api = _Zones(members: [2], failMembers: true);
      await open(tester, existing: yard, api: api);
      await tap(tester, 'Save zone');
      expect(zones.updated.single.vehicleIds, isNull);

      await tap(tester, 'open');
      api.failMembers = false;
      await tap(tester, 'Could not load. Tap to try again.');
      expect(find.text('ABC-102'), findsOneWidget);
    });

    testWidgets('no warning when branches or all vehicles watch it',
        (tester) async {
      await open(
        tester,
        existing: const GpsGeofenceItem(
          id: 6,
          name: 'Gate',
          areaType: 'circle',
          centerLat: 31.5,
          centerLng: 74.3,
          radiusMeters: 300,
          branchCount: 2,
        ),
      );
      expect(
        find.text('None selected — zone also watches: 2 branches'),
        findsOneWidget,
      );
      expect(find.textContaining('will not be monitored'), findsNothing);
    });

    testWidgets('a corridor is shown as a line and cannot be changed',
        (tester) async {
      await open(
        tester,
        existing: const GpsGeofenceItem(
          id: 7,
          name: 'Ring road',
          areaType: 'corridor',
          centerLat: 0,
          centerLng: 0,
          radiusMeters: 0,
          corridorWidthMeters: 200,
          geoJson:
              '{"type":"LineString","coordinates":[[74.30,31.50],[74.40,31.50]]}',
          driverCount: 1,
        ),
      );
      expect(map(tester).polylines, hasLength(2)); // band and middle line
      expect(map(tester).circles, isEmpty);
      expect(map(tester).polygons, isEmpty);
      expect(
        find.text('Corridor zones can be edited on the web.'),
        findsOneWidget,
      );
      expect(find.text('1 driver'), findsOneWidget);
      expect(find.text('Save zone'), findsNothing);
      expect(find.text('Change size or shape'), findsNothing);
      expect(find.byTooltip('Delete zone'), findsOneWidget);
      await tap(tester, 'Done');
      expect(result, isFalse);
      expect(zones.updated, isEmpty);
    });
  });

  for (final (name, locale, scale) in const [
    ('Urdu', Locale('ur'), 1.0),
    ('Arabic', Locale('ar'), 1.0),
    ('large text', Locale('en'), 1.6),
  ]) {
    testWidgets('every step fits a small phone: $name', (tester) async {
      await open(
        tester,
        size: const Size(360, 640),
        locale: locale,
        textScale: scale,
      );
      final l = await AppLocalizations.delegate.load(locale);
      await tap(tester, l.zonePutAtPin);
      await tap(tester, l.zoneFree);
      await tap(tester, l.zoneBox);
      await tap(tester, l.circle);
      await tap(tester, l.zoneNext);
      await tap(tester, l.zoneTypeAndNote);
      await tap(tester, l.zoneSave);
      expect(zones.created, hasLength(1));
      expect(find.text(l.zoneIsOn), findsOneWidget);
      expect(tester.takeException(), isNull);
    });
  }
}
