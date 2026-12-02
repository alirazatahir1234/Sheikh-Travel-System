import { Component, OnInit } from '@angular/core';
import { MatTableDataSource } from '@angular/material/table';
import { FuelManagementService } from '../../../core/services/fuel-management.service';
import { FuelConsumptionRecord } from '../../../core/models/fuel-management.model';

@Component({
  standalone: false,
  selector: 'app-fuel-reports',
  templateUrl: './fuel-reports.component.html',
  styleUrls: ['./fuel-reports.component.scss']
})
export class FuelReportsComponent implements OnInit {
  dataSource = new MatTableDataSource<FuelConsumptionRecord>([]);
  displayedColumns = ['periodStart', 'vehicle', 'driver', 'consumed', 'distance', 'kmPerLiter', 'litersPer100Km', 'method'];
  loading = true;
  periodType = 'Daily';

  constructor(private fuelService: FuelManagementService) {}

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading = true;
    this.fuelService.getConsumptionReport(undefined, undefined, this.periodType).subscribe({
      next: records => { this.dataSource.data = records; this.loading = false; },
      error: () => this.loading = false
    });
  }
}
