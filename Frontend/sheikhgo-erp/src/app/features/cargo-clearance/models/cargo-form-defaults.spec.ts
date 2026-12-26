import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { EMPTY, of, throwError } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { CargoFollowUpsComponent } from '../pages/follow-ups/cargo-follow-ups.component';
import { CargoPartnersComponent } from '../pages/partners/cargo-partners.component';
import { CargoShipmentDetailComponent } from '../pages/shipment-detail/cargo-shipment-detail.component';
import { CargoShipmentsComponent } from '../pages/shipments/cargo-shipments.component';
import { CargoClearanceService } from '../services/cargo-clearance.service';
import { CargoShipmentDetail } from './cargo-clearance.models';

/** Audit repairs of 2026-12-24: what the cargo forms send, and what the shipment page says when the API refuses. */
describe('Cargo forms and errors', () => {
  let api: jasmine.SpyObj<CargoClearanceService>;

  function setup(params: Record<string, string> = {}) {
    api = jasmine.createSpyObj<CargoClearanceService>('CargoClearanceService', [
      'getCompanyDefaults', 'getPartners', 'getVendorBills', 'getDemurrageRecords', 'getShipments', 'getImporters',
      'createPartner', 'createShipment', 'getFollowUpTasks', 'createFollowUpTask', 'getShipmentById',
      'getCustomsByShipment', 'getInvoicesByShipment', 'getProfitability', 'getDeliveriesByShipment', 'addTrackingEvent',
    ]);
    api.getCompanyDefaults.and.returnValue(of({ country: 'Saudi Arabia', currencyCode: 'SAR' }));
    for (const list of ['getPartners', 'getVendorBills', 'getDemurrageRecords', 'getShipments', 'getImporters',
      'getFollowUpTasks', 'getCustomsByShipment', 'getInvoicesByShipment', 'getDeliveriesByShipment'] as const) {
      (api[list] as jasmine.Spy).and.returnValue(of([]));
    }
    api.getProfitability.and.returnValue(EMPTY);
    api.createPartner.and.returnValue(of({ id: 1 }));
    api.createShipment.and.returnValue(of({ id: 1 }));
    api.createFollowUpTask.and.returnValue(of({ id: 1 }));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: CargoClearanceService, useValue: api },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap(params), queryParamMap: convertToParamMap({}) } } },
      ],
    });
  }

  it('sends a partner with the company currency and country, not a fixed UAE and AED', () => {
    setup();
    const page = TestBed.createComponent(CargoPartnersComponent);
    page.detectChanges();
    page.componentInstance.partnerForm.partnerCode = 'P-1';
    page.componentInstance.partnerForm.name = 'Sample Partner';
    page.componentInstance.savePartner();
    expect(api.createPartner).toHaveBeenCalledWith(jasmine.objectContaining({ country: 'Saudi Arabia', currencyCode: 'SAR' }));
  });

  it('asks for the currency when the company has none', () => {
    setup();
    api.getCompanyDefaults.and.returnValue(of({ country: null, currencyCode: null }));
    const page = TestBed.createComponent(CargoPartnersComponent);
    page.detectChanges();
    page.componentInstance.partnerForm.partnerCode = 'P-1';
    page.componentInstance.partnerForm.name = 'Sample Partner';
    page.componentInstance.savePartner();
    expect(api.createPartner).not.toHaveBeenCalled();
    expect(page.componentInstance.errorMessage).toContain('currency');
  });

  it('starts a booking with no assumed origin and the company currency', () => {
    setup();
    const page = TestBed.createComponent(CargoShipmentsComponent);
    page.detectChanges();
    expect(page.componentInstance.form.originCountry).toBe('');
    expect(page.componentInstance.form.originCity).toBe('');
    expect(page.componentInstance.form.currencyCode).toBe('SAR');
  });

  it('creates a follow-up with a priority the API accepts', () => {
    setup();
    const page = TestBed.createComponent(CargoFollowUpsComponent);
    page.detectChanges();
    page.componentInstance.form.shipmentId = 5;
    page.componentInstance.form.taskTitle = 'Collect the packing list';
    page.componentInstance.saveFollowUp();
    expect(api.createFollowUpTask).toHaveBeenCalledWith(jasmine.objectContaining({ priority: 'Medium' }));
  });

  it('says so and offers another try when the shipment does not load', () => {
    setup({ id: '7' });
    api.getShipmentById.and.returnValue(throwError(() => ({ status: 500, error: null })));
    const page = TestBed.createComponent(CargoShipmentDetailComponent);
    page.detectChanges();
    const el: HTMLElement = page.nativeElement;
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('could not be loaded');
    (el.querySelector('[role="alert"] button') as HTMLButtonElement).click();
    expect(api.getShipmentById).toHaveBeenCalledTimes(2);
  });

  it('shows the reason when a status change is refused', () => {
    setup({ id: '7' });
    api.getShipmentById.and.returnValue(of({ summary: { id: 7, shipmentNo: 'SGC-1', status: 'DutyPending' }, trackingHistory: [], packages: [], documents: [], tasks: [] } as unknown as CargoShipmentDetail));
    api.addTrackingEvent.and.returnValue(throwError(() => ({ status: 409, error: { detail: 'Duty on this shipment is not fully paid yet.' } })));
    const page = TestBed.createComponent(CargoShipmentDetailComponent);
    page.componentInstance.ngOnInit();
    page.componentInstance.addTracking();
    expect(page.componentInstance.errorMessage).toBe('Duty on this shipment is not fully paid yet.');
  });
});
