import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../domain/report_issue_models.dart';

final driverIssueApiProvider = Provider<DriverIssueApi>((ref) => DriverIssueApi(ref.read(dioProvider)));

/// Driver-side problem reports. The driver and the company come from the session token, never from the app.
class DriverIssueApi {
  DriverIssueApi(this._dio);
  final Dio _dio;

  Future<ReportIssueResult> report({
    required String text,
    bool vehicleStopped = false,
    bool passengersOnBoard = false,
    bool roadsideHelp = false,
  }) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.driverReportIssue,
      data: {
        'text': text,
        'vehicleStopped': vehicleStopped,
        'passengersOnBoard': passengersOnBoard,
        'roadsideHelp': roadsideHelp,
      },
      // A report must not be sent twice by an automatic retry; the driver sees the error and can send again.
      options: Options(extra: const {'noRetry': true}),
    );
    return ReportIssueResult.fromJson(ApiResponseParser.requireDataMap(res.data));
  }
}
