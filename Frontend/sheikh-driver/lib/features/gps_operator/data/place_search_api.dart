import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/config/app_config.dart';
import '../domain/place_suggestion.dart';

final placeSearchApiProvider = Provider<PlaceSearchApi>((ref) {
  // Its own client on purpose. The app's Dio would send the sign-in token and
  // company headers to Geoapify, read its 401 (bad key) as an expired session,
  // write the key to the debug log, and apply our API's certificate pins.
  final dio = Dio(BaseOptions(
    connectTimeout: const Duration(seconds: 15),
    receiveTimeout: const Duration(seconds: 15),
  ));
  ref.onDispose(dio.close);
  return PlaceSearchApi(dio, apiKey: AppConfig.geoapifyApiKey);
});

enum PlaceSearchFailure { notSetUp, refused, limitReached, notResponding }

class PlaceSearchException implements Exception {
  const PlaceSearchException(this.reason);
  final PlaceSearchFailure reason;
}

/// Place search for the geofence editor (Geoapify autocomplete), the same
/// search the ERP geofence editor uses.
class PlaceSearchApi {
  PlaceSearchApi(this._dio, {required String apiKey}) : _apiKey = apiKey.trim();

  static const url = 'https://api.geoapify.com/v1/geocode/autocomplete';

  final Dio _dio;
  final String _apiKey;

  /// Up to six places in the UAE, Saudi Arabia and Pakistan, those around
  /// [near] first. Throws [PlaceSearchException] when the search fails.
  Future<List<PlaceSuggestion>> search(
    String text, {
    ({double lat, double lng})? near,
    CancelToken? cancelToken,
  }) async {
    final query = text.trim();
    if (query.isEmpty) return const [];
    if (_apiKey.isEmpty) {
      throw const PlaceSearchException(PlaceSearchFailure.notSetUp);
    }
    try {
      final res = await _dio.get<Map<String, dynamic>>(
        url,
        queryParameters: {
          'text': query,
          'format': 'json',
          'limit': 6,
          'filter': 'countrycode:ae,sa,pk',
          // About 1 km is close enough to rank places, and does not hand a
          // vehicle's exact position to another company.
          if (near != null)
            'bias': 'proximity:${near.lng.toStringAsFixed(2)},'
                '${near.lat.toStringAsFixed(2)}',
          'lang': 'en',
          'apiKey': _apiKey,
        },
        cancelToken: cancelToken,
      );
      final rows = res.data?['results'];
      return [
        if (rows is List)
          for (final row in rows)
            if (row is Map<String, dynamic>)
              if (PlaceSuggestion.tryParse(row) case final place?) place,
      ];
    } on DioException catch (e) {
      throw PlaceSearchException(switch (e.response?.statusCode) {
        401 || 403 => PlaceSearchFailure.refused,
        429 => PlaceSearchFailure.limitReached,
        _ => PlaceSearchFailure.notResponding,
      });
    }
  }
}
