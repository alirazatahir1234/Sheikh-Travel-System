import { Component, OnInit } from '@angular/core';
import { MatTableDataSource } from '@angular/material/table';
import { MatDialog } from '@angular/material/dialog';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { FuelManagementService } from '../../../core/services/fuel-management.service';
import { FuelTheftAlert } from '../../../core/models/fuel-management.model';

@Component({
  standalone: false,
  selector: 'app-fuel-theft-alerts',
  templateUrl: './fuel-theft-alerts.component.html',
  styleUrls: ['./fuel-theft-alerts.component.scss']
})
export class FuelTheftAlertsComponent implements OnInit {
  dataSource = new MatTableDataSource<FuelTheftAlert>([]);
  displayedColumns = ['severity', 'eventTime', 'vehicle', 'fuelLost', 'ignition', 'alertStatus', 'actions'];
  loading = true;
  statusFilter = '';

  constructor(private fuelService: FuelManagementService, private toast: UiToastService) {}

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading = true;
    this.fuelService.getTheftAlerts(undefined, this.statusFilter || undefined).subscribe({
      next: alerts => { this.dataSource.data = alerts; this.loading = false; },
      error: () => this.loading = false
    });
  }

  resolve(alert: FuelTheftAlert, status: 'Resolved' | 'FalsePositive'): void {
    const notes = status === 'FalsePositive' ? 'Marked as false positive' : undefined;
    this.fuelService.resolveTheftAlert(alert.id, { alertStatus: status, notes }).subscribe({
      next: () => { this.toast.success(`Alert marked as ${status}.`); this.load(); },
      error: () => this.toast.error('Failed to resolve alert.')
    });
  }

  getSeverityClass(severity: string): string {
    switch (severity) {
      case 'Critical': return 'severity-critical';
      case 'High': return 'severity-high';
      case 'Medium': return 'severity-medium';
      default: return 'severity-low';
    }
  }
}
