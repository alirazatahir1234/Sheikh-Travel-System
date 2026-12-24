import 'dart:async';
import 'dart:ui' show instantiateImageCodec;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
// Comes with google_maps_flutter; only this test needs it by name.
// ignore: depend_on_referenced_packages
import 'package:google_maps_flutter_platform_interface/google_maps_flutter_platform_interface.dart'
    show
        GoogleMapsFlutterPlatform,
        GroundOverlayUpdates,
        MethodChannelGoogleMapsFlutter;
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_hub_notifier.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/owner/owner_map_screen.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/owner/owner_vehicles_screen.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/owner/plate_pin_icons.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

/// A hub whose state the test sets.
class _Hub extends FakeFleetHub {
  _Hub(super.vehicles, {super.error});

  void show(FleetHubState next) => state = AsyncData(next);
}

class _SlowHub extends FakeFleetHub {
  _SlowHub() : super(const []);

  @override
  Future<FleetHubState> build() => Completer<FleetHubState>().future;
}

/// The plugin over plain channels, which knows no ground overlays.
class _ChannelMaps extends MethodChannelGoogleMapsFlutter {
  @override
  Future<void> updateGroundOverlays(
    GroundOverlayUpdates groundOverlayUpdates, {
    required int mapId,
  }) async {}
}

/// Stands in for the Google map of the phone: answers the plugin's messages
/// and keeps them.
class _PhoneMap {
  _PhoneMap(this.tester) {
    _messages.setMockMethodCallHandler(SystemChannels.platform_views,
        (call) async {
      if (call.method == 'resize') return {'width': 100.0, 'height': 100.0};
      if (call.method != 'create') return null;
      final a = call.arguments as Map<Object?, Object?>;
      maps++;
      _id = a['id']! as int;
      final params = a['params']! as Uint8List;
      start = const StandardMessageCodec()
          .decodeMessage(ByteData.sublistView(params)) as Map<Object?, Object?>;
      _messages.setMockMethodCallHandler(_channel, (call) async {
        sent.add(call);
        return call.method == 'map#getZoomLevel' ? _zoom : null;
      });
      return _id;
    });
  }

  final WidgetTester tester;
  final sent = <MethodCall>[];

  /// What the last map was created with.
  Map<Object?, Object?> start = const {};
  int maps = 0;
  int _id = 0;
  double _zoom = 11;

  TestDefaultBinaryMessenger get _messages =>
      tester.binding.defaultBinaryMessenger;
  MethodChannel get _channel =>
      MethodChannel('plugins.flutter.io/google_maps_$_id');

  int count(String method) => sent.where((c) => c.method == method).length;

  Future<void> tapPin(int vehicleId) =>
      _tell(MethodCall('marker#onTap', {'markerId': 'v$vehicleId'}));

  /// The user has zoomed and lets go.
  Future<void> zoomTo(double zoom) {
    _zoom = zoom;
    return _tell(const MethodCall('camera#onIdle', <String, Object?>{}));
  }

  Future<void> _tell(MethodCall call) async {
    await _messages.handlePlatformMessage(
      _channel.name,
      _channel.codec.encodeMethodCall(call),
      (_) {},
    );
    await tester.pump();
  }
}

Set<Marker> _pins(WidgetTester tester) =>
    tester.widget<GoogleMap>(find.byType(GoogleMap)).markers;

/// Pictures are drawn outside the fake clock of the test: gives them real
/// time until [done].
Future<void> _drawUntil(WidgetTester tester, bool Function() done) async {
  for (var i = 0; i < 1000 && !done(); i++) {
    await tester.runAsync(
      () => Future<void>.delayed(const Duration(milliseconds: 1)),
    );
    await tester.pump();
  }
  expect(done(), isTrue, reason: 'pins were not drawn');
}

Future<void> _drawPins(WidgetTester tester, int count) =>
    _drawUntil(tester, () => _pins(tester).length == count);

List<FleetVehicleLocation> _fleet() => [
      car(3, plate: 'TST-103'),
      car(
        1,
        plate: 'LEA-2023-4567',
        name: 'Test Hiace Grand Cabin 2023',
        driver: 'Muhammad Abdullah Test Khan',
        speed: 62,
        ignition: true,
        address: 'Shop 14, Old Grain Market Road, near the Water Tank, '
            'Test City, Test Province',
      ),
      car(5, plate: 'TST-105', age: const Duration(hours: 3), phone: null),
      car(7, plate: 'TST-107', everSeen: false),
    ];

