import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { FuelLogService } from '../../../core/services/fuel-log.service';
import { VehicleService } from '../../../core/services/vehicle.service';
import { activeTimeZone, setActiveTimeZone } from '../../../core/utils/zoned-time.util';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { FuelLogsModule } from '../fuel-logs.module';
import { FuelTelemetryPanelComponent } from './fuel-telemetry-panel.component';

describe('Fuel telemetry panel', () => {
  const zoneBefore = activeTimeZone();
  afterEach(() => setActiveTimeZone(zoneBefore));

  it('shows the last device update in company time', () => {
    setActiveTimeZone('Asia/Karachi');
    TestBed.configureTestingModule({
      imports: [FuelLogsModule],
      providers: [
        provideNoopAnimations(),
        provideRouter([]),
        { provide: VehicleService, useValue: { getAll: () => of({ items: [{ id: 7, name: 'Test', registrationNumber: 'TEST-101' }] }) } },
        // The API sends UTC without a zone.
        { provide: FuelLogService, useValue: { getTelemetry: () => of({ vehicleId: 7, lastUpdate: '2026-12-23T20:30:00' }) } },
        { provide: UiToastService, useValue: {} }
      ]
    });
    const fixture = TestBed.createComponent(FuelTelemetryPanelComponent);
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Last device update: Dec 24, 2026, 1:30:00 AM');
  });
});
