// Only the anonymous auth endpoints go out without the Bearer. Logout and
// /auth/me need it: logout revokes the session named by the token.
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/api/api_endpoints.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';

void main() {
  bool anonymous(String path, [String method = 'POST']) =>
      isAnonymousAuthRequest(RequestOptions(path: path, method: method));

  test('login, refresh and driver password reset are anonymous', () {
    expect(anonymous(ApiEndpoints.staffLogin), isTrue);
    expect(anonymous(ApiEndpoints.refreshToken), isTrue);
    expect(anonymous(ApiEndpoints.driverLogin), isTrue);
    expect(anonymous(ApiEndpoints.driverForgotPassword), isTrue);
    expect(anonymous(ApiEndpoints.driverResetPassword), isTrue);
    expect(anonymous(ApiEndpoints.staffResetPassword), isTrue);
  });

  test('logout and /auth/me carry the Bearer', () {
    expect(anonymous(ApiEndpoints.logout), isFalse);
    expect(anonymous(ApiEndpoints.authMe, 'GET'), isFalse);
  });

  test('ordinary and sign-out endpoints carry the Bearer', () {
    expect(anonymous(ApiEndpoints.trips, 'GET'), isFalse);
    expect(anonymous(ApiEndpoints.deviceTokenUnregister), isFalse);
    expect(anonymous(ApiEndpoints.deviceToken), isFalse);
  });
}