void main() {
  setUpAll(() async {
    await loadAppFont();
    GoogleMapsFlutterPlatform.instance = _ChannelMaps();
  });
  setUp(() => FlutterSecureStorage.setMockInitialValues({}));

  Future<List<String>> pump(
    WidgetTester tester, {
    FakeFleetHub? hub,
    int? vehicleId,
    FleetSession? session,
    PhoneCase phone = const PhoneCase('360', Size(360, 640), 1, Locale('en')),
    Brightness brightness = Brightness.light,
    Widget? screen,
  }) async {
    final opened = await pumpPhone(
      tester,
      screen ?? OwnerMapScreen(vehicleId: vehicleId),
      phone: phone,
      brightness: brightness,
      overrides: [
        fleetHubProvider.overrideWith(() => hub ?? _Hub(_fleet())),
        ownerInboxProvider
            .overrideWith(() => FakeInbox(const OwnerInboxState())),
        fleetSessionProvider.overrideWithValue(session ?? ownerSession()),
      ],
    );
    await tester.pump();
    return opened;
  }

  String plateOnCard(WidgetTester tester) => tester
      .widget<VehicleLines>(find.byType(VehicleLines))
      .vehicle
      .registrationNumber;

  for (final phone in phoneCases) {
    testWidgets('fits $phone', (tester) async {
      _PhoneMap(tester);
      await pump(tester, phone: phone, vehicleId: 1);
      expect(plateOnCard(tester), 'LEA-2023-4567');
      // Something of the map is left between the buttons and the card.
      final card = tester.getRect(find.byType(VehicleLines));
      expect(card.top, greaterThan(24 + 72 + 40));
      await expectFits(tester);
    });

    testWidgets('find sheet fits $phone', (tester) async {
      _PhoneMap(tester);
      await pump(
        tester,
        phone: phone,
        hub: _Hub([
          ..._fleet(),
          car(2, plate: 'TST-102', speed: 48, ignition: true, alarm: 'sos'),
        ]),
      );
      await tester.tap(find.byIcon(Icons.search_rounded));
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(layoutProblems(tester), isEmpty);
    });
  }

  testWidgets('fits in dark mode with a failed refresh', (tester) async {
    _PhoneMap(tester);
    await pump(
      tester,
      phone: phoneCases[1],
      brightness: Brightness.dark,
      hub: _Hub(_fleet(), error: 'offline'),
    );
    expect(find.text('Could not check: vehicles'), findsOneWidget);
    await expectFits(tester);
  });

  testWidgets('opens on the asked vehicle, close by', (tester) async {
    final map = _PhoneMap(tester);
    await pump(tester, vehicleId: 5);
    expect(plateOnCard(tester), 'TST-105');
    expect(find.text('No signal 3\u00a0hours'), findsOneWidget);
    expect(find.text('Call'), findsNothing); // no phone number
    final camera = map.start['initialCameraPosition']! as Map<Object?, Object?>;
    expect(camera['zoom'], 15.0);
    expect(camera['target'], [31.55, 74.35]);
  });

  testWidgets('without a wish: first vehicle on the card, all on the map',
      (tester) async {
    final map = _PhoneMap(tester);
    await pump(tester);
    expect(plateOnCard(tester), 'LEA-2023-4567'); // the moving one
    final camera = map.start['initialCameraPosition']! as Map<Object?, Object?>;
    final target = camera['target']! as List<Object?>;
    expect(target.first, closeTo(31.53, 0.001));
    expect(camera['zoom'], lessThan(15));
  });

  testWidgets('the card keeps the logo and the pins free', (tester) async {
    _PhoneMap(tester);
    await pump(tester, vehicleId: 1);
    final map = tester.widget<GoogleMap>(find.byType(GoogleMap));
    final area = tester.getRect(find.byType(GoogleMap));
    final card = tester.getRect(find.byType(VehicleLines));
    expect(area.bottom - map.padding.bottom, lessThan(card.top));
    expect(map.padding.top, greaterThanOrEqualTo(60));
  });

  testWidgets('asked vehicle without a place: says so, others on the map',
      (tester) async {
    _PhoneMap(tester);
    await pump(tester, vehicleId: 7);
    expect(plateOnCard(tester), 'TST-107');
    expect(find.text('Never sent a signal'), findsOneWidget);
    expect(find.text('Not on the map, its place is not known'), findsOneWidget);
    expect(find.byType(GoogleMap), findsOneWidget);
  });

  testWidgets('no vehicle has a place: words, not a blank map', (tester) async {
    _PhoneMap(tester);
    await pump(tester, vehicleId: 7, hub: _Hub([car(7, everSeen: false)]));
    expect(find.byType(GoogleMap), findsNothing);
    expect(find.text('No signal'), findsOneWidget);
    expect(find.text('Never sent a signal'), findsOneWidget);
  });

  testWidgets('asked vehicle that is not in the list', (tester) async {
    _PhoneMap(tester);
    await pump(tester, vehicleId: 99);
    expect(find.text('This vehicle is not in your list'), findsOneWidget);
    expect(find.byType(GoogleMap), findsOneWidget);
  });

  testWidgets('an old speed is not shown', (tester) async {
    _PhoneMap(tester);
    await pump(
      tester,
      hub: _Hub([
        car(1, speed: 62, ignition: true, age: const Duration(minutes: 5)),
      ]),
    );
    expect(find.text('Moving, 5\u00a0min ago'), findsOneWidget);
    expect(find.textContaining('km/'), findsNothing);
  });

  testWidgets('pins: one per vehicle with a place; a touch chooses it',
      (tester) async {
    final map = _PhoneMap(tester);
    final opened = await pump(tester);
    await _drawPins(tester, 3);
    expect(
      _pins(tester).map((m) => m.markerId.value).toSet(),
      {'v1', 'v3', 'v5'},
    );
    final moves = map.count('camera#animate');
    await map.tapPin(3);
    expect(plateOnCard(tester), 'TST-103');
    expect(map.count('camera#animate'), moves); // the map stays where it is

    await tester.tap(find.text('Open'));
    await tester.pumpAndSettle();
    expect(opened, ['/fleet/vehicles/3']);
  });

  testWidgets('a GPS message changes only its own pin and moves no camera',
      (tester) async {
    final map = _PhoneMap(tester);
    final rows = [for (var i = 1; i <= 60; i++) car(i)];
    final hub = _Hub(rows);
    await pump(tester, hub: hub);
    await _drawPins(tester, 60);
    final before = {for (final m in _pins(tester)) m.markerId.value: m};
    final moves = map.count('camera#animate');

    // New address only: nothing for the map to do.
    final set = _pins(tester);
    hub.show(
      FleetHubState(
        locations: [rows.first.copyWith(address: 'New Road'), ...rows.skip(1)],
      ),
    );
    await tester.pump();
    expect(_pins(tester), same(set));
    expect(find.text('New Road'), findsOneWidget); // the card does follow

    hub.show(
      FleetHubState(
        locations: [rows.first.copyWith(latitude: 32), ...rows.skip(1)],
      ),
    );
    await tester.pump();
    final after = {for (final m in _pins(tester)) m.markerId.value: m};
    expect(after['v1']!.position.latitude, 32);
    expect(after['v1']!.icon, same(before['v1']!.icon));
    for (var i = 2; i <= 60; i++) {
      expect(after['v$i'], same(before['v$i']));
    }
    expect(map.count('camera#animate'), moves);
    expect(map.maps, 1);
  });

  testWidgets('far away small pins, close by plates', (tester) async {
    final map = _PhoneMap(tester);
    await pump(
      tester,
      hub: _Hub([
        for (var i = 1; i <= 30; i++) car(i),
        car(31, alarm: 'sos'),
      ]),
    );
    await _drawPins(tester, 31);
    Map<String, BitmapDescriptor> icons() =>
        {for (final m in _pins(tester)) m.markerId.value: m.icon};
    // The SOS is chosen first; all parked ones share one small picture.
    final far = icons();
    expect({for (var i = 1; i <= 30; i++) far['v$i']}, hasLength(1));
    expect(far['v31'], isNot(same(far['v1'])));

    await map.zoomTo(17);
    await _drawUntil(tester, () => icons().values.toSet().length == 31);
    await map.zoomTo(7);
    await _drawUntil(tester, () => identical(icons()['v1'], far['v1']));
  });

  testWidgets('more vehicles than kept pictures: all shown, then it rests',
      (tester) async {
    final map = _PhoneMap(tester);
    final many = PlatePinIcons.shared.limit + 20;
    await pump(tester, hub: _Hub([for (var i = 1; i <= many; i++) car(i)]));
    await _drawPins(tester, many);
    final small = _pins(tester).last.icon;
    await map.zoomTo(17); // a plate for each
    await _drawUntil(
      tester,
      () => !_pins(tester).any((m) => identical(m.icon, small)),
    );
    final set = _pins(tester);
    for (var i = 0; i < 20; i++) {
      await tester.runAsync(() => Future<void>.delayed(Duration.zero));
      await tester.pump();
    }
    expect(_pins(tester), same(set));
    expect(PlatePinIcons.shared.length, PlatePinIcons.shared.limit);
  });

  testWidgets('a vehicle that starts moving gets a new picture',
      (tester) async {
    _PhoneMap(tester);
    final hub = _Hub([car(1), car(2)]);
    await pump(tester, hub: hub);
    await _drawPins(tester, 2);
    BitmapDescriptor icon() =>
        _pins(tester).singleWhere((m) => m.markerId.value == 'v2').icon;
    final parked = icon();
    hub.show(
      FleetHubState(locations: [car(1), car(2, speed: 50, ignition: true)]),
    );
    await tester.pump();
    expect(icon(), same(parked)); // the old one stays until the new is ready
    await _drawUntil(tester, () => !identical(icon(), parked));
  });

  testWidgets('find a vehicle by plate and go there', (tester) async {
    final map = _PhoneMap(tester);
    await pump(tester);
    final moves = map.count('camera#animate');
    await tester.tap(find.byIcon(Icons.search_rounded));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), '105');
    await tester.pump();
    await tester.tap(find.text('TST-105'));
    await tester.pumpAndSettle();
    expect(plateOnCard(tester), 'TST-105');
    expect(map.count('camera#animate'), moves + 1);
    final to = map.sent.lastWhere((c) => c.method == 'camera#animate');
    expect('${to.arguments}', contains('31.55'));
  });

  testWidgets('the find sheet stays short for a big fleet', (tester) async {
    _PhoneMap(tester);
    await pump(tester, hub: _Hub([for (var i = 1; i <= 90; i++) car(i)]));
    await tester.tap(find.byIcon(Icons.search_rounded));
    await tester.pumpAndSettle();
    expect(find.text('60 more. Type a plate or driver.'), findsOneWidget);
  });

  testWidgets('a new link while the map is open', (tester) async {
    final map = _PhoneMap(tester);
    final link = ValueNotifier<int?>(1);
    addTearDown(link.dispose);
    await pump(
      tester,
      screen: ValueListenableBuilder(
        valueListenable: link,
        builder: (_, id, __) => OwnerMapScreen(vehicleId: id),
      ),
    );
    final moves = map.count('camera#animate');
    link.value = 3;
    await tester.pump();
    expect(plateOnCard(tester), 'TST-103');
    expect(map.count('camera#animate'), moves + 1);
  });

  testWidgets('List goes to the vehicles', (tester) async {
    _PhoneMap(tester);
    final opened = await pump(tester);
    await tester.tap(find.text('List'));
    await tester.pumpAndSettle();
    expect(opened, ['/fleet']);
  });

  testWidgets('loading, failed, and no vehicles', (tester) async {
    _PhoneMap(tester);
    await pump(tester, hub: _SlowHub());
    expect(find.byType(GoogleMap), findsNothing);
    expect(find.text('No vehicles yet'), findsNothing);

    await tester.pumpWidget(const SizedBox());
    final failed = _Hub(const [], error: 'offline');
    await pump(tester, hub: failed);
    expect(find.text('Could not load the vehicles'), findsOneWidget);
    await tester.tap(find.text('Try again'));
    expect(failed.refreshes, 1);

    await tester.pumpWidget(const SizedBox());
    await pump(tester, hub: _Hub(const []));
    expect(find.text('No vehicles yet'), findsOneWidget);
  });

  testWidgets('company switch: no old pin, no old card, a new start',
      (tester) async {
    final map = _PhoneMap(tester);
    final hub = _Hub(_fleet());
    await pump(tester, hub: hub);
    await _drawPins(tester, 3);
    hub.show(const FleetHubState(isRefreshing: true));
    await tester.pump();
    expect(find.byType(GoogleMap), findsNothing);
    expect(find.byType(VehicleLines), findsNothing);
    hub.show(FleetHubState(locations: [car(20), car(21)]));
    await tester.pump();
    await tester.pump();
    await _drawPins(tester, 2);
    expect(plateOnCard(tester), 'TST-20');
    expect(
      _pins(tester).map((m) => m.markerId.value).toSet(),
      {'v20', 'v21'},
    );
    expect(map.maps, 2);
  });

  group('cameraForAll', () {
    test('a plate only where it hides nothing', () {
      FleetVehicleLocation at(int id, double lng) =>
          car(id).copyWith(latitude: 31.5, longitude: lng);
      // At zoom 11 one degree is about 1456 dp.
      final near = [at(1, 74.30), at(2, 74.32), at(3, 74.60)];
      expect(pinsWithPlate(near, 11), {3});
      expect(pinsWithPlate(near, 11, always: {2}), {2, 3});
      expect(pinsWithPlate(near, 15), {1, 2, 3});
      // Two in one place never hide each other.
      expect(pinsWithPlate([at(1, 74.3), at(2, 74.3)], 20), isEmpty);
    });

    test('one place is not closer than street level', () {
      final c = cameraForAll(const [LatLng(31.5, 74.3)], const Size(200, 300));
      expect(c.zoom, 14);
      expect(c.target, const LatLng(31.5, 74.3));
    });

    test('a whole country fits; less room means further away', () {
      const far = [LatLng(24.9, 67.0), LatLng(34.0, 74.5)];
      final big = cameraForAll(far, const Size(220, 400));
      final small = cameraForAll(far, const Size(180, 10));
      expect(big.zoom, inInclusiveRange(4, 6));
      expect(small.zoom, lessThan(big.zoom));
      expect(small.zoom, greaterThanOrEqualTo(2));
    });
  });

  group('PlatePinIcons', () {
    PinLook look(String plate, {bool selected = false, double scale = 1}) => (
          plate: plate,
          icon: Icons.play_arrow_rounded,
          ink: Colors.black,
          fill: Colors.white,
          selected: selected,
          pixelRatio: 2,
          textScale: scale,
        );

    Future<Size> sizeOf(BitmapDescriptor icon) async {
      final codec = await instantiateImageCodec(
        (icon as BytesMapBitmap).byteData,
      );
      final image = (await codec.getNextFrame()).image;
      return Size(image.width / 2, image.height / 2);
    }

    test('an equal look is drawn once', () async {
      final icons = PlatePinIcons();
      final first = await icons.draw(look('TST-1'));
      expect(await icons.draw(look('TST-1')), same(first));
      expect(icons.ready(look('TST-1')), same(first));
      expect(icons.ready(look('TST-1', selected: true)), isNull);
      expect(icons.length, 1);
    });

    test('keeps no more than the limit, the last used ones', () async {
      final icons = PlatePinIcons(limit: 3);
      for (final p in ['A', 'B', 'C']) {
        await icons.draw(look(p));
      }
      icons.ready(look('A')); // used again
      await icons.draw(look('D'));
      expect(icons.length, 3);
      expect(icons.ready(look('A')), isNotNull);
      expect(icons.ready(look('B')), isNull);
    });

    test('without a plate: small and round', () async {
      final size = await sizeOf(await PlatePinIcons().draw(look('')));
      expect(size.width, size.height);
      expect(size.width, inInclusiveRange(34, 44));
    });

    test('easy to touch, and never huge', () async {
      final icons = PlatePinIcons();
      final short = await sizeOf(await icons.draw(look('A-1')));
      final long = await sizeOf(
        await icons.draw(
          look('A very long vehicle name without any plate at all', scale: 1.3),
        ),
      );
      expect(short.shortestSide, greaterThanOrEqualTo(44));
      expect(long.width, lessThan(200));
      expect(long.height, lessThan(80));
    });
  });
}
