import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/errors/app_exception.dart';
import '../domain/auth_models.dart';

final authApiProvider =
    Provider<AuthApi>((ref) => AuthApi(ref.read(dioProvider)));

class AuthApi {
  AuthApi(this._dio);
  final Dio _dio;

  Future<FleetSession> login(LoginRequest request) {
    if (request.isEmailLogin) {
      return _staffLogin(request);
    }
    return _driverLogin(request);
  }

  /// Extra headroom for login on high-latency cellular → Azure/sslip.
  static Options get _loginOptions => Options(
        connectTimeout: const Duration(seconds: 40),
        receiveTimeout: const Duration(seconds: 60),
        sendTimeout: const Duration(seconds: 40),
      );

  Future<FleetSession> _staffLogin(LoginRequest request) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.staffLogin,
      data: request.toStaffJson(),
      options: _loginOptions,
    );
    _checkPasswordChangeRequired(res.data);
    final data = _unwrapLoginData(res.data);
    final session = FleetSession.fromStaffJson(data);
    _ensureSessionTokens(session, res.data);
    return session;
  }

  Future<FleetSession> _driverLogin(LoginRequest request) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.driverLogin,
      data: request.toDriverJson(),
      options: _loginOptions,
    );
    final body = res.data;
    _checkPasswordChangeRequired(body);
    if (ApiResponseParser.isExplicitFailure(body) &&
        ApiResponseParser.codeOf(body) == CompanyCodeRequiredException.code) {
      final message = ApiResponseParser.messageOf(body);
      throw message == null
          ? const CompanyCodeRequiredException()
          : CompanyCodeRequiredException(message);
    }
    final data = _unwrapLoginData(res.data);
    final session = FleetSession.fromDriverJson(data);
    _ensureSessionTokens(session, res.data);
    return session;
  }

  /// Ends the server session named by the access token (the Bearer is added
  /// by the auth header interceptor). Short timeouts so sign-out never hangs.
  Future<void> logout() async {
    try {
      await _dio.post<dynamic>(
        ApiEndpoints.logout,
        options: Options(
          connectTimeout: const Duration(seconds: 6),
          sendTimeout: const Duration(seconds: 6),
          receiveTimeout: const Duration(seconds: 6),
          extra: {'noRetry': true},
        ),
      );
    } catch (_) {
      // Ignore logout errors — local session is cleared regardless
    }
  }

  /// Returns optional debugToken when PortalAuth:DevMode is enabled on the API.
  Future<String?> forgotPassword(String phone) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.driverForgotPassword,
      data: {'phone': phone.trim()},
    );
    final body = res.data;
    if (body == null) throw const UnknownException('Empty response');
    ApiResponseParser.ensureSuccess(body);
    final data = body['data'] ?? body['Data'];
    if (data is Map<String, dynamic>) {
      return data['debugToken']?.toString();
    }
    if (data is Map) {
      return Map<String, dynamic>.from(data)['debugToken']?.toString();
    }
    return null;
  }

  Future<void> resetPassword(
      {required String token, required String newPassword}) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.driverResetPassword,
      data: {'token': token.trim(), 'newPassword': newPassword},
    );
    final body = res.data;
    if (body == null) throw const UnknownException('Empty response');
    ApiResponseParser.ensureSuccess(body);
  }

  Future<CompanyContext?> fetchCompanyContext() async {
    try {
      final res =
          await _dio.get<Map<String, dynamic>>(ApiEndpoints.companyContext);
      final data = ApiResponseParser.requireDataMap(res.data);
      return CompanyContext.fromJson(data);
    } catch (_) {
      try {
        final res = await _dio.get<Map<String, dynamic>>(
          ApiEndpoints.companyContextAlias,
        );
        final data = ApiResponseParser.requireDataMap(res.data);
        return CompanyContext.fromJson(data);
      } catch (_) {
        return null;
      }
    }
  }

  Future<void> setStaffPassword(
      {required String ticket, required String newPassword}) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.staffResetPassword,
      data: {'token': ticket.trim(), 'newPassword': newPassword},
    );
    final body = res.data;
    if (body == null) throw const UnknownException('Empty response');
    ApiResponseParser.ensureSuccess(body);
  }

  void _checkPasswordChangeRequired(Map<String, dynamic>? body) {
    if (body == null) return;
    if (!ApiResponseParser.isExplicitFailure(body)) return;
    if (ApiResponseParser.codeOf(body) != PasswordChangeRequiredException.code) return;
    final dataMap = body['data'] ?? body['Data'];
    if (dataMap is Map<String, dynamic>) {
      final ticket = dataMap['passwordChangeTicket']?.toString() ?? '';
      if (ticket.isNotEmpty) {
        throw PasswordChangeRequiredException(ticket);
      }
    }
  }

  /// FailResponse often returns HTTP 200 with `success:false` and `data:null`.
  /// Never treat the envelope itself as session JSON.
  Map<String, dynamic> _unwrapLoginData(Map<String, dynamic>? body) {
    return ApiResponseParser.requireDataMap(
      body,
      fallbackMessage: 'Login failed',
    );
  }

  void _ensureSessionTokens(FleetSession session, Map<String, dynamic>? body) {
    if (session.accessToken.trim().isEmpty ||
        session.refreshToken.trim().isEmpty) {
      throw ValidationException(
        ApiResponseParser.messageOf(body) ?? 'Login failed',
      );
    }
  }
}
