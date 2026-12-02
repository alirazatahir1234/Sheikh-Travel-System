import { Component, OnInit } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatTableDataSource } from '@angular/material/table';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { FuelManagementService } from '../../../core/services/fuel-management.service';
import { FuelSensor, FuelSensorType, RegisterFuelSensorRequest } from '../../../core/models/fuel-management.model';
import { VehicleService } from '../../../core/services/vehicle.service';

@Component({
  standalone: false,
  selector: 'app-fuel-sensors',
  templateUrl: './fuel-sensors.component.html',
  styleUrls: ['./fuel-sensors.component.scss']
})
export class FuelSensorsComponent implements OnInit {
  dataSource = new MatTableDataSource<FuelSensor>([]);
  displayedColumns = ['vehicle', 'sensorType', 'tankCapacity', 'voltage', 'latestReading', 'installedAt', 'status', 'actions'];
  loading = true;
  showRegisterForm = false;

  // Register form fields
  vehicles: { id: number; name: string; registration: string }[] = [];
  newSensor: RegisterFuelSensorRequest = {
    vehicleId: 0, sensorType: 'Analog', tankCapacityLiters: 0
  };

  sensorTypes: { value: FuelSensorType; label: string }[] = [
    { value: 'Analog', label: 'Analog (ADC 0-5V)' },
    { value: 'DigitalRS232', label: 'Digital RS232/TTL' },
    { value: 'CanObd', label: 'CAN Bus / OBD-II' },
    { value: 'ManualOnly', label: 'Manual Only' }
  ];

  constructor(
    private fuelService: FuelManagementService,
    private vehicleService: VehicleService,
    private toast: UiToastService
  ) {}

  ngOnInit(): void {
    this.loadSensors();
    this.vehicleService.getAll(1, 500).subscribe((v: any) => {
      this.vehicles = (v?.data || v || []).map((x: any) => ({
        id: x.id, name: x.vehicleName || x.name, registration: x.registrationNumber
      }));
    });
  }

  loadSensors(): void {
    this.loading = true;
    this.fuelService.getSensors(undefined, false).subscribe({
      next: sensors => { this.dataSource.data = sensors; this.loading = false; },
      error: () => this.loading = false
    });
  }

  registerSensor(): void {
    if (!this.newSensor.vehicleId || !this.newSensor.tankCapacityLiters) {
      this.toast.error('Please fill in vehicle and tank capacity.');
      return;
    }
    this.fuelService.registerSensor(this.newSensor).subscribe({
      next: () => {
        this.toast.success('Fuel sensor registered.');
        this.showRegisterForm = false;
        this.newSensor = { vehicleId: 0, sensorType: 'Analog', tankCapacityLiters: 0 };
        this.loadSensors();
      },
      error: (err) => this.toast.error(err?.error?.message || 'Registration failed.')
    });
  }

  toggleActive(sensor: FuelSensor): void {
    this.fuelService.updateSensor(sensor.id, { isActive: !sensor.isActive }).subscribe({
      next: () => { this.toast.success('Sensor updated.'); this.loadSensors(); },
      error: () => this.toast.error('Update failed.')
    });
  }
}
