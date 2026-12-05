import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/dio_client.dart';
import '../domain/gps_eta.dart';
import '../../../core/api/api_response.dart';
import '../../../core/errors/app_exception.dart';

final navigationApiProvider =
    Provider<NavigationApi>((ref) => NavigationApi(ref.read(dioProvider)));

class NavigationApi {
  NavigationApi(this._dio);
  final Dio _dio;

  /// Uses ERP GPS module endpoint: `GET /gps/eta?bookingId=`
  Future<GpsEta?> getEta(int bookingId) async {
    try {
      final res = await _dio.get<Map<String, dynamic>>(
        ApiEndpoints.gpsEta,
        queryParameters: {'bookingId': bookingId},
      );
      return GpsEta.fromJson(ApiResponseParser.requireDataMap(res.data));
    } on DioException {
      return null;
    } on ValidationException {
      // success:false or no ETA in the reply: no ETA to show.
      return null;
    }
  }
}
