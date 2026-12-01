import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/security/device_registration_service.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';

FleetSession _session(List<String> roles, AuthMode mode) => FleetSession(
      accessToken: 'a',
      refreshToken: 'r',
      userId: 7,
      tenantId: 3,
      displayName: 'User',
      roles: roles,
      permissions: FleetPermissions.driverDefaults,
      authMode: mode,
    );

void main() {
  // POST /driver-app/devices/register is [Authorize(Roles = "Driver")]
  // (Low #6): owners and staff got a 403 on every login.
  test('driver-app logins register the phone', () {
    expect(shouldRegisterDevice(_session([FleetRole.driver], AuthMode.driver)),
        isTrue);
  });

  test('a staff login that also has the Driver role registers it', () {
    expect(
      shouldRegisterDevice(
          _session([FleetRole.driver, 'DISPATCHER'], AuthMode.staff)),
      isTrue,
    );
  });

  test('owner and staff logins without the Driver role do not', () {
    expect(shouldRegisterDevice(_session([FleetRole.owner], AuthMode.staff)),
        isFalse);
    expect(shouldRegisterDevice(_session(['DISPATCHER'], AuthMode.staff)),
        isFalse);
  });
}
