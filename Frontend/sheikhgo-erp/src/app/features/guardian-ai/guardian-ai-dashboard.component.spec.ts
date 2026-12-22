import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { CUSTOM_ELEMENTS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { FormsModule } from '@angular/forms';
import { RouterLink, provideRouter } from '@angular/router';
import { Observable, Subject, TimeoutError, of, throwError } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { TenantContextService } from '../../core/services/tenant-context.service';
import {
  GUARDIAN_LIVE_REFRESH_GAP_MS,
  GUARDIAN_LOAD_TIMEOUT_MS,
  GUARDIAN_POLL_INTERVAL_MS,
  GuardianAiDashboardComponent,
  describeGuardianLoadFailure,
} from './guardian-ai-dashboard.component';
import {
  GuardianAiService,
  GuardianAiSettings,
  GuardianKpis,
  GuardianOverview,
  GuardianVehicleSummary,
  NotificationDelivery,
  SecurityAlert,
} from './guardian-ai.service';
import { GuardianRealtimeEvent, GuardianRealtimeService } from './guardian-realtime.service';

function vehicle(overrides: Partial<GuardianVehicleSummary> = {}): GuardianVehicleSummary {
  return {
    vehicleId: 1,
    tenantId: 7,
    vehicleName: 'Test Van',
    plateNumber: 'TEST-001',
    isOnline: true,
    isArmed: false,
    armMode: 'Manual',
    armingMode: 'ManualDisarmed',
    autoArmDelayMinutes: 10,
    securityStatus: 'Protected',
    lastRiskScore: 0,
    activeAlertCount: 0,
    ...overrides,
  };
}

function overviewOf(overrides: Partial<GuardianOverview> = {}): GuardianOverview {
  return {
    totalProtectedVehicles: 1,
    armedVehicles: 0,
    onlineDevices: 1,
    offlineDevices: 0,
    activeSecurityAlerts: 0,
    criticalAlerts: 0,
    tamperEvents24h: 0,
    openTheftIncidents: 0,
    vehicles: [vehicle()],
    ...overrides,
  };
}

const KPIS: GuardianKpis = {
  activeProtectedVehicles: 1,
  armedVehicles: 0,
  deviceAvailabilityPercent: 100,
  notificationSuccessRatePercent: 100,
  averageAcknowledgeMinutes: 4,
  totalAlerts30d: 0,
  totalIncidents30d: 0,
  recoveredIncidents30d: 0,
};

describe('GuardianAiDashboardComponent', () => {
  let fixture: ComponentFixture<GuardianAiDashboardComponent>;
  let component: GuardianAiDashboardComponent;
  let guardian: jasmine.SpyObj<GuardianAiService>;
  /** One entry per overview request, answered by the test. */
  let overviewRequests: Subject<GuardianOverview>[];
  let connection$: Subject<boolean>;
  let events$: Subject<GuardianRealtimeEvent>;
  let realtime: { connectionState: Observable<boolean>; events: Observable<GuardianRealtimeEvent>; connect: jasmine.Spy; disconnect: jasmine.Spy };
  let tenantContext: { canUseSwitcher: boolean; hasConcreteTenant: boolean; readonly overrideTenantId: number | null };
  /** What the signed-in user holds; a company user who may open the vehicle list unless a test says otherwise. */
  let permissions: Set<string>;

  const el = (): HTMLElement => fixture.nativeElement as HTMLElement;
  const text = (): string => (el().textContent ?? '').replace(/\s+/g, ' ');
  const refreshButton = (): HTMLButtonElement => el().querySelector('.btn-refresh') as HTMLButtonElement;
  const tabLabels = (): string[] =>
    Array.from(el().querySelectorAll('.tab-bar button')).map((b) => (b.textContent ?? '').replace(/\s+/g, ' ').trim());
  const buttonNamed = (name: string): HTMLButtonElement | undefined =>
    Array.from(el().querySelectorAll('button')).find((b) => (b.textContent ?? '').trim() === name) as HTMLButtonElement | undefined;

  function answer(index: number, value: GuardianOverview): void {
    overviewRequests[index].next(value);
    overviewRequests[index].complete();
    fixture.detectChanges();
  }

  function fail(index: number, error: unknown): void {
    overviewRequests[index].error(error);
    fixture.detectChanges();
  }

  function create(): void {
    fixture = TestBed.createComponent(GuardianAiDashboardComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  /**
   * Runs a test on a fake clock and leaves the page at the end. A timer the page forgot to stop
   * makes fakeAsync fail the test, so every case also checks that nothing keeps running.
   */
  function onFakeClock(body: () => void): () => void {
    return fakeAsync(() => {
      try {
        body();
      } finally {
        fixture?.destroy();
      }
    });
  }

  beforeEach(() => {
    overviewRequests = [];
    connection$ = new Subject<boolean>();
    events$ = new Subject<GuardianRealtimeEvent>();
    realtime = {
      connectionState: connection$.asObservable(),
      events: events$.asObservable(),
      connect: jasmine.createSpy('connect').and.resolveTo(),
      disconnect: jasmine.createSpy('disconnect').and.resolveTo(),
    };
    tenantContext = {
      canUseSwitcher: false,
      hasConcreteTenant: false,
      // As in TenantContextService: the picked company goes out as X-Tenant-Id only for users who can switch.
      get overrideTenantId() { return this.canUseSwitcher && this.hasConcreteTenant ? 7 : null; },
    };
    permissions = new Set(['Vehicle.View']);

    guardian = jasmine.createSpyObj<GuardianAiService>('GuardianAiService', [
      'getOverview', 'getKpis', 'getEntitlement', 'getSettings', 'getAlerts', 'getIncidents', 'getOperators',
      'getDeliveries', 'getImmobilizationCommands', 'getDeviceHealth', 'getTamperEvents', 'getUnknownAlarms',
      'getRules', 'getPackages',
    ]);
    guardian.getOverview.and.callFake(() => {
      const request = new Subject<GuardianOverview>();
      overviewRequests.push(request);
      return request;
    });
    guardian.getKpis.and.returnValue(of(KPIS));
    guardian.getEntitlement.and.returnValue(throwError(() => new Error('no plan in this test')));
    guardian.getSettings.and.returnValue(of<GuardianAiSettings>({
      tenantId: 7, autoArmEnabled: false, defaultAutoArmDelayMinutes: 10, updatedAt: '2026-01-01T00:00:00Z',
    }));
    guardian.getAlerts.and.returnValue(of([]));
    guardian.getIncidents.and.returnValue(of([]));
    guardian.getOperators.and.returnValue(of([]));
    guardian.getDeliveries.and.returnValue(of([]));
    guardian.getImmobilizationCommands.and.returnValue(of([]));
    guardian.getDeviceHealth.and.returnValue(of([]));
    guardian.getTamperEvents.and.returnValue(of([]));
    guardian.getUnknownAlarms.and.returnValue(of([]));
    guardian.getRules.and.returnValue(of([]));
    guardian.getPackages.and.returnValue(of([]));

    TestBed.configureTestingModule({
      imports: [GuardianAiDashboardComponent],
      providers: [
        provideRouter([]),
        { provide: GuardianAiService, useValue: guardian },
        { provide: GuardianRealtimeService, useValue: realtime },
        { provide: TenantContextService, useValue: tenantContext },
        { provide: AuthService, useValue: { hasPermission: (p: string) => permissions.has(p) } },
      ],
    });
    // The map, drawers and rule editor are not under test here; leave their tags inert.
    TestBed.overrideComponent(GuardianAiDashboardComponent, {
      set: { imports: [CommonModule, FormsModule, RouterLink], schemas: [CUSTOM_ELEMENTS_SCHEMA] },
    });
  });

  describe('loading always ends (QA R3-UX-05, R4-UX-02, ADM-001)', () => {
    it('shows a loading state while the first answer is on its way, then the figures', onFakeClock(() => {
      create();

      expect(el().querySelector('[role="status"]')?.textContent).toContain('Loading the security overview');
      expect(refreshButton().disabled).toBeTrue();
      expect(refreshButton().textContent).toContain('Refreshing...');
      expect(el().querySelector('.kpi-grid')).toBeNull();

      answer(0, overviewOf());

      expect(el().querySelector('[role="status"]')).toBeNull();
      expect(el().querySelector('.kpi-grid')).not.toBeNull();
      expect(refreshButton().disabled).toBeFalse();
      expect(refreshButton().textContent).toContain('Refresh Telemetry');
    }));

    it('ends loading and offers Try again when the request fails, and recovers on retry', onFakeClock(() => {
      create();
      fail(0, new HttpErrorResponse({ status: 500, error: { message: 'An unexpected error occurred.' } }));

      expect(component.loading()).toBeFalse();
      const panel = el().querySelector('[role="alert"]');
      expect(panel?.textContent).toContain('Guardian AI could not be loaded');
      expect(panel?.textContent).toContain('An unexpected error occurred.');
      expect(el().querySelector('[role="status"]')).toBeNull();

      buttonNamed('Try again')!.click();
      fixture.detectChanges();
      expect(overviewRequests.length).toBe(2);

      answer(1, overviewOf());
      expect(el().querySelector('[role="alert"]')).toBeNull();
      expect(el().querySelector('.kpi-grid')).not.toBeNull();
    }));

    it('ends loading when the request is cancelled without an answer', onFakeClock(() => {
      create();
      overviewRequests[0].complete();
      fixture.detectChanges();

      expect(component.loading()).toBeFalse();
      expect(refreshButton().disabled).toBeFalse();
      expect(text()).toContain('did not finish loading');
      expect(buttonNamed('Try again')).toBeDefined();
    }));

    it('ends loading when the server never answers, even with the live feed connected', onFakeClock(() => {
      create();
      connection$.next(true); // the 30 s timer is off, so nothing else would ever retry
      tick(GUARDIAN_LOAD_TIMEOUT_MS);
      fixture.detectChanges();

      expect(component.loading()).toBeFalse();
      expect(refreshButton().disabled).toBeFalse();
      expect(text()).toContain('taking too long');
      expect(overviewRequests[0].observed).toBeFalse();
    }));

    it('says so when the user is not allowed, and stops asking until they press Try again', onFakeClock(() => {
      create();
      fail(0, new HttpErrorResponse({ status: 403, error: { message: 'Forbidden' } }));

      expect(text()).toContain('You do not have permission to view Guardian AI for this company.');
      expect(text()).toContain('AUTO-REFRESH OFF');

      tick(GUARDIAN_POLL_INTERVAL_MS * 3);
      events$.next({ eventName: 'ReceiveGuardianEvent', payload: {} });
      tick(GUARDIAN_LIVE_REFRESH_GAP_MS);
      expect(overviewRequests.length).toBe(1);

      buttonNamed('Try again')!.click();
      expect(overviewRequests.length).toBe(2);
      answer(1, overviewOf());
      expect(text()).not.toContain('AUTO-REFRESH OFF');
    }));

    it('keeps the last figures on screen when a later refresh fails, and says how old they are', onFakeClock(() => {
      create();
      answer(0, overviewOf({ totalProtectedVehicles: 12 }));

      tick(GUARDIAN_POLL_INTERVAL_MS);
      expect(overviewRequests.length).toBe(2);
      fail(1, new HttpErrorResponse({ status: 0 }));

      expect(el().querySelector('.kpi-grid')?.textContent).toContain('12');
      const banner = el().querySelector('.stale-banner');
      expect(banner?.textContent).toContain('Cannot reach the server');
      expect(banner?.textContent).toContain('Showing the figures from');
      expect(buttonNamed('Try again')).toBeDefined();
    }));

    it('reloads once for a burst of live events instead of once per event', onFakeClock(() => {
      create();
      answer(0, overviewOf());
      connection$.next(true);

      for (let i = 0; i < 20; i++) {
        events$.next({ eventName: 'ReceiveGuardianEvent', payload: { vehicleId: i } });
      }
      expect(overviewRequests.length).toBe(2);
      answer(1, overviewOf());

      tick(GUARDIAN_LIVE_REFRESH_GAP_MS);
      expect(overviewRequests.length).toBe(3); // one catch-up reload for the rest of the burst
      answer(2, overviewOf());

      tick(GUARDIAN_LIVE_REFRESH_GAP_MS * 4);
      expect(overviewRequests.length).toBe(3);
    }));

    it('never runs two loads at once: a refresh asked for meanwhile runs once, afterwards', onFakeClock(() => {
      create();
      component.loadAll();
      component.loadAll();
      expect(overviewRequests.length).toBe(1);

      answer(0, overviewOf());
      expect(overviewRequests.length).toBe(2);
      expect(component.loading()).toBeTrue();

      answer(1, overviewOf());
      expect(overviewRequests.length).toBe(2);
      expect(component.loading()).toBeFalse();
    }));

    it('shows a real empty state when the company has no vehicles', onFakeClock(() => {
      create();
      answer(0, overviewOf({ totalProtectedVehicles: 0, onlineDevices: 0, vehicles: [] }));

      expect(text()).toContain('No vehicles protected yet');
      expect(el().querySelector('a[href="/vehicles"]')).not.toBeNull();
      expect(el().querySelector('.data-table')).toBeNull();
      expect(el().querySelector('.kpi-grid')).not.toBeNull();
    }));
  });

  describe('tab counts (QA R3-SEC-08: 44 active alerts beside "Security Alerts (0)")', () => {
    it('labels the alerts tab with the active count from the overview, before the list is opened', onFakeClock(() => {
      create();
      answer(0, overviewOf({ activeSecurityAlerts: 44, criticalAlerts: 19 }));

      expect(guardian.getAlerts).not.toHaveBeenCalled();
      expect(tabLabels()).toContain('Security Alerts (44 active)');
    }));

    it('shows no count for a list that has not been fetched, and the real one once it has', onFakeClock(() => {
      const deliveries = Array.from({ length: 3 }, (_, i) => ({ id: i + 1, escalationLevel: 1 }) as NotificationDelivery);
      guardian.getDeliveries.and.returnValue(of(deliveries));
      create();
      answer(0, overviewOf());

      // These five lists are fetched only when their tab is opened: no "(0)" before that.
      for (const name of ['Escalation Log', 'Immobilization & Health', 'Tamper & Hardware', 'Security Rules', 'SOC & Plans']) {
        expect(tabLabels()).toContain(name);
      }

      component.selectTab('deliveries');
      fixture.detectChanges();
      expect(tabLabels()).toContain('Escalation Log (3)');
    }));

    it('marks a full page of rows as "100+" rather than claiming exactly 100', onFakeClock(() => {
      const page = Array.from({ length: 100 }, (_, i) => ({ id: i + 1, escalationLevel: 1 }) as NotificationDelivery);
      guardian.getDeliveries.and.returnValue(of(page));
      create();
      answer(0, overviewOf());

      component.selectTab('deliveries');
      fixture.detectChanges();
      expect(tabLabels()).toContain('Escalation Log (100+)');
    }));

    it('says Loading, then failed or empty, instead of "none recorded" while the alert list is unknown', onFakeClock(() => {
      const alerts$ = new Subject<SecurityAlert[]>();
      guardian.getAlerts.and.returnValue(alerts$);
      create();
      answer(0, overviewOf({ activeSecurityAlerts: 44 }));

      component.selectTab('alerts');
      fixture.detectChanges();
      expect(el().querySelector('td.empty')?.textContent).toContain('Loading…');

      alerts$.error(new HttpErrorResponse({ status: 500 }));
      fixture.detectChanges();
      expect(el().querySelector('td.empty')?.textContent).toContain('Could not load this list');

      guardian.getAlerts.and.returnValue(of([]));
      component.selectTab('alerts');
      fixture.detectChanges();
      expect(el().querySelector('td.empty')?.textContent).toContain('No security alerts recorded yet.');
    }));
  });

  describe('live feed badge and timers (G5)', () => {
    it('says how the page is kept up to date and polls only while the live feed is down', onFakeClock(() => {
      create();
      answer(0, overviewOf());
      expect(text()).toContain('AUTO-REFRESH EVERY 30S');

      connection$.next(true);
      fixture.detectChanges();
      expect(text()).toContain('LIVE UPDATES ON');
      tick(GUARDIAN_POLL_INTERVAL_MS * 3);
      expect(overviewRequests.length).toBe(1);

      connection$.next(false);
      fixture.detectChanges();
      expect(text()).toContain('AUTO-REFRESH EVERY 30S');
      tick(GUARDIAN_POLL_INTERVAL_MS);
      expect(overviewRequests.length).toBe(2);
      answer(1, overviewOf());
    }));

    it('stops the timer, the live feed and any running request when the page is left', onFakeClock(() => {
      create();
      expect(overviewRequests[0].observed).toBeTrue();

      fixture.destroy();

      expect(realtime.disconnect).toHaveBeenCalledTimes(1);
      expect(overviewRequests[0].observed).toBeFalse();
      tick(GUARDIAN_POLL_INTERVAL_MS * 4);
      events$.next({ eventName: 'ReceiveGuardianEvent', payload: {} });
      tick(GUARDIAN_LIVE_REFRESH_GAP_MS * 2);
      expect(overviewRequests.length).toBe(1);
    }));

    it('does not start the queued refresh when the page is left mid-load', onFakeClock(() => {
      create();
      component.loadAll(); // queued behind the first load

      fixture.destroy();

      expect(overviewRequests.length).toBe(1);
    }));
  });

  describe('company scope (QA R3-SEC-07)', () => {
    /** A platform operator: with no company picked, the API answers with every company. */
    const OPERATOR = ['Platform.Tenants.Manage', 'Platform.Tenants.View', 'Platform.Tenants.DataRead', 'Vehicle.View'];
    /** The seeded PLATFORM_AUDITOR: may switch company, but is not an operator (no Platform.Tenants.Manage). */
    const AUDITOR = ['Platform.Tenants.View', 'Platform.Tenants.DataRead', 'Vehicle.View'];

    it('labels the platform view when a platform operator has no single company picked', onFakeClock(() => {
      permissions = new Set(OPERATOR);
      tenantContext.canUseSwitcher = true;
      tenantContext.hasConcreteTenant = false;
      create();
      answer(0, overviewOf({
        vehicles: [vehicle({ vehicleId: 1, tenantId: 7, companyName: 'Company A' }), vehicle({ vehicleId: 2, tenantId: 9, companyName: 'Company B' })],
      }));

      expect(el().querySelector('.scope-note')?.textContent).toContain('Platform view — all companies');
      // One company's settings and plan are not shown as if they belonged to every company.
      expect(guardian.getSettings).not.toHaveBeenCalled();
      expect(guardian.getEntitlement).not.toHaveBeenCalled();
      expect(el().querySelector('.auto-arm-bar')).toBeNull();
      expect(text()).toContain('Company A');
      expect(text()).toContain('Company B');
    }));

    it('shows no platform label once a company is picked, and loads that company\'s settings', onFakeClock(() => {
      permissions = new Set(OPERATOR);
      tenantContext.canUseSwitcher = true;
      tenantContext.hasConcreteTenant = true;
      create();
      answer(0, overviewOf());

      expect(el().querySelector('.scope-note')).toBeNull();
      expect(guardian.getSettings).toHaveBeenCalledTimes(1);
      expect(el().querySelector('.auto-arm-bar')).not.toBeNull();
    }));

    it('does not say "all companies" to platform staff the API answers with their own company only', onFakeClock(() => {
      // An auditor on "All companies" (or none picked) sends no X-Tenant-Id; not being an operator, the API then
      // reads the auditor's own company, so an empty page must not read as "no company has anything".
      permissions = new Set(AUDITOR);
      tenantContext.canUseSwitcher = true;
      tenantContext.hasConcreteTenant = false;
      create();
      answer(0, overviewOf({ totalProtectedVehicles: 0, onlineDevices: 0, vehicles: [] }));

      expect(el().querySelector('.scope-note')).toBeNull();
      expect(text()).not.toContain('all companies');
      expect(text()).toContain('No vehicles protected yet');
      // The settings and plan on the page belong to the same company as the list.
      expect(guardian.getSettings).toHaveBeenCalledTimes(1);
      expect(guardian.getEntitlement).toHaveBeenCalledTimes(1);
    }));

    it('labels the platform view for an operator who cannot pick a company, since none is ever sent', onFakeClock(() => {
      permissions = new Set(['Platform.Tenants.Manage', 'Vehicle.View']);
      tenantContext.canUseSwitcher = false;
      create();
      answer(0, overviewOf({
        vehicles: [vehicle({ vehicleId: 1, tenantId: 7, companyName: 'Company A' }), vehicle({ vehicleId: 2, tenantId: 9, companyName: 'Company B' })],
      }));

      expect(el().querySelector('.scope-note')?.textContent).toContain('Platform view — all companies');
      expect(guardian.getSettings).not.toHaveBeenCalled();
    }));

    it('shows no platform label to a company user', onFakeClock(() => {
      create();
      answer(0, overviewOf());

      expect(el().querySelector('.scope-note')).toBeNull();
      expect(guardian.getSettings).toHaveBeenCalledTimes(1);
    }));
  });

  describe('describeGuardianLoadFailure', () => {
    it('explains each kind of failure and marks the ones only the user can resolve', () => {
      expect(describeGuardianLoadFailure(new TimeoutError())).toEqual(
        jasmine.objectContaining({ needsUserAction: false, message: jasmine.stringContaining('taking too long') }));
      expect(describeGuardianLoadFailure(new HttpErrorResponse({ status: 0 }))).toEqual(
        jasmine.objectContaining({ needsUserAction: false, message: jasmine.stringContaining('Cannot reach the server') }));
      expect(describeGuardianLoadFailure(new HttpErrorResponse({ status: 402, error: { message: 'Plan expired.' } }))).toEqual(
        { needsUserAction: true, message: 'Plan expired.' });
      expect(describeGuardianLoadFailure(new HttpErrorResponse({ status: 403, error: { message: 'Forbidden' } }))).toEqual(
        jasmine.objectContaining({ needsUserAction: true, message: jasmine.stringContaining('do not have permission') }));
      expect(describeGuardianLoadFailure(new HttpErrorResponse({ status: 503, error: 'gateway down' }))).toEqual(
        jasmine.objectContaining({ needsUserAction: false, message: jasmine.stringContaining('Could not load') }));
    });
  });
});
