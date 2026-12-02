import { Component, OnInit } from '@angular/core';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { FuelManagementService } from '../../../core/services/fuel-management.service';
import { FuelConfig, UpdateFuelConfigRequest } from '../../../core/models/fuel-management.model';

@Component({
  standalone: false,
  selector: 'app-fuel-config',
  templateUrl: './fuel-config.component.html',
  styleUrls: ['./fuel-config.component.scss']
})
export class FuelConfigComponent implements OnInit {
  config: FuelConfig | null = null;
  form: UpdateFuelConfigRequest = {};
  loading = true;
  saving = false;

  constructor(private fuelService: FuelManagementService, private toast: UiToastService) {}

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading = true;
    this.fuelService.getConfig().subscribe({
      next: c => {
        this.config = c;
        this.form = {
          refillThresholdLiters: c.refillThresholdLiters,
          refillStabilitySeconds: c.refillStabilitySeconds,
          theftDropThresholdLiters: c.theftDropThresholdLiters,
          theftIgnitionOffOnly: c.theftIgnitionOffOnly,
          sensorNoiseToleranceLiters: c.sensorNoiseToleranceLiters,
          readingRetentionDays: c.readingRetentionDays,
          smoothingWindowSize: c.smoothingWindowSize
        };
        this.loading = false;
      },
      error: () => this.loading = false
    });
  }

  save(): void {
    this.saving = true;
    this.fuelService.updateConfig(this.form).subscribe({
      next: c => { this.config = c; this.saving = false; this.toast.success('Configuration saved.'); },
      error: () => { this.saving = false; this.toast.error('Save failed.'); }
    });
  }
}
