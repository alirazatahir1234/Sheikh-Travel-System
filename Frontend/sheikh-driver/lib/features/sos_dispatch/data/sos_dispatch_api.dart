import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../domain/sos_event.dart';

final sosDispatchApiProvider =
    Provider<SosDispatchApi>((ref) => SosDispatchApi(ref.read(dioProvider)));

class SosDispatchApi {
  SosDispatchApi(this._dio);
  final Dio _dio;

  /// Most calls one answer can hold.
  static const limit = 200;

  Future<List<SosEvent>> events({required bool open}) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.sosDispatchEvents,
      queryParameters: {'status': open ? 'Open' : 'Resolved', 'limit': limit},
    );
    return ApiResponseParser.dataList(res.data).map(SosEvent.fromJson).toList();
  }

  Future<void> resolve(int id) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.sosDispatchResolve(id),
    );
    ApiResponseParser.ensureSuccess(res.data);
  }
}
