import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/dio_client.dart';
import '../domain/fuel_management_models.dart';

final fuelManagementApiProvider = Provider<FuelManagementApi>(
  (ref) => FuelManagementApi(ref.read(dioProvider)),
);

class FuelManagementApi {
  FuelManagementApi(this._dio);
  final Dio _dio;

  static const _base = '/fuel';

  /// Current fuel status for the driver's assigned vehicle.
  Future<VehicleFuelStatus?> getMyVehicleFuelCurrent(int vehicleId) async {
    final res = await _dio.get<Map<String, dynamic>>(
      '$_base/vehicles/$vehicleId/current',
    );
    final data = res.data?['data'] as Map<String, dynamic>?;
    return data != null ? VehicleFuelStatus.fromJson(data) : null;
  }

  /// Fuel reading history for a vehicle (for charting).
  Future<List<FuelReading>> getVehicleFuelHistory(
    int vehicleId, {
    String? fromDate,
    String? toDate,
    int page = 1,
    int pageSize = 100,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      '$_base/vehicles/$vehicleId/history',
      queryParameters: {
        'page': page,
        'pageSize': pageSize,
        if (fromDate != null) 'fromDate': fromDate,
        if (toDate != null) 'toDate': toDate,
      },
    );
    final list = (res.data?['data'] as List?) ?? [];
    return list
        .cast<Map<String, dynamic>>()
        .map(FuelReading.fromJson)
        .toList();
  }

  /// Refueling events for the driver's vehicle.
  Future<List<FuelRefillEvent>> getRefillEvents({
    int? vehicleId,
    int page = 1,
    int pageSize = 20,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      '$_base/refill-events',
      queryParameters: {
        'page': page,
        'pageSize': pageSize,
        if (vehicleId != null) 'vehicleId': vehicleId,
      },
    );
    final list = (res.data?['data'] as List?) ?? [];
    return list
        .cast<Map<String, dynamic>>()
        .map(FuelRefillEvent.fromJson)
        .toList();
  }
}
