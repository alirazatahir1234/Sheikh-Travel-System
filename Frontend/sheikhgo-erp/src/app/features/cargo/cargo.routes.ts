import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { CARGO_PERMISSIONS } from './core/cargo.models';

/** Goods transport inside the ERP layout (/cargo). The scanned code and the print pages have no sidebar: app-routing.module.ts. */
export const CARGO_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('../fleet-v2/layout/fleet-host.component').then((m) => m.FleetHostComponent),
    data: { opens: 'bilties' },
    children: [
      { path: '', pathMatch: 'full', title: 'Cargo · Bilties', loadComponent: () => import('./bilties/bilty-list.page').then((m) => m.BiltyListPage) },
      {
        path: 'new', title: 'Cargo · New bilty', canActivate: [permissionGuard], data: { permissions: [CARGO_PERMISSIONS.manage] },
        loadComponent: () => import('./bilties/new-bilty.page').then((m) => m.NewBiltyPage),
      },
      {
        path: 'load', title: 'Cargo · Load a vehicle', canActivate: [permissionGuard], data: { permissions: [CARGO_PERMISSIONS.loads] },
        loadComponent: () => import('./loads/load-vehicle.page').then((m) => m.LoadVehiclePage),
      },
      { path: 'vehicles', title: 'Cargo · Vehicles', loadComponent: () => import('./vehicles/vehicle-list.page').then((m) => m.VehicleListPage) },
      { path: 'live', title: 'Cargo · Live map', loadComponent: () => import('./loads/cargo-live.page').then((m) => m.CargoLivePage) },
      { path: ':id', title: 'Cargo · Bilty', loadComponent: () => import('./bilties/bilty-detail.page').then((m) => m.BiltyDetailPage) },
    ],
  },
];

export const CARGO_PRINT_ROUTES: Routes = [
  { path: 'bilty/:id', loadComponent: () => import('./print/print-bilty.page').then((m) => m.PrintBiltyPage) },
  { path: 'load/:id', loadComponent: () => import('./print/print-load.page').then((m) => m.PrintLoadPage) },
  { path: 'labels/:id', loadComponent: () => import('./print/print-labels.page').then((m) => m.PrintLabelsPage) },
];
