import { groupContainingRoute, isRouteAllowedForPrimaryRole, resolveMenu } from './menu-config';
import { TenantType } from './tenant-type';
import { NavGroup, ResolvedMenu } from './nav-models';

describe('resolveMenu Fleet Operations (travel)', () => {
  it('nests Trips and Routes under Fleet Operations for travel agency', () => {
    const menu = resolveMenu({
      tenantType: TenantType.TravelAgency,
      roles: ['SUPER_ADMIN'],
      enabledModules: ['dashboard', 'bookings', 'trips', 'routes']
    });

    const ops = menu.groups.find(g => g.id === 'operations');
    expect(ops?.items.map(i => i.id)).toEqual(['dispatch-board', 'trip-smart-assignment']);

    const fleetOps = menu.groups.find(g => g.id === 'travel-fleet-operations');
    expect(fleetOps?.label).toBe('Fleet Operations');
    expect(fleetOps?.collapsible).toBe(true);
    expect(fleetOps!.items.map(i => i.id)).toEqual(['bookings', 'trips', 'routes']);
  });

  it('shows Electric fleet under Fleet Operations when vehicles module is enabled', () => {
    const menu = resolveMenu({
      tenantType: TenantType.TravelAgency,
      roles: ['SUPER_ADMIN'],
      enabledModules: ['dashboard', 'bookings', 'trips', 'routes', 'vehicles']
    });

    const fleetOps = menu.groups.find(g => g.id === 'travel-fleet-operations');
    expect(fleetOps?.items.map(i => i.id)).toContain('ev-fleet');
  });
});

describe('isRouteAllowedForPrimaryRole', () => {
  it('leaves TravelNexus and Cargo to their own permissions, whatever the role is called', () => {
    for (const role of ['ACCOUNTANT', 'DISPATCHER', 'FLEET_MANAGER', 'TENANT_ADMIN']) {
      expect(isRouteAllowedForPrimaryRole('/travel', role)).withContext(role).toBeTrue();
      expect(isRouteAllowedForPrimaryRole('/travel/finance?tab=due', role)).withContext(role).toBeTrue();
      expect(isRouteAllowedForPrimaryRole('/cargo-clearance/shipments/5', role)).withContext(role).toBeTrue();
    }
  });

  it('does not widen fleet screens for a role that has none', () => {
    expect(isRouteAllowedForPrimaryRole('/vehicles', 'ACCOUNTANT')).toBeFalse();
    expect(isRouteAllowedForPrimaryRole('/travel-something', 'ACCOUNTANT')).toBeFalse();
  });
});

describe('groupContainingRoute', () => {
  const menu: ResolvedMenu = {
    isDriverLayout: false,
    standaloneItems: [],
    groups: [
      {
        id: 'fleet',
        label: 'Fleet Management',
        icon: 'local_shipping',
        collapsible: true,
        items: [
          { id: 'gps-tracking', label: 'Fleet Tracking', icon: 'gps_fixed', route: '/gps-tracking/live' },
          { id: 'gps-hub', label: 'GPS Hub', icon: 'gps_fixed', route: '/gps-tracking' }
        ]
      } as NavGroup,
      {
        id: 'analytics',
        label: 'Analytics',
        icon: 'bar_chart',
        collapsible: true,
        items: [
          { id: 'driver-performance', label: 'Driver Performance', icon: 'speed', route: '/gps-tracking/driver-performance' },
          { id: 'fleet-analytics', label: 'Fleet Analytics', icon: 'analytics', route: '/gps-tracking/analytics' }
        ]
      } as NavGroup
    ]
  };

  it('expands Analytics for Driver Performance (not Fleet hub prefix)', () => {
    expect(groupContainingRoute(menu, '/gps-tracking/driver-performance')).toBe('analytics');
    expect(groupContainingRoute(menu, '/gps-tracking/analytics')).toBe('analytics');
  });

  it('still maps live map to Fleet when that is the longest match', () => {
    expect(groupContainingRoute(menu, '/gps-tracking/live')).toBe('fleet');
  });
});

