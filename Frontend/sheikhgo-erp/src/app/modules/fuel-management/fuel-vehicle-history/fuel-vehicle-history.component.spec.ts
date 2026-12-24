import { HTTP_INTERCEPTORS, provideHttpClient, withInterceptorsFromDi } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { NavigationEnd, Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { filter, firstValueFrom } from 'rxjs';
import { ApiEnvelopeInterceptor } from '../../../core/interceptors/api-envelope.interceptor';
import { FuelReading, VehicleFuelStatus } from '../../../core/models/fuel-management.model';
import { AuthService } from '../../../core/services/auth.service';
import { TenantConfigService } from '../../../core/services/tenant-config.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { activeTimeZone, setActiveTimeZone } from '../../../core/utils/zoned-time.util';
import { FuelManagementModule } from '../fuel-management.module';
import { FuelVehicleHistoryComponent, HISTORY_PAGE_SIZE } from './fuel-vehicle-history.component';

const URL = '/fuel-management/vehicles/7/history';

const vehicle = (over: Partial<VehicleFuelStatus> = {}): VehicleFuelStatus => ({
  vehicleId: 7, vehicleName: 'Toyota Hiace', vehicleRegistration: 'TEST-101', driverName: 'Sample Driver',
  currentFuelLiters: 44.8, fuelPercentage: 64, tankCapacityLiters: 70, lastFuelUpdate: '2026-12-24T12:41:00',
  ignitionStatus: true, status: 'Normal', ...over
});

const readings = (count: number, firstId = 1, over: Partial<FuelReading> = {}): FuelReading[] =>
  Array.from({ length: count }, (_, i) => ({
    id: firstId + i, vehicleId: 7, rawValue: 3.2, calibratedLiters: 44.8, fuelPercentage: 64, ignitionStatus: true,
    readingSource: 'Traccar', deviceTimestamp: new Date(Date.UTC(2026, 11, 24, 12, 41) - (firstId + i - 1) * 60_000)
      .toISOString().replace('Z', ''), ...over
  }));

describe('Fuel history page', () => {
  const zoneBefore = activeTimeZone();
  let http: HttpTestingController;
  let harness: RouterTestingHarness;
  let permissions: string[];
  let allCompanies: boolean;

  beforeEach(async () => {
    setActiveTimeZone('Asia/Karachi');
    permissions = ['Fuel.View', 'FuelSensor.View', 'FuelSensor.Manage'];
    allCompanies = false;
    TestBed.configureTestingModule({
      providers: [
        provideNoopAnimations(),
        provideHttpClient(withInterceptorsFromDi()),
        provideHttpClientTesting(),
        { provide: HTTP_INTERCEPTORS, useClass: ApiEnvelopeInterceptor, multi: true },
        provideRouter([
          { path: 'fuel-management', loadChildren: () => FuelManagementModule },
          { path: 'home', children: [] }
        ]),
        {
          provide: AuthService,
          useValue: {
            isLoggedIn: () => true,
            hasRole: () => false,
            getCurrentUser: () => ({ roles: ['OWNER'] }),
            getHomeRoute: () => '/home',
            hasPermission: (p: string) => permissions.includes(p),
            hasAnyPermission: (list: string[]) => list.some(p => permissions.includes(p))
          }
        },
        { provide: TenantConfigService, useValue: {} },
        { provide: TenantContextService, useValue: { get isAllCompanies() { return allCompanies; } } }
      ]
    });
    http = TestBed.inject(HttpTestingController);
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => {
    harness.fixture.destroy();
    http.verify();
    setActiveTimeZone(zoneBefore);
  });

  const ok = (data: unknown) => ({ success: true, message: '', data });
  const historyCall = (): TestRequest => http.expectOne(r => r.url.endsWith('/fuel/vehicles/7/history'));
  const currentCall = (): TestRequest => http.expectOne(r => r.url.endsWith('/fuel/vehicles/7/current'));
  const text = (): string => {
    harness.detectChanges();
    return (harness.routeNativeElement?.textContent ?? '').replace(/\s+/g, ' ');
  };
  /** The table tells the paginator its length one microtask later. */
  const settle = async (): Promise<void> => {
    harness.detectChanges();
    await Promise.resolve();
  };
  const click = (label: string): void => {
    const button = Array.from(harness.routeNativeElement!.querySelectorAll<HTMLElement>('button, a'))
      .find(b => b.textContent!.includes(label));
    if (!button) throw new Error(`No button "${label}"`);
    button.click();
    harness.detectChanges();
  };
  const open = async (rows: FuelReading[], status = vehicle()): Promise<void> => {
    await harness.navigateByUrl(URL, FuelVehicleHistoryComponent);
    currentCall().flush(ok(status));
    historyCall().flush(ok(rows));
    harness.detectChanges();
  };

  it('opens from a click on a dashboard row', async () => {
    await harness.navigateByUrl('/fuel-management');
    http.expectOne(r => r.url.endsWith('/fuel/dashboard')).flush(ok({
      totalFuelAvailableLiters: 44.8, todayConsumptionLiters: 0, todayFuelExpensesPkr: 0, refuelingEventsThisWeek: 0,
      openTheftAlerts: 0, vehiclesWithSensors: 1, totalVehicles: 1
    }));
    http.expectOne(r => r.url.endsWith('/fuel/fleet-status')).flush(ok([vehicle()]));
    harness.detectChanges();

    // Not whenStable(): both pages keep a timer running.
    const router = TestBed.inject(Router);
    const arrived = firstValueFrom(router.events.pipe(filter(e => e instanceof NavigationEnd)));
    harness.routeNativeElement!.querySelector<HTMLElement>('tr[mat-row]')!.click();
    await arrived;
    harness.detectChanges();

    expect(router.url).toBe(URL);
    currentCall().flush(ok(vehicle()));
    historyCall().flush(ok(readings(3)));
    expect(text()).toContain('TEST-101');
  });

  it('needs Fuel.View, like the dashboard', async () => {
    permissions = [];
    await harness.navigateByUrl(URL);
    expect(TestBed.inject(Router).url).toBe('/home');
  });

  it('asks for the last 7 days first and shows a loading state', async () => {
    await harness.navigateByUrl(URL, FuelVehicleHistoryComponent);
    expect(harness.routeNativeElement!.querySelector('[aria-busy="true"]')).not.toBeNull();

    currentCall().flush(ok(vehicle()));
    const params = historyCall().request.params;
    const days = (Date.parse(params.get('toDate')!) - Date.parse(params.get('fromDate')!)) / 86_400_000;
    expect(days).toBeCloseTo(7, 3);
    expect(params.get('page')).toBe('1');
    expect(params.get('pageSize')).toBe(String(HISTORY_PAGE_SIZE));
  });

  it('shows the level, the chart and the readings in company time', async () => {
    await open(readings(30));
    const page = text();
    expect(page).toContain('Toyota Hiace · Driver: Sample Driver');
    expect(page).toContain('44.8 L of 70 L');
    // 12:41 UTC, sent without a zone, is 5:41 PM in Karachi.
    expect(page).toContain('24 Dec 2026, 5:41 PM');
    expect(page).toContain('Karachi time');
    expect(page).toContain('Low fuel, 10.5 L');
    expect(harness.routeNativeElement!.querySelector('canvas')).not.toBeNull();
    const rows = harness.routeNativeElement!.querySelectorAll('tr[mat-row]');
    expect(rows.length).toBe(25);
    expect(rows[0].textContent).toContain('24 Dec, 5:41 PM');
    expect(page).not.toContain('Load older');
  });

  it('says so when more readings may exist, and adds the older ones on request', async () => {
    await open(readings(HISTORY_PAGE_SIZE));
    expect(text()).toContain('Showing the newest 2,000 readings');

    click('Load older');
    const older = historyCall();
    expect(older.request.params.get('page')).toBe('2');
    older.flush(ok(readings(10, HISTORY_PAGE_SIZE - 4)));

    // 5 of the 10 were already on screen.
    await settle();
    expect(text()).toContain('of 2005');
    expect(text()).not.toContain('Load older');
  });

  it('keeps the loaded readings when loading older ones fails', async () => {
    await open(readings(HISTORY_PAGE_SIZE));
    click('Load older');
    historyCall().flush({ success: false, message: 'Server is busy.' }, { status: 500, statusText: 'Error' });
    expect(text()).toContain('Server is busy.');
    expect(harness.routeNativeElement!.querySelectorAll('tr[mat-row]').length).toBe(25);
  });

  it('offers 30 days when the dates have no readings', async () => {
    await open([]);
    expect(text()).toContain('No fuel readings in these dates');
    click('Show last 30 days');
    historyCall().flush(ok([]));
    expect(text()).not.toContain('Show last 30 days');
  });

  it('offers the sensors page to those who can register a sensor', async () => {
    await open([], vehicle({ status: 'NoSensor', currentFuelLiters: null, fuelPercentage: null, lastFuelUpdate: null }));
    expect(text()).toContain('Register a fuel sensor');
    expect(text()).toContain('Open sensors');
  });

  it('sends those who can only look at sensors to their company admin', async () => {
    permissions = ['Fuel.View', 'FuelSensor.View'];
    await open([], vehicle({ status: 'NoSensor', currentFuelLiters: null, fuelPercentage: null, lastFuelUpdate: null }));
    expect(text()).toContain('No fuel sensor on this vehicle');
    expect(text()).toContain('Ask your company admin');
    expect(text()).not.toContain('Open sensors');
  });

  it('shows the readings without a chart when the sensor is not calibrated', async () => {
    await open(readings(3, 1, { calibratedLiters: null, fuelPercentage: null }), vehicle({ status: 'NoData', currentFuelLiters: null, fuelPercentage: null }));
    expect(text()).toContain('No level yet');
    expect(text()).toContain('Register the sensor again with its empty and full voltage.');
    expect(harness.routeNativeElement!.querySelector('canvas')).toBeNull();
    expect(harness.routeNativeElement!.querySelectorAll('tr[mat-row]').length).toBe(3);
  });

  it('shows the error and tries again', async () => {
    await harness.navigateByUrl(URL, FuelVehicleHistoryComponent);
    currentCall().flush(ok(vehicle()));
    historyCall().flush({ success: false, message: 'Database is down.' }, { status: 500, statusText: 'Error' });
    expect(text()).toContain('Could not load the fuel history');
    expect(text()).toContain('Database is down.');

    click('Try again');
    currentCall().flush(ok(vehicle()));
    historyCall().flush(ok(readings(2)));
    expect(text()).toContain('Fuel level over time');
  });

  it('asks for one company in "All companies" mode', async () => {
    allCompanies = true;
    await harness.navigateByUrl(URL, FuelVehicleHistoryComponent);
    currentCall().flush(null, { status: 500, statusText: 'Error' });
    historyCall().flush(null, { status: 500, statusText: 'Error' });
    expect(text()).toContain('Choose one company in the header');
  });

  it('says "Vehicle not found" for a vehicle of another company, whichever answer comes first', async () => {
    await harness.navigateByUrl(URL, FuelVehicleHistoryComponent);
    currentCall().flush({ success: false, message: 'Vehicle not found.', data: null });
    historyCall().flush(ok([]));
    expect(text()).toContain('Vehicle not found');
    expect(text()).not.toContain('No fuel readings');
  });

  it('does not call the API for an address without a vehicle number', async () => {
    await harness.navigateByUrl('/fuel-management/vehicles/abc/history');
    expect(text()).toContain('Vehicle not found');
  });

  it('loads chosen dates only after Show, and refuses reversed ones', async () => {
    await open(readings(2));
    click('Choose dates');
    const page = harness.routeDebugElement!.componentInstance as FuelVehicleHistoryComponent;

    page.customFrom = '2026-12-20';
    page.customTo = '2026-12-18';
    page.applyCustom();
    expect(text()).toContain('Choose a start date');

    page.customFrom = '2020-01-01';
    page.customTo = '2020-01-02';
    page.applyCustom();
    const params = historyCall().request.params;
    expect(params.get('fromDate')).toBe('2019-12-31T19:00:00.000Z');
    expect(params.get('toDate')).toBe('2020-01-02T18:59:59.999Z');
  });

  it('drops the answer of the dates the user has already left', async () => {
    await open(readings(2));
    click('Today');
    const first = historyCall();
    click('Last 30 days');
    expect(first.cancelled).toBeTrue();
    historyCall().flush(ok(readings(4)));
    await settle();
    expect(text()).toContain('of 4');
  });
});
