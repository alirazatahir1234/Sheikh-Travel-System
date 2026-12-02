import { Component, OnInit } from '@angular/core';
import { MatTableDataSource } from '@angular/material/table';
import { FuelManagementService } from '../../../core/services/fuel-management.service';
import { FuelRefillEvent } from '../../../core/models/fuel-management.model';

@Component({
  standalone: false,
  selector: 'app-fuel-refill-events',
  templateUrl: './fuel-refill-events.component.html',
  styleUrls: ['./fuel-refill-events.component.scss']
})
export class FuelRefillEventsComponent implements OnInit {
  dataSource = new MatTableDataSource<FuelRefillEvent>([]);
  displayedColumns = ['eventTime', 'vehicle', 'previousLevel', 'fuelAdded', 'newLevel', 'detection', 'verification', 'location'];
  loading = true;

  constructor(private fuelService: FuelManagementService) {}

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading = true;
    this.fuelService.getRefillEvents().subscribe({
      next: events => { this.dataSource.data = events; this.loading = false; },
      error: () => this.loading = false
    });
  }
}
