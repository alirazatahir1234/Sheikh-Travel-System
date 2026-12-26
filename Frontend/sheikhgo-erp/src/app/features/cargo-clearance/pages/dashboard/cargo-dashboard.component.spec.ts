import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { AuthService } from '../../../../core/services/auth.service';
import { TenantContextService } from '../../../../core/services/tenant-context.service';
import { SubscriptionApiService } from '../../../../core/subscription/subscription-api.service';
import { CARGO_PERMISSIONS, CargoDashboardSummary, CargoShipmentListItem } from '../../models/cargo-clearance.models';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import { CargoDashboardComponent } from './cargo-dashboard.component';

const notInPlan = new HttpErrorResponse({
  status: 402,
  error: {
    code: 'MODULE_NOT_LICENSED',
    title: "CargoClear ERP isn't included in your Starter plan",
    detail: 'Ask SheikhGo to add CargoClear ERP to your subscription. Your data is not affected.'
  }
});
const serverError = new HttpErrorResponse({ status: 500, error: { message: 'Database is unavailable.' } });

const summary: CargoDashboardSummary = {
  totalShipments: 3, pendingClearance: 1, releasedCargo: 1, inTransitCount: 1, openFollowUpTasks: 2, activeImporters: 2,
  windowLabel: 'All time'
};
const shipment = {
  id: 9, shipmentNo: 'SHP-0009', importerId: 1, importerName: 'Acme Imports', transportMode: 'Air', destinationCity: 'Lahore',
  packageCount: 4, bookingDate: '2027-01-02T00:00:00Z', status: 'InTransit', currencyCode: 'USD', createdAt: '2027-01-02T00:00:00Z'
} as CargoShipmentListItem;

describe('CargoDashboardComponent', () => {
  let api: jasmine.SpyObj<CargoClearanceService>;

  function render(
    calls: { summary?: Observable<CargoDashboardSummary>; shipments?: Observable<CargoShipmentListItem[]>; tasks?: Observable<never[]>; demurrage?: Observable<never[]> },
    permissions: string[] = [CARGO_PERMISSIONS.manage, CARGO_PERMISSIONS.financeView]
  ): ComponentFixture<CargoDashboardComponent> {
    api = jasmine.createSpyObj<CargoClearanceService>('CargoClearanceService',
      ['getDashboardSummary', 'getShipments', 'getFollowUpTasks', 'getDemurrageRecords']);
    api.getDashboardSummary.and.returnValue(calls.summary ?? of(summary));
    api.getShipments.and.returnValue(calls.shipments ?? of([shipment]));
    api.getFollowUpTasks.and.returnValue(calls.tasks ?? of([]));
    api.getDemurrageRecords.and.returnValue(calls.demurrage ?? of([]));
    const subscriptions = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getMyEntitlements']);
    subscriptions.getMyEntitlements.and.returnValue(NEVER);
    TestBed.configureTestingModule({
      imports: [CargoDashboardComponent],
      providers: [
        provideRouter([]),
        { provide: CargoClearanceService, useValue: api },
        { provide: SubscriptionApiService, useValue: subscriptions },
        { provide: AuthService, useValue: { hasPermission: (p: string) => permissions.includes(p) } },
        { provide: TenantContextService, useValue: { companyChanged$: of<string>() } }
      ]
    });
    const fixture = TestBed.createComponent(CargoDashboardComponent);
    fixture.detectChanges();
    return fixture;
  }

  const text = (fixture: ComponentFixture<unknown>) => (fixture.nativeElement as HTMLElement).textContent ?? '';

  it('shows the not-in-plan message — no KPI cards, no wrong advice, no "New Shipment" — when the API answers 402', () => {
    const refused = throwError(() => notInPlan);
    const fixture = render({ summary: refused, shipments: refused, tasks: refused, demurrage: refused });
    const el = fixture.nativeElement as HTMLElement;

    expect(fixture.componentInstance.state).toBe('not-in-plan');
    expect(el.querySelector('sgs-module-not-in-plan h1')?.textContent).toContain("Cargo & Customs isn't included");
    expect(text(fixture)).not.toContain('New Shipment');
    expect(text(fixture)).not.toContain('Active Shipments');
    expect(text(fixture)).not.toContain('ensure the API is running');
    expect(el.querySelector('.alert')).toBeNull();
  });

  it('treats 402 from any of its calls as not in the plan, never as an empty list', () => {
    const fixture = render({ tasks: throwError(() => notInPlan) });

    expect(fixture.componentInstance.state).toBe('not-in-plan');
    expect(text(fixture)).not.toContain('No open follow-up tasks');
  });

  it('says a real failure is a failure: no zero KPIs, no create action, and Retry loads the page', () => {
    const fixture = render({ summary: throwError(() => serverError) });
    const el = fixture.nativeElement as HTMLElement;

    expect(fixture.componentInstance.state).toBe('error');
    expect(el.querySelector('.alert[role="alert"]')?.textContent).toContain('Database is unavailable.');
    expect(el.querySelector('sgs-module-not-in-plan')).toBeNull();
    expect(text(fixture)).not.toContain('Active Shipments');
    expect(text(fixture)).not.toContain('New Shipment');
    expect(text(fixture)).not.toContain('select a company in the top bar and ensure the API is running');

    api.getDashboardSummary.and.returnValue(of(summary));
    (el.querySelector('.alert button') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(fixture.componentInstance.state).toBe('ready');
    expect(text(fixture)).toContain('Active Shipments (All time)');
    expect(text(fixture)).toContain('SHP-0009');
    expect(text(fixture)).toContain('+ New Shipment');
  });

  it('does not show figures before they are loaded', () => {
    const fixture = render({ summary: NEVER });

    expect(fixture.componentInstance.state).toBe('loading');
    expect(text(fixture)).toContain('Loading the cargo dashboard…');
    expect(text(fixture)).not.toContain('Active Shipments');
    expect(text(fixture)).not.toContain('New Shipment');
  });

  it('keeps the page when an extra list fails, and says which one instead of "none"', () => {
    const fixture = render({ tasks: throwError(() => serverError), demurrage: throwError(() => serverError) });

    expect(fixture.componentInstance.state).toBe('ready');
    expect(text(fixture)).toContain('Follow-up tasks could not be loaded.');
    expect(text(fixture)).not.toContain('No open follow-up tasks right now.');
    expect(text(fixture)).toContain('Could not be loaded');
  });

  it('does not ask for demurrage without the finance permission, and says why the figure is missing', () => {
    const fixture = render({}, [CARGO_PERMISSIONS.manage]);

    expect(api.getDemurrageRecords).not.toHaveBeenCalled();
    expect(fixture.componentInstance.state).toBe('ready');
    expect(text(fixture)).toContain('Needs the cargo finance permission');
  });
});
