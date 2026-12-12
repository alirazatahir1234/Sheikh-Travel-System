import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of } from 'rxjs';
import {
  GeofenceVisitsComponent,
  clampPage,
  daySpan,
  defaultRange,
  occupancyBars,
  replayParams,
  visitKpis,
  zoneShortName
} from './geofence-visits.component';
import { GeofenceVisitQuery, GeofenceVisitRow, GeofenceVisitsSummary } from '../geofence.models';
import { GeofenceWorkspaceService } from '../geofence-workspace.service';
import { VehicleService } from '../../../../core/services/vehicle.service';
import { DriverService } from '../../../../core/services/driver.service';
import { ExportService } from '../../../../core/services/export.service';
import { TenantTimeService } from '../../../../core/services/tenant-time.service';
import { UiToastService } from '../../../../shared/components/ui/toast/ui-toast.service';
import { activeTimeZone, setActiveTimeZone, toZonedDateInput } from '../../../../core/utils/zoned-time.util';

const SUMMARY: GeofenceVisitsSummary = {
  visits: 38, vehicles: 12, totalMinutes: 3680, avgMinutes: 42, idleMinutes: 245, breaches: 5, overstays: 3,
  overspeeds: 1, afterHoursExits: 1, idleBreaches: 0, dwellTargetMinutes: 30,
  occupancyToday: [1, 1, 1, 1, 1, 1, 1, 2, 3, 3, 2, 2, 1, 2, 3, 3, 2, 2, 3, 2, 2, 1, 1, 0],
  dwellBreachHoursToday: Array.from({ length: 24 }, (_, h) => h === 13 || h === 14)
};

describe('geofence visits report helpers', () => {
  it('builds the five KPI cards, flagging an average over the dwell target', () => {
    const cards = visitKpis(SUMMARY);
    expect(cards.map(c => `${c.label}=${c.value} (${c.note})`)).toEqual([
      'Visits=38 (12 vehicles)',
      'Total time on site=61h 20m (open visits count up to now)',
      'Avg time on site=42m (target 30m)',
      'Idle inside=4h 05m (engine on, not moving)',
      'Rule breaches=5 (3 overstay · 1 overspeed · 1 after hours)'
    ]);
    expect(cards[2].tone).toBe('amber');
    expect(cards[4].tone).toBe('red');
    expect(visitKpis({ ...SUMMARY, avgMinutes: null, dwellTargetMinutes: null })[2].note).toBe('no visit ended in this range');
  });

  it('scales the hourly bars to the busiest hour and marks dwell breaches orange', () => {
    const bars = occupancyBars(SUMMARY, 64);
    expect(bars.length).toBe(24);
    expect(bars[8].heightPx).toBe(64);
    expect(bars[23].heightPx).toBe(2);
    expect(bars[13].breach && bars[14].breach).toBeTrue();
    expect(bars.filter(b => b.breach).length).toBe(2);
    expect(bars[14].label).toBe('2 PM: 3 vehicles inside, dwell rule breached');
    expect(occupancyBars(null).every(b => b.count === 0)).toBeTrue();
  });

  it('opens History five minutes either side of a visit, in company time', () => {
    const now = new Date('2026-11-27T12:00:00Z');
    const params = replayParams({ vehicleId: 42, enteredUtc: '2026-11-27T08:10:00', exitedUtc: '2026-11-27T09:00:00' }, 'Asia/Karachi', now);
    expect(params).toEqual({ vehicleId: '42', preset: 'custom', from: '2026-11-27T13:05', to: '2026-11-27T14:05' });

    const open = replayParams({ vehicleId: 42, enteredUtc: '2026-11-27T11:30:00Z', exitedUtc: null }, 'Asia/Karachi', now);
    expect(open['to']).toBe('2026-11-27T17:00');
  });

  it('measures the date range and names the zone', () => {
    expect(daySpan('2026-11-21', '2026-11-27')).toBe(6);
    expect(daySpan('2026-11-27', '2026-11-21')).toBe(-6);
    expect(Number.isNaN(daySpan('', '2026-11-27'))).toBeTrue();
    expect(zoneShortName('Asia/Karachi')).toMatch(/GMT\+5|PKT/);
    expect(zoneShortName('Not/AZone')).toBe('Not/AZone');
  });
});

