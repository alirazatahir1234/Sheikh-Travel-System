import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';

/**
 * /fleet-v2 — the redesigned Vehicles · Drivers · Assignments screens, mounted full-screen from
 * app-routing.module.ts (authGuard + Vehicle.View). Pages read :id / :tab / ?query via core/route-signals.
 */
export const FLEET_V2_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./layout/fleet-shell.component').then((m) => m.FleetShellComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'vehicles' },
      { path: 'alerts', title: 'Alerts · SheikhGo Nexus', loadComponent: () => import('./vehicles/groups-compliance.pages').then((m) => m.AlertsPage) },

      /* ---------- vehicles ---------- */
      {
        path: 'vehicles',
        canActivate: [permissionGuard],
        data: { permissions: ['Vehicle.View'] },
        loadComponent: () => import('./vehicles/vehicles-layout.component').then((m) => m.VehiclesLayoutComponent),
        children: [
          { path: '', title: 'Vehicles · Live map', loadComponent: () => import('./vehicles/live-map.page').then((m) => m.LiveMapPage) },
          { path: 'register', title: 'Vehicles · Register', loadComponent: () => import('./vehicles/register.page').then((m) => m.RegisterPage) },
          { path: 'groups', title: 'Vehicles · Groups & tags', loadComponent: () => import('./vehicles/groups-compliance.pages').then((m) => m.GroupsPage) },
          { path: 'compliance', title: 'Vehicles · Documents & compliance', loadComponent: () => import('./vehicles/groups-compliance.pages').then((m) => m.CompliancePage) },
        ],
      },
      { path: 'vehicles/:id/:tab', canActivate: [permissionGuard], data: { permissions: ['Vehicle.View'] }, title: 'Vehicle · SheikhGo Nexus', loadComponent: () => import('./vehicles/vehicle-detail.page').then((m) => m.VehicleDetailPage) },
      { path: 'vehicles/:id', canActivate: [permissionGuard], data: { permissions: ['Vehicle.View'] }, title: 'Vehicle · SheikhGo Nexus', loadComponent: () => import('./vehicles/vehicle-detail.page').then((m) => m.VehicleDetailPage) },

      /* ---------- service (maintenance redesign) ---------- */
      {
        path: 'service',
        canActivate: [permissionGuard],
        data: { permissions: ['Maintenance.View'] },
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
      { path: 'service/vehicles/:id', canActivate: [permissionGuard], data: { permissions: ['Maintenance.View'] }, title: 'Vehicle health · SheikhGo Nexus', loadComponent: () => import('./service/vehicle-health.page').then((m) => m.ServiceVehicleHealthPage) },
      { path: 'service/work-orders/:id', canActivate: [permissionGuard], data: { permissions: ['Maintenance.View'] }, title: 'Work order · SheikhGo Nexus', loadComponent: () => import('./service/work-order.page').then((m) => m.ServiceWorkOrderPage) },

      /* ---------- drivers ---------- */
      {
        path: 'drivers',
        canActivate: [permissionGuard],
        data: { permissions: ['Driver.View'] },
        loadComponent: () => import('./drivers/drivers-layout.component').then((m) => m.DriversLayoutComponent),
        children: [
          { path: '', title: 'Drivers · Roster', loadComponent: () => import('./drivers/roster.page').then((m) => m.RosterPage) },
          { path: 'duty', title: 'Drivers · Duty board', loadComponent: () => import('./drivers/driver-tabs.pages').then((m) => m.DutyBoardPage) },
          { path: 'safety', title: 'Drivers · Safety & events', loadComponent: () => import('./drivers/driver-tabs.pages').then((m) => m.SafetyPage) },
          { path: 'licenses', title: 'Drivers · Licenses & documents', loadComponent: () => import('./drivers/driver-tabs.pages').then((m) => m.LicensesPage) },
          { path: 'verification', title: 'Drivers · Verification queue', loadComponent: () => import('./drivers/driver-tabs.pages').then((m) => m.VerificationPage) },
        ],
      },
      { path: 'drivers/:id/:tab', canActivate: [permissionGuard], data: { permissions: ['Driver.View'] }, title: 'Driver · SheikhGo Nexus', loadComponent: () => import('./drivers/driver-detail.page').then((m) => m.DriverDetailPage) },
      { path: 'drivers/:id', canActivate: [permissionGuard], data: { permissions: ['Driver.View'] }, title: 'Driver · SheikhGo Nexus', loadComponent: () => import('./drivers/driver-detail.page').then((m) => m.DriverDetailPage) },

      /* ---------- assignments ---------- */
      {
        path: 'assignments',
        canActivate: [permissionGuard],
        data: { permissions: ['Driver.View'] },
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
