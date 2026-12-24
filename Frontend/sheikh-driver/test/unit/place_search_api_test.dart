import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/gps_operator/data/place_search_api.dart';
import 'package:sheikh_go_driver/features/gps_operator/domain/place_suggestion.dart';

class _Adapter implements HttpClientAdapter {
  _Adapter(this.status, [this.body = const {}]);
  final int status;
  final Object body;
  final requests = <RequestOptions>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    return ResponseBody.fromString(
      jsonEncode(body),
      status,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

(PlaceSearchApi, _Adapter) _api(
  int status, {
  Object body = const <String, dynamic>{},
  String key = 'test-key',
}) {
  final adapter = _Adapter(status, body);
  return (
    PlaceSearchApi(Dio()..httpClientAdapter = adapter, apiKey: key),
    adapter,
  );
}

Matcher _fails(PlaceSearchFailure reason) => throwsA(
      isA<PlaceSearchException>().having((e) => e.reason, 'reason', reason),
    );

void main() {
  test('asks Geoapify for places near the map, to about 1 km', () async {
    final (api, adapter) = _api(200, body: {
      'results': [
        {
          'formatted': 'Liberty Market, Lahore, Pakistan',
          'lat': 31.5103,
          'lon': 74.3447,
          'address_line1': 'Liberty Market',
          'address_line2': 'Lahore, Pakistan',
        },
        {'formatted': 'No position'},
        {'lat': 31.5, 'lon': 74.3},
      ],
    });

    final places = await api
        .search('  Liberty Market ', near: (lat: 31.52043, lng: 74.35871));

    final q = adapter.requests.single.uri.queryParameters;
    expect(adapter.requests.single.uri.host, 'api.geoapify.com');
    expect(q['text'], 'Liberty Market');
    expect(q['filter'], 'countrycode:ae,sa,pk');
    expect(q['bias'], 'proximity:74.36,31.52');
    expect(q['apiKey'], 'test-key');
    expect(places.map((p) => p.label), [
      'Liberty Market, Lahore, Pakistan',
      '31.50000, 74.30000',
    ]);
    expect(places.first.name, 'Liberty Market');
    expect(places.first.detail, 'Lahore, Pakistan');
    expect(places.last.name, isNull);
    expect(places.first.lat, 31.5103);
    expect(places.first.lng, 74.3447);
  });

  test('says why a search failed', () async {
    await expectLater(
        _api(401).$1.search('Lahore'), _fails(PlaceSearchFailure.refused));
    await expectLater(
        _api(403).$1.search('Lahore'), _fails(PlaceSearchFailure.refused));
    await expectLater(
        _api(429).$1.search('Lahore'), _fails(PlaceSearchFailure.limitReached));
    await expectLater(_api(500).$1.search('Lahore'),
        _fails(PlaceSearchFailure.notResponding));
  });

  test('without a key nothing is sent', () async {
    final (api, adapter) = _api(200, key: ' ');
    await expectLater(
        api.search('Lahore'), _fails(PlaceSearchFailure.notSetUp));
    expect(adapter.requests, isEmpty);
  });

  test('the box around a circle is as wide as the circle', () {
    final b = circleBounds(31.5, 74.3, 1113.2);
    expect(b.north - b.south, closeTo(0.02, 0.0001));
    expect(b.east - b.west, greaterThan(b.north - b.south));
  });
}
