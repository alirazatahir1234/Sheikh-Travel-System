import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';

/*
 * The fleet screens, inside the ERP layout at the addresses the sidebar menu (from the database) and the rest
 * of the ERP already use: /vehicles and /drivers (app-routing.module.ts guards them with Vehicle.View and
 * Driver.View) and /fleet/assignments (Vehicle.View). Pages read :id / :tab / ?query via core/route-signals.
 * The old pages' sub-addresses redirect here, and so does the earlier /fleet-v2 preview.
 */

const host = () => import('./layout/fleet-host.component').then((m) => m.FleetHostComponent);

export const VEHICLE_ROUTES: Routes = [
  {
    path: '',
    loadComponent: host,
    children: [
      // the old register wizard (Add vehicle opens on the register) and edit page
      { path: 'new', pathMatch: 'full', redirectTo: () => inject(Router).createUrlTree(['/vehicles', 'register'], { queryParams: { add: 1 } }) },
      { path: ':id/edit', pathMatch: 'full', redirectTo: ({ params }) => inject(Router).createUrlTree(['/vehicles', params['id']], { queryParams: { edit: 1 } }) },
      {
        path: '',
        loadComponent: () => import('./vehicles/vehicles-layout.component').then((m) => m.VehiclesLayoutComponent),
        children: [
          { path: '', pathMatch: 'full', title: 'Vehicles · Live map', loadComponent: () => import('./vehicles/live-map.page').then((m) => m.LiveMapPage) },
          { path: 'register', title: 'Vehicles · Register', loadComponent: () => import('./vehicles/register.page').then((m) => m.RegisterPage) },
          { path: 'groups', title: 'Vehicles · Groups & tags', loadComponent: () => import('./vehicles/groups-compliance.pages').then((m) => m.GroupsPage) },
          { path: 'compliance', title: 'Vehicles · Documents & compliance', loadComponent: () => import('./vehicles/groups-compliance.pages').then((m) => m.CompliancePage) },
          { path: 'alerts', title: 'Vehicles · Alerts', loadComponent: () => import('./vehicles/groups-compliance.pages').then((m) => m.AlertsPage) },
        ],
      },
      { path: ':id/:tab', title: 'Vehicle · SheikhGo Nexus', loadComponent: () => import('./vehicles/vehicle-detail.page').then((m) => m.VehicleDetailPage) },
      { path: ':id', title: 'Vehicle · SheikhGo Nexus', loadComponent: () => import('./vehicles/vehicle-detail.page').then((m) => m.VehicleDetailPage) },
    ],
  },
];

export const DRIVER_ROUTES: Routes = [
  {
    path: '',
    loadComponent: host,
    children: [
      // the old register wizard, edit and verify pages
      { path: 'new', pathMatch: 'full', redirectTo: () => inject(Router).createUrlTree(['/drivers'], { queryParams: { add: 1 } }) },
      { path: ':id/edit', pathMatch: 'full', redirectTo: ({ params }) => inject(Router).createUrlTree(['/drivers', params['id']], { queryParams: { edit: 1 } }) },
      { path: ':id/verify', pathMatch: 'full', redirectTo: ':id/documents' },
      {
        path: '',
        loadComponent: () => import('./drivers/drivers-layout.component').then((m) => m.DriversLayoutComponent),
        children: [
          { path: '', pathMatch: 'full', title: 'Drivers · Roster', loadComponent: () => import('./drivers/roster.page').then((m) => m.RosterPage) },
          { path: 'duty', title: 'Drivers · Duty board', loadComponent: () => import('./drivers/driver-tabs.pages').then((m) => m.DutyBoardPage) },
          { path: 'safety', title: 'Drivers · Safety & events', loadComponent: () => import('./drivers/driver-tabs.pages').then((m) => m.SafetyPage) },
          { path: 'licenses', title: 'Drivers · Licenses & documents', loadComponent: () => import('./drivers/driver-tabs.pages').then((m) => m.LicensesPage) },
          { path: 'verification', title: 'Drivers · Verification queue', loadComponent: () => import('./drivers/driver-tabs.pages').then((m) => m.VerificationPage) },
          { path: 'client-ratings', title: 'Drivers · Client ratings', loadComponent: () => import('./drivers/client-ratings/driver-client-ratings-page.component').then((m) => m.DriverClientRatingsPageComponent) },
        ],
      },
      { path: ':id/tracking', loadComponent: () => import('./drivers/tracking-redirect/driver-tracking-redirect.component').then((m) => m.DriverTrackingRedirectComponent) },
      { path: ':id/:tab', title: 'Driver · SheikhGo Nexus', loadComponent: () => import('./drivers/driver-detail.page').then((m) => m.DriverDetailPage) },
      { path: ':id', title: 'Driver · SheikhGo Nexus', loadComponent: () => import('./drivers/driver-detail.page').then((m) => m.DriverDetailPage) },
    ],
  },
];

