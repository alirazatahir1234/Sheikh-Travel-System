import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Route, Router, RouterOutlet, Routes, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ASSIGNMENT_ROUTES, DRIVER_ROUTES, FLEET_V2_REDIRECTS, SERVICE_ROUTES, VEHICLE_ROUTES, fleetV2Target } from './fleet.routes';

/** Stands in for every page and layout, so the real route tables (paths, order, redirects) are what is tested. */
@Component({ selector: 'sg-stub', imports: [RouterOutlet], template: '<router-outlet />' })
class StubComponent {}

function stubbed(routes: Routes): Routes {
  return routes.map((r): Route => ({
    ...r,
    ...(r.loadComponent ? { loadComponent: () => Promise.resolve(StubComponent) } : {}),
    ...(r.children ? { children: stubbed(r.children) } : {}),
  }));
}

/** The app's mount points, as in app-routing.module.ts (/fleet/assignments before the rest of /fleet). */
const APP: Routes = [
  { path: 'fleet-v2', children: stubbed(FLEET_V2_REDIRECTS) },
  { path: 'fleet/assignments', children: stubbed(ASSIGNMENT_ROUTES) },
  { path: 'fleet/service', children: stubbed(SERVICE_ROUTES) },
  { path: 'fleet', children: [{ path: '**', component: StubComponent, title: 'Fleet management' }] },
  { path: 'vehicles', children: stubbed(VEHICLE_ROUTES) },
  { path: 'drivers', children: stubbed(DRIVER_ROUTES) },
];

describe('fleet routes (fleet-v2 at the old Vehicles, Drivers and Assignments addresses)', () => {
  let harness: RouterTestingHarness;
  let router: Router;

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: [provideRouter(APP)] });
    harness = await RouterTestingHarness.create();
    router = TestBed.inject(Router);
  });

  /** The URL after redirects, and the title of the screen that opened. */
  async function open(url: string): Promise<{ url: string; screen: unknown }> {
    await harness.navigateByUrl(url);
    let leaf = router.routerState.snapshot.root;
    while (leaf.firstChild) leaf = leaf.firstChild;
    return { url: router.url, screen: leaf.routeConfig?.title };
  }

  it('opens the fleet screens at the addresses the menu uses', async () => {
    expect(await open('/vehicles')).toEqual({ url: '/vehicles', screen: 'Vehicles · Live map' });
    expect(await open('/vehicles/register')).toEqual({ url: '/vehicles/register', screen: 'Vehicles · Register' });
    expect(await open('/vehicles/alerts')).toEqual({ url: '/vehicles/alerts', screen: 'Vehicles · Alerts' });
    expect(await open('/vehicles/42')).toEqual({ url: '/vehicles/42', screen: 'Vehicle · SheikhGo Nexus' });
    expect(await open('/vehicles/42/documents')).toEqual({ url: '/vehicles/42/documents', screen: 'Vehicle · SheikhGo Nexus' });
    expect(await open('/drivers')).toEqual({ url: '/drivers', screen: 'Drivers · Roster' });
    expect(await open('/drivers/client-ratings')).toEqual({ url: '/drivers/client-ratings', screen: 'Drivers · Client ratings' });
    expect(await open('/drivers/7')).toEqual({ url: '/drivers/7', screen: 'Driver · SheikhGo Nexus' });
    expect(await open('/fleet/assignments')).toEqual({ url: '/fleet/assignments', screen: 'Assignments · Timeline' });
    expect(await open('/fleet/assignments/list')).toEqual({ url: '/fleet/assignments/list', screen: 'Assignments · List' });
    expect(await open('/fleet/assignments/12')).toEqual({ url: '/fleet/assignments/12', screen: 'Assignment' });
  });

  it('opens the Service (maintenance) screens at /fleet/service, before the rest of fleet management', async () => {
    expect(await open('/fleet/service')).toEqual({ url: '/fleet/service', screen: 'Service · Overview' });
    expect(await open('/fleet/service/work-orders')).toEqual({ url: '/fleet/service/work-orders', screen: 'Service · Work orders' });
    expect(await open('/fleet/service/programs')).toEqual({ url: '/fleet/service/programs', screen: 'Service · Schedules' });
    expect(await open('/fleet/service/work-orders/42')).toEqual({ url: '/fleet/service/work-orders/42', screen: 'Work order · SheikhGo Nexus' });
    expect(await open('/fleet/service/vehicles/42')).toEqual({ url: '/fleet/service/vehicles/42', screen: 'Vehicle health · SheikhGo Nexus' });
  });

  it('sends the old pages\' addresses to the fleet screens that replaced them', async () => {
    expect((await open('/vehicles/new')).url).toBe('/vehicles/register?add=1');
    expect((await open('/vehicles/42/edit')).url).toBe('/vehicles/42?edit=1');
    expect((await open('/drivers/new')).url).toBe('/drivers?add=1');
    expect((await open('/drivers/7/edit')).url).toBe('/drivers/7?edit=1');
    expect((await open('/drivers/7/verify')).url).toBe('/drivers/7/documents');
    expect((await open('/fleet/assignments/calendar')).url).toBe('/fleet/assignments');
  });

  it('keeps the old driver tracking link and leaves the rest of fleet management alone', async () => {
    expect((await open('/drivers/7/tracking')).screen).toBeUndefined(); // the redirect component to GPS tracking
    expect(router.url).toBe('/drivers/7/tracking');
    expect(await open('/fleet/maintenance')).toEqual({ url: '/fleet/maintenance', screen: 'Fleet management' });
  });

  it('redirects the earlier /fleet-v2 preview to the same screen, query string kept', async () => {
    expect((await open('/fleet-v2')).url).toBe('/vehicles');
    expect((await open('/fleet-v2/vehicles/register')).url).toBe('/vehicles/register');
    expect((await open('/fleet-v2/vehicles/42/trips')).url).toBe('/vehicles/42/trips');
    expect((await open('/fleet-v2/drivers/verification')).url).toBe('/drivers/verification');
    expect((await open('/fleet-v2/assignments/new?vehicleId=42')).url).toBe('/fleet/assignments/new?vehicleId=42');
    expect((await open('/fleet-v2/alerts')).url).toBe('/vehicles/alerts');
    expect((await open('/fleet-v2/service/work-orders/42')).url).toBe('/fleet/service/work-orders/42');
  });

  it('maps each /fleet-v2 section to its new address', () => {
    expect(fleetV2Target([])).toEqual(['/vehicles']);
    expect(fleetV2Target(['drivers', '7', 'documents'])).toEqual(['/drivers', '7', 'documents']);
    expect(fleetV2Target(['assignments', 'history'])).toEqual(['/fleet/assignments', 'history']);
    expect(fleetV2Target(['service', 'programs'])).toEqual(['/fleet/service', 'programs']);
    expect(fleetV2Target(['unknown'])).toEqual(['/vehicles']);
  });
});
