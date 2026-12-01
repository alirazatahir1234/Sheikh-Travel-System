import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/time/tenant_time.dart';
import '../domain/report_models.dart';

final fleetReportsApiProvider =
    Provider<FleetReportsApi>((ref) => FleetReportsApi(ref.read(dioProvider)));

class FleetReportsApi {
  FleetReportsApi(this._dio);
  final Dio _dio;

  Future<FleetReport> fetch({
    required String reportType,
    DateTime? from,
    DateTime? to,
    int? vehicleId,
    int? driverId,
  }) async {
    // Keep the range in order so a swapped picker never asks for an empty span.
    if (from != null && to != null && from.isAfter(to)) {
      final swap = from;
      from = to;
      to = swap;
    }
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.fleetReports,
      queryParameters: {
        'reportType': reportType,
        // Calendar days, not UTC instants of local midnight — a UTC instant
        // shifted the report onto the wrong day for the tenant's zone.
        if (from != null) 'from': calendarDay(from),
        if (to != null) 'to': calendarDay(to),
        if (vehicleId != null) 'vehicleId': vehicleId,
        if (driverId != null) 'driverId': driverId,
      },
    );
    return FleetReport.fromJson(ApiResponseParser.dataMap(res.data));
  }

  @visibleForTesting
  static String calendarDay(DateTime d) {
    final z = TenantTime.inZone(d);
    return '${z.year.toString().padLeft(4, '0')}-'
        '${z.month.toString().padLeft(2, '0')}-'
        '${z.day.toString().padLeft(2, '0')}';
  }
}