export const ASSIGNMENT_ROUTES: Routes = [
  {
    path: '',
    loadComponent: host,
    children: [
      // the old assignment calendar
      { path: 'calendar', pathMatch: 'full', redirectTo: '' },
      {
        path: '',
        loadComponent: () => import('./assignments/assignments-layout.component').then((m) => m.AssignmentsLayoutComponent),
        children: [
          { path: 'list', title: 'Assignments · List', data: { tab: 'list' }, loadComponent: () => import('./assignments/assignment-list.page').then((m) => m.AssignmentListPage) },
          { path: 'approvals', title: 'Assignments · Approvals', data: { tab: 'approvals' }, loadComponent: () => import('./assignments/assignment-list.page').then((m) => m.AssignmentListPage) },
          { path: 'handovers', title: 'Assignments · Handovers & returns', data: { tab: 'handovers' }, loadComponent: () => import('./assignments/assignment-list.page').then((m) => m.AssignmentListPage) },
          { path: 'history', title: 'Assignments · History', data: { tab: 'history' }, loadComponent: () => import('./assignments/assignment-list.page').then((m) => m.AssignmentListPage) },
          {
            path: '',
            title: 'Assignments · Timeline',
            loadComponent: () => import('./assignments/timeline.page').then((m) => m.TimelinePage),
            children: [
              { path: 'new', title: 'New assignment', loadComponent: () => import('./assignments/new-assignment.drawer').then((m) => m.NewAssignmentDrawer) },
              { path: ':id', title: 'Assignment', loadComponent: () => import('./assignments/assignment-detail.drawer').then((m) => m.AssignmentDetailDrawer) },
            ],
          },
        ],
      },
    ],
  },
];

/**
 * Service (maintenance redesign) at /fleet/service, inside the ERP layout like the screens above
 * (app-routing.module.ts mounts it before /fleet and guards it with Maintenance.View).
 */
export const SERVICE_ROUTES: Routes = [
  {
    path: '',
    loadComponent: host,
    children: [
      {
        path: '',
        loadComponent: () => import('./service/service-layout.component').then((m) => m.ServiceLayoutComponent),
        children: [
          { path: '', title: 'Service · Overview', loadComponent: () => import('./service/command-center.page').then((m) => m.ServiceCommandCenterPage) },
          { path: 'work-orders', title: 'Service · Work orders', loadComponent: () => import('./service/work-orders.page').then((m) => m.ServiceWorkOrdersPage) },
          { path: 'requests', title: 'Service · Requests', loadComponent: () => import('./service/requests.page').then((m) => m.ServiceRequestsPage) },
          { path: 'programs', title: 'Service · Schedules', loadComponent: () => import('./service/programs.page').then((m) => m.ServiceProgramsPage) },
          { path: 'predictions', title: 'Service · AI predictions', loadComponent: () => import('./service/predictions.page').then((m) => m.ServicePredictionsPage) },
          { path: 'settings', title: 'Service · Settings', loadComponent: () => import('./service/settings.page').then((m) => m.ServiceSettingsPage) },
        ],
      },
      { path: 'vehicles/:id', title: 'Vehicle health · SheikhGo Nexus', loadComponent: () => import('./service/vehicle-health.page').then((m) => m.ServiceVehicleHealthPage) },
      { path: 'work-orders/:id', title: 'Work order · SheikhGo Nexus', loadComponent: () => import('./service/work-order.page').then((m) => m.ServiceWorkOrderPage) },
    ],
  },
];

/** Where an address of the earlier /fleet-v2 preview lives now (segments after /fleet-v2). */
export function fleetV2Target(segments: string[]): string[] {
  const [first, ...rest] = segments;
  if (first === 'drivers') return ['/drivers', ...rest];
  if (first === 'assignments') return ['/fleet/assignments', ...rest];
  if (first === 'alerts') return ['/vehicles', 'alerts'];
  if (first === 'vehicles') return ['/vehicles', ...rest];
  if (first === 'service') return ['/fleet/service', ...rest];
  return ['/vehicles'];
}

/** /fleet-v2/** → the same screen at its address in the ERP layout, query string kept. */
export const FLEET_V2_REDIRECTS: Routes = [
  {
    path: '**',
    redirectTo: ({ url, queryParams }) => inject(Router).createUrlTree(fleetV2Target(url.map((s) => s.path)), { queryParams }),
  },
];
