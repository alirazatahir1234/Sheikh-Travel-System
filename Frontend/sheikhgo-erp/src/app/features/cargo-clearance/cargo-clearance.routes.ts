import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { CARGO_MODULE_CODE, CARGO_PERMISSIONS } from './models/cargo-clearance.models';

const PAGES: Routes = [
  {
    path: '',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/dashboard/cargo-dashboard.component').then(m => m.CargoDashboardComponent),
    title: 'CargoClear ERP - Dashboard',
  },
  {
    path: 'importers',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/importers/cargo-importers.component').then(m => m.CargoImportersComponent),
    title: 'CargoClear ERP - Importers',
  },
  {
    path: 'shipments',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/shipments/cargo-shipments.component').then(m => m.CargoShipmentsComponent),
    title: 'CargoClear ERP - Shipments',
  },
  {
    path: 'shipments/:id',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/shipment-detail/cargo-shipment-detail.component').then(
        m => m.CargoShipmentDetailComponent
      ),
    title: 'CargoClear ERP - Shipment Details',
  },
  {
    path: 'follow-ups',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/follow-ups/cargo-follow-ups.component').then(m => m.CargoFollowUpsComponent),
    title: 'CargoClear ERP - Follow-ups',
  },
  {
    path: 'reports',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/reports/cargo-reports.component').then(m => m.CargoReportsComponent),
    title: 'CargoClear ERP - Reports',
  },
  {
    path: 'partners',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/partners/cargo-partners.component').then(m => m.CargoPartnersComponent),
    title: 'CargoClear ERP - Partners & Demurrage',
  },
  {
    path: 'warehouse',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/warehouse/cargo-warehouse.component').then(m => m.CargoWarehouseComponent),
    title: 'CargoClear ERP - Warehouse & Tracking',
  },
  {
    path: 'settings',
    canActivate: [permissionGuard],
    data: { permissions: [CARGO_PERMISSIONS.view] },
    loadComponent: () =>
      import('./pages/settings/cargo-settings.component').then(m => m.CargoSettingsComponent),
    title: 'CargoClear ERP - Settings',
  },
];

/**
 * Mounted at /cargo-clearance. Every page names the plan module, so subscriptionAccessGuard opens
 * the "not in your plan" page instead of a screen whose every API call is refused with 402.
 */
export const CARGO_CLEARANCE_ROUTES: Routes = PAGES.map(route => ({
  ...route,
  data: { ...route.data, subscriptionModule: CARGO_MODULE_CODE },
}));
