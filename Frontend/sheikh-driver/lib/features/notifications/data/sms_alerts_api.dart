import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../domain/sms_alert_models.dart';

final smsAlertsApiProvider = Provider<SmsAlertsApi>((ref) {
  return SmsAlertsApi(ref.read(dioProvider));
});

/// Alert SMS for the signed-in user: where it goes, their own on/off switch, and a test SMS.
/// The company and the user always come from the sign-in on the server, never from this app.
class SmsAlertsApi {
  SmsAlertsApi(this._dio);
  final Dio _dio;

  Future<SmsAlertStatus> status() async {
    final res = await _dio.get<Map<String, dynamic>>(ApiEndpoints.staffSmsStatus);
    return SmsAlertStatus.fromJson(ApiResponseParser.dataMap(res.data));
  }

  /// Turns the user's own SMS switch on or off. The other channel switches are sent back as they are.
  Future<void> setSmsEnabled(bool enabled) async {
    final current = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.staffNotificationPreferences,
    );
    final prefs = ApiResponseParser.dataMap(current.data);
    await _dio.put<dynamic>(
      ApiEndpoints.staffNotificationPreferences,
      data: {
        'emailEnabled': prefs['emailEnabled'] ?? true,
        'smsEnabled': enabled,
        'pushEnabled': prefs['pushEnabled'] ?? true,
        'browserEnabled': prefs['browserEnabled'] ?? true,
        'whatsAppEnabled': prefs['whatsAppEnabled'] ?? false,
      },
    );
  }

  /// One test SMS to the user's own profile number (three an hour on the server).
  Future<SmsTestResult> sendTest() async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.staffSmsTest,
      data: const <String, dynamic>{},
    );
    return SmsTestResult.fromJson(ApiResponseParser.dataMap(res.data));
  }
}
