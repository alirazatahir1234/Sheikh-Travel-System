import { Component, OnInit, OnDestroy } from '@angular/core';
import { Subject, interval, startWith, switchMap, takeUntil } from 'rxjs';
import { FuelManagementService } from '../../../core/services/fuel-management.service';
import { FuelDashboard, VehicleFuelStatus } from '../../../core/models/fuel-management.model';
import { StatTile } from '../../../shared/ui/ui.types';
import { formatMoney } from '../../../core/subscription/subscription.util';
import { DEFAULT_CURRENCY } from '../../../core/models/platform.model';

@Component({
  standalone: false,
  selector: 'app-fuel-dashboard',
  templateUrl: './fuel-dashboard.component.html',
  styleUrls: ['./fuel-dashboard.component.scss']
})
export class FuelDashboardComponent implements OnInit, OnDestroy {
  private destroy$ = new Subject<void>();

  dashboard: FuelDashboard | null = null;
  fleetStatus: VehicleFuelStatus[] = [];
  loading = true;

  displayedColumns = [
    'vehicle', 'driver', 'fuelLevel', 'tankCapacity', 'percentage',
    'lastUpdate', 'ignition', 'status'
  ];

  statTiles: StatTile[] = [];

  constructor(private fuelService: FuelManagementService) {}

  ngOnInit(): void {
    this.loadDashboard();

    // Auto-refresh fleet status every 30 seconds.
    interval(30_000).pipe(
      startWith(0),
      switchMap(() => this.fuelService.getFleetFuelStatus()),
      takeUntil(this.destroy$)
    ).subscribe(data => this.fleetStatus = data);
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  loadDashboard(): void {
    this.loading = true;
    this.fuelService.getDashboard().subscribe({
      next: d => {
        this.dashboard = d;
        this.statTiles = [
          { key: 'fuel-available', label: 'Total Fuel Available', value: `${d.totalFuelAvailableLiters.toFixed(0)} L`, icon: 'local_gas_station', color: 'blue' },
          { key: 'today-consumption', label: "Today's Consumption", value: `${d.todayConsumptionLiters.toFixed(1)} L`, icon: 'speed', color: 'teal' },
          { key: 'today-expenses', label: "Today's Expenses", value: formatMoney(d.todayFuelExpensesPkr, DEFAULT_CURRENCY), icon: 'payments', color: 'orange' },
          { key: 'refueling-events', label: 'Refueling Events', value: `${d.refuelingEventsThisWeek}`, icon: 'ev_station', color: 'green' },
          { key: 'theft-alerts', label: 'Theft Alerts', value: `${d.openTheftAlerts}`, icon: 'gpp_bad', color: d.openTheftAlerts > 0 ? ('rose' as const) : ('blue' as const) },
          { key: 'avg-km-litre', label: 'Avg KM/Litre', value: d.averageKmPerLiter ? `${d.averageKmPerLiter.toFixed(1)}` : '—', icon: 'trending_up', color: 'purple' }
        ];
        this.loading = false;
      },
      error: () => this.loading = false
    });
  }

  getStatusClass(status: string): string {
    switch (status) {
      case 'LowFuel': return 'status-warn';
      case 'Alert': return 'status-danger';
      case 'NoSensor': case 'NoData': return 'status-muted';
      default: return 'status-ok';
    }
  }

  getFuelBarWidth(status: VehicleFuelStatus): number {
    return status.fuelPercentage ?? 0;
  }

  getFuelBarClass(percentage: number | null | undefined): string {
    if (!percentage) return 'bar-empty';
    if (percentage < 15) return 'bar-critical';
    if (percentage < 30) return 'bar-low';
    if (percentage < 60) return 'bar-medium';
    return 'bar-full';
  }
}
