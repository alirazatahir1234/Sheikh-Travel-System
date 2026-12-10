import { isRouteAllowedForPrimaryRole, isSidebarRouteAllowedForPrimaryRole } from './menu-config';

describe('Super Admin only: Tracker Configuration and AI management', () => {
  const tenantRoles = ['TENANT_ADMIN', 'OWNER', 'GPS_OPERATOR', 'FLEET_MANAGER', 'DISPATCHER'];
  const blocked = ['/gps-tracking/devices', '/gps-tracking/devices/register', '/gps-tracking/devices/7/install', '/ai/manage', '/ai/settings'];

  it('lets Super Admin open the pages and see the sidebar links', () => {
    for (const path of [...blocked, '/ai']) {
      expect(isRouteAllowedForPrimaryRole(path, 'SUPER_ADMIN')).withContext(path).toBeTrue();
      expect(isSidebarRouteAllowedForPrimaryRole(path, 'SUPER_ADMIN')).withContext(path).toBeTrue();
    }
  });

  it('blocks the pages for company roles', () => {
    for (const role of tenantRoles) {
      for (const path of blocked) {
        expect(isRouteAllowedForPrimaryRole(path, role)).withContext(`${role} ${path}`).toBeFalse();
      }
    }
  });

  it('hides the AI Management sidebar link for company roles but keeps the /ai workspace open', () => {
    // GPS_OPERATOR is left out: its role domain never included /ai.
    for (const role of ['TENANT_ADMIN', 'OWNER', 'FLEET_MANAGER', 'DISPATCHER']) {
      expect(isSidebarRouteAllowedForPrimaryRole('/ai', role)).withContext(role).toBeFalse();
      expect(isRouteAllowedForPrimaryRole('/ai', role)).withContext(role).toBeTrue();
    }
  });

  it('still shows the other GPS pages to company roles', () => {
    expect(isSidebarRouteAllowedForPrimaryRole('/gps-tracking/live', 'TENANT_ADMIN')).toBeTrue();
    expect(isSidebarRouteAllowedForPrimaryRole('/gps-tracking/geofences', 'GPS_OPERATOR')).toBeTrue();
  });
});
