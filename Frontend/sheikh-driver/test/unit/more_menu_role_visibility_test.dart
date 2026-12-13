import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/navigation/fleet_nav_config.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';

/// Permission sets mirror Backend TenantRolePermissionTemplates (only the
/// codes the mobile More menu reads).
const _fleetManagerPerms = [
  'Platform.Dashboard.View',
  'Trip.View',
  'Vehicle.View',
  'Driver.View',
  'GPS.View',
  'Fuel.View',
  'Maintenance.View',
  'Report.View',
  'Ai.View',
  'Invoice.View',
  'Notification.View',
];
const _driverManagerPerms = [
  'Platform.Dashboard.View',
  'Driver.View',
  'Vehicle.View',
  'GPS.View',
  'Trip.View',
  'Report.View',
  'Notification.View',
];
const _dispatcherPerms = [
  'Platform.Dashboard.View',
  'Booking.View',
  'Trip.View',
  'Vehicle.View',
  'Driver.View',
  'GPS.View',
  'Ai.View',
  'Notification.View',
];
const _accountantPerms = [
  'Platform.Dashboard.View',
  'Payment.View',
  'Invoice.View',
  'Invoice.Manage',
  'Settlement.View',
  'Report.View',
  'Fuel.View',
  'Maintenance.View',
  'Notification.View',
];

CompanyContext _aiEntitled() => const CompanyContext(
      companyId: 1,
      tenantId: 1,
      companyName: 'Test Co',
      modules: [CompanyModule(moduleCode: 'AI', name: 'AI Assistant')],
    );

List<String> _more(String role, List<String> perms, {bool ai = true}) {
  final session = FleetSession(
    accessToken: 't',
    refreshToken: 'r',
    userId: 1,
    tenantId: 1,
    displayName: 'Test',
    roles: [role],
    permissions: perms,
    authMode: AuthMode.staff,
    companyContext: ai ? _aiEntitled() : null,
  );
  return FleetNavConfig.visibleMoreEntries(session)
      .map((e) => e.route)
      .toList();
}

void main() {
  test('FLEET_MANAGER does not see Finance or booking/owner-only entries', () {
    final routes = _more(FleetRole.fleetManager, _fleetManagerPerms);
    expect(routes, isNot(contains('/finance')));
    expect(routes, isNot(contains('/bookings')));
    expect(routes, isNot(contains('/earnings')));
    expect(routes, isNot(contains('/gps/commands')));
    expect(routes, contains('/more/reports'));
    expect(routes, contains('/fuel'));
    expect(routes, contains('/ai'));
  });

  test('DRIVER_MANAGER does not see Finance, Fuel or Bookings', () {
    final routes = _more(FleetRole.driverManager, _driverManagerPerms);
    expect(routes, isNot(contains('/finance')));
    expect(routes, isNot(contains('/fuel')));
    expect(routes, isNot(contains('/bookings')));
    expect(routes, isNot(contains('/ai')));
    expect(routes, contains('/more/reports'));
    expect(routes, contains('/alerts'));
  });

  test('DISPATCHER sees bookings/trips but not AI, Finance, Fuel, Reports', () {
    final routes = _more(FleetRole.dispatcher, _dispatcherPerms);
    expect(routes, contains('/bookings'));
    expect(routes, contains('/trips'));
    expect(routes, isNot(contains('/ai')));
    expect(routes, isNot(contains('/finance')));
    expect(routes, isNot(contains('/fuel')));
    expect(routes, isNot(contains('/more/reports')));
  });

  test('ACCOUNTANT sees money screens only, no fleet/GPS entries', () {
    final session = FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: 1,
      tenantId: 1,
      displayName: 'Test',
      roles: const [FleetRole.accountant],
      permissions: _accountantPerms,
      authMode: AuthMode.staff,
    );
    expect(session.canSeeFinanceTab, isTrue);
    final routes =
        FleetNavConfig.visibleMoreEntries(session).map((e) => e.route).toList();
    expect(routes, isNot(contains('/bookings')));
    expect(routes, isNot(contains('/alerts')));
    expect(routes, isNot(contains('/documents')));
    expect(routes.where((r) => r.startsWith('/gps/')), isEmpty);
  });

  test('GPS commands tile is SUPER_ADMIN only', () {
    const ownerLike = ['GPS.View', 'Fuel.View', 'Trip.View', 'Report.View'];
    expect(_more(FleetRole.superAdmin, ownerLike), contains('/gps/commands'));
    expect(_more(FleetRole.tenantAdmin, ownerLike),
        isNot(contains('/gps/commands')));
    expect(_more(FleetRole.owner, ownerLike), isNot(contains('/gps/commands')));
  });

  test('OWNER menu has no duplicate Fuel / Trips tiles but keeps GPS tiles',
      () {
    const ownerPerms = [
      'GPS.View',
      'Fuel.View',
      'Trip.View',
      'Report.View',
      'Booking.View',
      'Settlement.View'
    ];
    final routes = _more(FleetRole.owner, ownerPerms);
    expect(routes, isNot(contains('/fuel')));
    expect(routes, isNot(contains('/trips')));
    expect(routes, contains('/gps/fuel'));
    expect(routes, contains('/gps/trips'));
    expect(routes, contains('/gps/geofences'));
    expect(routes.toSet().length, routes.length);
  });
}
