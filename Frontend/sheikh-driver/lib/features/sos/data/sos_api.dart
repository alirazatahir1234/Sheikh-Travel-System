import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/offline/offline_models.dart';
import '../../../core/offline/offline_sync_service.dart';
import '../../../core/time/api_date_parser.dart';

final sosApiProvider = Provider<SosApi>((ref) {
  return SosApi(ref.read(dioProvider), ref);
});

class SosSubmitResult {
  SosSubmitResult({
    required this.id,
    required this.createdAt,
    this.confirmationMessage,
    this.dispatchMode,
    this.assignedTeamName,
    this.etaMinutes,
  });

  final int id;
  final DateTime createdAt;
  final String? confirmationMessage;
  final String? dispatchMode;
  final String? assignedTeamName;
  final int? etaMinutes;
}

class SosStatusResult {
  SosStatusResult({
    required this.id,
    required this.status,
    this.confirmationMessage,
    this.assignedTeamName,
    this.etaMinutes,
  });

  final int id;
  final String status;
  final String? confirmationMessage;
  final String? assignedTeamName;
  final int? etaMinutes;
}

class SosApi {
  SosApi(this._dio, this._ref);

  final Dio _dio;
  final Ref _ref;

  /// Sends an SOS. Without a connection it is saved in the outbox (sent as soon
  /// as the phone is back online, with the same idempotency key) and
  /// [OfflineQueuedException] is thrown so the screen can offer call/SMS.
  Future<SosSubmitResult> sendSos({
    double? latitude,
    double? longitude,
    String? message,
  }) {
    final payload = {
      if (latitude != null) 'latitude': latitude,
      if (longitude != null) 'longitude': longitude,
      if (message != null && message.isNotEmpty) 'message': message,
    };
    return _ref.read(offlineSyncProvider).runOrQueue<SosSubmitResult>(
          type: OfflineOpType.sos,
          payload: payload,
          online: (idempotent) => _post(payload, idempotent),
        );
  }

  Future<SosSubmitResult> _post(
    Map<String, dynamic> payload,
    Options idempotent,
  ) async {
    final response = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.sos,
      data: payload,
      options: idempotent,
    );
    ApiResponseParser.ensureSuccess(response.data);
    final d = ApiResponseParser.requireDataMap(response.data);
    return SosSubmitResult(
      id: (d['id'] as num).toInt(),
      createdAt: parseApiUtcDate(d['createdAt']) ?? DateTime.now().toUtc(),
      confirmationMessage: d['confirmationMessage']?.toString(),
      dispatchMode: d['dispatchMode']?.toString(),
      assignedTeamName: d['assignedTeamName']?.toString(),
      etaMinutes: (d['etaMinutes'] as num?)?.toInt(),
    );
  }

  Future<SosStatusResult> fetchStatus(int sosId) async {
    final response = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.sosStatus(sosId),
    );
    ApiResponseParser.ensureSuccess(response.data);
    final d = ApiResponseParser.requireDataMap(response.data);
    return SosStatusResult(
      id: (d['id'] as num).toInt(),
      status: d['status']?.toString() ?? 'Open',
      confirmationMessage: d['confirmationMessage']?.toString(),
      assignedTeamName: d['assignedTeamName']?.toString(),
      etaMinutes: (d['etaMinutes'] as num?)?.toInt(),
    );
  }
}