describe('geofence visits paging and dates', () => {
  it('turns a page past the last one into the last page', () => {
    expect(clampPage(5, 10, 25)).toBe(1);
    expect(clampPage(5, 60, 25)).toBe(3);
    expect(clampPage(2, 60, 25)).toBe(2);
    expect(clampPage(3, 0, 25)).toBe(1);
    expect(clampPage(0, 60, 25)).toBe(1);
  });

  it('defaults to the last seven days in the company zone', () => {
    const now = new Date('2026-11-27T20:00:00Z');
    expect(defaultRange('Asia/Karachi', now)).toEqual({ from: '2026-11-22', to: '2026-11-28' });
    expect(defaultRange('UTC', now)).toEqual({ from: '2026-11-21', to: '2026-11-27' });
  });
});

describe('GeofenceVisitsComponent', () => {
  const originalZone = activeTimeZone();
  let api: jasmine.SpyObj<GeofenceWorkspaceService>;

  const row = (id: number): GeofenceVisitRow => ({
    id, geofenceId: 1, geofenceName: 'Depot', vehicleId: 9, vehicleLabel: 'LEA-123', enteredUtc: '2026-11-27T08:00:00Z',
    exitedUtc: '2026-11-27T09:00:00Z', durationMinutes: 60, idleMinutes: 5, maxSpeedKmh: 20, status: 'completed' as GeofenceVisitRow['status']
  });

  beforeEach(() => {
    api = jasmine.createSpyObj<GeofenceWorkspaceService>('GeofenceWorkspaceService', ['list', 'visits', 'visitsSummary', 'visitGroups']);
    api.list.and.returnValue(of([]));
    api.visitsSummary.and.returnValue(of(null as unknown as GeofenceVisitsSummary));
    // Ten visits in all: page 1 has them, any later page is empty.
    api.visits.and.callFake((q: GeofenceVisitQuery) =>
      of({ items: q.page === 1 ? Array.from({ length: 10 }, (_, i) => row(i + 1)) : [], total: 10, page: q.page ?? 1, pageSize: 25 }));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'visits', component: GeofenceVisitsComponent }]),
        { provide: GeofenceWorkspaceService, useValue: api },
        { provide: VehicleService, useValue: { getAll: () => of({ items: [], totalCount: 0 }) } },
        { provide: DriverService, useValue: { getAll: () => of({ items: [], totalCount: 0 }) } },
        { provide: ExportService, useValue: {} },
        { provide: UiToastService, useValue: jasmine.createSpyObj('UiToastService', ['success', 'error', 'info', 'warning']) }
      ]
    });
  });

  afterEach(() => setActiveTimeZone(originalZone));

  it('shows the last page when the link asks for a page past the end', async () => {
    const harness = await RouterTestingHarness.create();
    const page = await harness.navigateByUrl('/visits?page=5', GeofenceVisitsComponent);
    harness.detectChanges();
    expect(page.page).toBe(1);
    expect(page.showingText).toBe('Showing 1–10 of 10 visits');
    expect(api.visits.calls.mostRecent().args[0].page).toBe(1);
  });

  it('follows the company time zone when branding arrives after the page opened', async () => {
    const time = TestBed.inject(TenantTimeService);
    time.setCompanyTimeZone('Pacific/Kiritimati');
    const harness = await RouterTestingHarness.create();
    const page = await harness.navigateByUrl('/visits', GeofenceVisitsComponent);
    harness.detectChanges();
    expect(page.to).toBe(toZonedDateInput(new Date(), 'Pacific/Kiritimati'));

    // UTC+14 to UTC−11: always a different calendar day.
    time.setCompanyTimeZone('Pacific/Pago_Pago');
    harness.detectChanges();
    TestBed.tick();
    expect(page.zone).toBe('Pacific/Pago_Pago');
    expect(page.zoneLabel).toBe(zoneShortName('Pacific/Pago_Pago'));
    expect(page.to).toBe(toZonedDateInput(new Date(), 'Pacific/Pago_Pago'));
    expect(page.today).toBe(page.to);
  });
});
