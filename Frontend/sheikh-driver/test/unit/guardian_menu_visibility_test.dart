import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/navigation/fleet_nav_config.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';

FleetSession _staff(String role, List<String> permissions) => FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: 1,
      tenantId: 1,
      displayName: 'Test',
      roles: [role],
      permissions: permissions,
      authMode: AuthMode.staff,
    );

List<String> _routes(FleetSession s) =>
    FleetNavConfig.visibleMoreEntries(s).map((e) => e.route).toList();

void main() {
  test('OWNER with Guardian.View sees Guardian AI in More', () {
    final s = _staff(FleetRole.owner, const [
      FleetPermissions.gpsView,
      FleetPermissions.guardianView,
      FleetPermissions.guardianAcknowledge,
      FleetPermissions.guardianIncidentManage,
    ]);
    expect(_routes(s), contains('/guardian-ai'));
  });

  test('GPS operator with Guardian.View sees Guardian AI', () {
    final s = _staff(FleetRole.gpsOperator, const [
      FleetPermissions.gpsView,
      FleetPermissions.guardianView,
    ]);
    expect(_routes(s), contains('/guardian-ai'));
  });

  test('roles without Guardian.View do not see the tile', () {
    final s = _staff(FleetRole.dispatcher, const [
      FleetPermissions.gpsView,
      FleetPermissions.bookingView,
    ]);
    expect(_routes(s), isNot(contains('/guardian-ai')));
  });

  test('driver never sees Guardian AI', () {
    final s = FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: 1,
      tenantId: 1,
      displayName: 'Driver',
      roles: const [FleetRole.driver],
      permissions: const [FleetPermissions.guardianView],
      authMode: AuthMode.driver,
      driverId: 9,
    );
    expect(_routes(s), isNot(contains('/guardian-ai')));
  });
}
