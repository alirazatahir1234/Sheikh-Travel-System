import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../domain/fleet_anomaly.dart';

final anomaliesApiProvider =
    Provider<AnomaliesApi>((ref) => AnomaliesApi(ref.read(dioProvider)));

class AnomaliesApi {
  AnomaliesApi(this._dio);
  final Dio _dio;

  Future<List<FleetAnomaly>> list({required bool unreviewedOnly}) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.fleetAnomalies,
      queryParameters: {'unreviewedOnly': unreviewedOnly},
    );
    return ApiResponseParser.dataList(res.data)
        .map(FleetAnomaly.fromJson)
        .toList();
  }

  Future<void> markReviewed(int id) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.fleetAnomalyReview(id),
      data: const <String, dynamic>{},
    );
    ApiResponseParser.ensureSuccess(res.data);
  }
}
