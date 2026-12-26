import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { SharedModule } from '../../shared/shared.module';
import { FuelDashboardComponent } from './fuel-dashboard/fuel-dashboard.component';
import { FuelSensorsComponent } from './fuel-sensors/fuel-sensors.component';
import { FuelRefillEventsComponent } from './fuel-refill-events/fuel-refill-events.component';
import { FuelTheftAlertsComponent } from './fuel-theft-alerts/fuel-theft-alerts.component';
import { FuelReportsComponent } from './fuel-reports/fuel-reports.component';
import { FuelConfigComponent } from './fuel-config/fuel-config.component';
import { FuelVehicleHistoryComponent } from './fuel-vehicle-history/fuel-vehicle-history.component';
import { UiChartComponent } from '../../shared/components/ui/chart/ui-chart.component';
import { UiEmptyStateComponent } from '../../shared/components/ui/empty-state/ui-empty-state.component';
import { permissionGuard } from '../../core/guards/permission.guard';

const routes: Routes = [
  { path: '', component: FuelDashboardComponent },
  { path: 'sensors', component: FuelSensorsComponent,
    canActivate: [permissionGuard], data: { permissions: ['FuelSensor.View'] } },
  { path: 'refill-events', component: FuelRefillEventsComponent },
  { path: 'alerts', component: FuelTheftAlertsComponent },
  { path: 'reports', component: FuelReportsComponent },
  { path: 'vehicles/:vehicleId/history', component: FuelVehicleHistoryComponent,
    canActivate: [permissionGuard], data: { permissions: ['Fuel.View'] } },
  { path: 'config', component: FuelConfigComponent,
    canActivate: [permissionGuard], data: { permissions: ['FuelConfig.Manage'] } }
];

@NgModule({
  declarations: [
    FuelDashboardComponent,
    FuelSensorsComponent,
    FuelRefillEventsComponent,
    FuelTheftAlertsComponent,
    FuelReportsComponent,
    FuelConfigComponent,
    FuelVehicleHistoryComponent
  ],
  imports: [SharedModule, UiChartComponent, UiEmptyStateComponent, RouterModule.forChild(routes)]
})
export class FuelManagementModule {}
