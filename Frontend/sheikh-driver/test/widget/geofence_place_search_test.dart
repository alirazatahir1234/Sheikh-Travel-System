import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/gps_operator/data/place_search_api.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/place_suggestion.dart';
import 'package:sheikh_go_driver/features/gps_operator/presentation/place_search_screen.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';

const _liberty =
    PlaceSuggestion(label: 'Liberty Market', lat: 31.5103, lng: 74.3447);
const _airport =
    PlaceSuggestion(label: 'Sialkot Airport', lat: 32.5356, lng: 74.3639);

/// Answers each query when the test says so.
class _FakeApi extends PlaceSearchApi {
  _FakeApi() : super(Dio(), apiKey: 'test');
  final asked = <String>[];
  final _answers = <String, Completer<List<PlaceSuggestion>>>{};

  Completer<List<PlaceSuggestion>> answer(String q) =>
      _answers.putIfAbsent(q, Completer.new);

  @override
  Future<List<PlaceSuggestion>> search(
    String text, {
    ({double lat, double lng})? near,
    CancelToken? cancelToken,
  }) {
    asked.add(text);
    return answer(text).future;
  }
}

Widget _app(Widget home, PlaceSearchApi api) => ProviderScope(
      overrides: [
        placeSearchApiProvider.overrideWithValue(api),
      ],
      child: MaterialApp(
        locale: const Locale('en'),
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        home: home,
      ),
    );

Future<void> _type(WidgetTester tester, String text) async {
  await tester.enterText(find.byType(TextField), text);
  await tester.pump(PlaceSearchScreen.debounce);
  await tester.pump();
}

void main() {
  group('search screen', () {
    testWidgets('waits for three letters, then lists places', (tester) async {
      final api = _FakeApi();
      await tester.pumpWidget(_app(const PlaceSearchScreen(), api));
      await _type(tester, 'Li');
      expect(api.asked, isEmpty);

      await _type(tester, 'Liberty');
      expect(api.asked, ['Liberty']);
      expect(find.byType(LinearProgressIndicator), findsOneWidget);

      api.answer('Liberty').complete([_liberty]);
      await tester.pump();
      expect(find.text('Liberty Market'), findsOneWidget);
      expect(find.textContaining('Geoapify'), findsOneWidget);
    });

    testWidgets('places of an earlier search never stay or come back',
        (tester) async {
      final api = _FakeApi();
      await tester.pumpWidget(_app(const PlaceSearchScreen(), api));
      await _type(tester, 'Liberty');
      api.answer('Liberty').complete([_liberty]);
      await tester.pump();

      await _type(tester, 'Sialkot');
      expect(find.text('Liberty Market'), findsNothing);
      await _type(tester, 'Sialkot Airport');
      api.answer('Sialkot').complete([_liberty]); // late answer
      await tester.pump();
      expect(find.text('Liberty Market'), findsNothing);
      api.answer('Sialkot Airport').complete([_airport]);
      await tester.pump();
      expect(find.widgetWithText(ListTile, 'Sialkot Airport'), findsOneWidget);
    });

    testWidgets('a failed search says so and can be tried again',
        (tester) async {
      final api = _FakeApi();
      await tester.pumpWidget(_app(const PlaceSearchScreen(), api));
      await _type(tester, 'Lahore');
      api.answer('Lahore').completeError(
          const PlaceSearchException(PlaceSearchFailure.notResponding));
      await tester.pump();
      expect(find.textContaining('not responding'), findsOneWidget);
      expect(find.text('No places found'), findsNothing);

      api._answers.remove('Lahore');
      await tester.tap(find.text('Try again'));
      await tester.pump(const Duration(milliseconds: 1));
      api.answer('Lahore').complete(const []);
      await tester.pump();
      expect(find.text('No places found'), findsOneWidget);
    });

    testWidgets('says when the app was built without a key', (tester) async {
      await tester.pumpWidget(
          _app(const PlaceSearchScreen(), PlaceSearchApi(Dio(), apiKey: '')));
      await _type(tester, 'Lahore');
      expect(find.textContaining('not set up'), findsOneWidget);
      expect(find.text('Try again'), findsNothing);
    });

    testWidgets('finds a vehicle by its plate and says how old its position is',
        (tester) async {
      PlaceSuggestion? picked;
      await tester.pumpWidget(_app(
        Builder(
          builder: (context) => TextButton(
            onPressed: () async =>
                picked = await Navigator.of(context).push<PlaceSuggestion>(
              MaterialPageRoute(
                builder: (_) => PlaceSearchScreen(
                  startWithVehicles: true,
                  vehicles: [
                    FleetVehicleLocation(
                      vehicleId: 1,
                      vehicleName: 'Hiace',
                      registrationNumber: 'ABC-101',
                      status: FleetTrackStatus.parked,
                      latitude: 31.5,
                      longitude: 74.3,
                      lastUpdated:
                          DateTime.now().subtract(const Duration(hours: 3)),
                    ),
                    const FleetVehicleLocation(
                      vehicleId: 2,
                      vehicleName: 'Never seen',
                      registrationNumber: 'ABC-102',
                      status: FleetTrackStatus.neverSeen,
                    ),
                  ],
                ),
              ),
            ),
            child: const Text('open'),
          ),
        ),
        _FakeApi(),
      ));
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();
      expect(find.text('ABC-102'), findsNothing);
      expect(find.textContaining('3 h ago'), findsOneWidget);

      await tester.enterText(find.byType(TextField), 'abc-101');
      await tester.pump();
      await tester.tap(find.widgetWithText(ListTile, 'ABC-101'));
      await tester.pumpAndSettle();
      expect(picked?.name, 'Near ABC-101');
      expect(picked?.lat, 31.5);
    });
  });
}
