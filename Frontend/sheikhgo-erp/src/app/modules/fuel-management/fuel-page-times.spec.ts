import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { activeTimeZone, setActiveTimeZone } from '../../core/utils/zoned-time.util';
import { FuelDashboardComponent } from './fuel-dashboard/fuel-dashboard.component';
import { FuelManagementModule } from './fuel-management.module';
import { FuelRefillEventsComponent } from './fuel-refill-events/fuel-refill-events.component';
import { FuelReportsComponent } from './fuel-reports/fuel-reports.component';
import { FuelSensorsComponent } from './fuel-sensors/fuel-sensors.component';
import { FuelTheftAlertsComponent } from './fuel-theft-alerts/fuel-theft-alerts.component';

/** The API sends UTC without a zone: 20:30 on 23 December is 1:30 AM on the 24th in Karachi, 12:30 PM in Los Angeles. */
const UTC = '2026-12-23T20:30:00';
const KARACHI = '12/24/26, 1:30 AM';

describe('Times on the fuel pages', () => {
  const zoneBefore = activeTimeZone();

  beforeEach(() => {
    setActiveTimeZone('Asia/Karachi');
    TestBed.configureTestingModule({
      imports: [FuelManagementModule],
      providers: [provideNoopAnimations(), provideHttpClient(), provideHttpClientTesting(), provideRouter([])]
    });
  });

  afterEach(() => setActiveTimeZone(zoneBefore));

  /** Opens a page, answers its calls (by the end of the URL, already without the API envelope), and returns the text of one column of the first row. */
  function cell(page: Type<unknown>, column: string, answers: Record<string, unknown>): string {
    const fixture = TestBed.createComponent(page);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    for (const [end, data] of Object.entries(answers)) {
      http.match(r => r.url.endsWith(end)).forEach(r => r.flush(data as object));
    }
    fixture.detectChanges();
    const found = (fixture.nativeElement as HTMLElement).querySelector(`td.mat-column-${column}`);
    if (!found) throw new Error(`No "${column}" cell`);
    return found.textContent!.replace(/\s+/g, ' ').trim();
  }

  const lastUpdate = (): string => cell(FuelDashboardComponent, 'lastUpdate', {
    '/fuel/dashboard': { totalFuelAvailableLiters: 0, todayConsumptionLiters: 0, todayFuelExpensesPkr: 0,
      refuelingEventsThisWeek: 0, openTheftAlerts: 0, vehiclesWithSensors: 1, totalVehicles: 1 },
    '/fuel/fleet-status': [{ vehicleId: 7, vehicleName: 'Test', tankCapacityLiters: 70, status: 'Normal', lastFuelUpdate: UTC }]
  });

  it('dashboard: last update is in company time', () => {
    expect(lastUpdate()).toBe(KARACHI);
  });

  it('follows the company, not the browser', () => {
    setActiveTimeZone('America/Los_Angeles');
    expect(lastUpdate()).toBe('12/23/26, 12:30 PM');
  });

  it('refuelling events: time is in company time', () => {
    expect(cell(FuelRefillEventsComponent, 'eventTime', {
      '/fuel/refill-events': [{ id: 1, vehicleId: 7, eventTime: UTC, verificationStatus: 'Pending' }]
    })).toBe(KARACHI);
  });

  it('theft alerts: time is in company time', () => {
    expect(cell(FuelTheftAlertsComponent, 'eventTime', {
      '/fuel/alerts': [{ id: 1, vehicleId: 7, eventTime: UTC, severity: 'High', alertStatus: 'Open' }]
    })).toBe(KARACHI);
  });

  it('sensors: the install day is the day in the company', () => {
    expect(cell(FuelSensorsComponent, 'installedAt', {
      '/fuel/sensors': [{ id: 1, vehicleId: 7, sensorType: 'Analog', tankCapacityLiters: 70, isActive: true, installedAt: UTC }]
    })).toBe('Dec 24, 2026');
  });

  it('report: a period is a calendar day and is never moved to another day', () => {
    setActiveTimeZone('America/Los_Angeles');
    expect(cell(FuelReportsComponent, 'periodStart', {
      '/fuel/reports/consumption': [{ id: 1, vehicleId: 7, periodType: 'Daily', periodStart: '2026-12-23T00:00:00' }]
    })).toBe('Dec 23, 2026');
  });
});
