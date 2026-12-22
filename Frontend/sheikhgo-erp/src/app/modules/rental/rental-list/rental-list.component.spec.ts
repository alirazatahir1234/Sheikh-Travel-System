import { HttpErrorResponse } from '@angular/common/http';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { of, throwError } from 'rxjs';
import { RentalQuotation } from '../../../core/models/rental.model';
import { AuthService } from '../../../core/services/auth.service';
import { CustomerService } from '../../../core/services/customer.service';
import { RentalService } from '../../../core/services/rental.service';
import { VehicleService } from '../../../core/services/vehicle.service';
import { CurrencyTextPipe } from '../../../shared/pipes/money.pipes';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { RentalListComponent } from './rental-list.component';

const QUOTE: RentalQuotation = {
  vehicleId: 42,
  rateType: 'Daily',
  rateAmount: 1000,
  billableUnits: 2,
  baseCharge: 2000,
  discountAmount: 500,
  depositAmount: 0,
  estimatedTotal: 1500,
  currency: 'PKR'
};

/** What the envelope interceptor hands a component when the API refuses a request. */
function apiRefusal(message: string): HttpErrorResponse {
  return new HttpErrorResponse({ status: 400, error: { success: false, message } });
}

describe('RentalListComponent', () => {
  let fixture: ComponentFixture<RentalListComponent>;
  let component: RentalListComponent;
  let rentalService: jasmine.SpyObj<RentalService>;
  let toast: jasmine.SpyObj<UiToastService>;

  beforeEach(() => {
    rentalService = jasmine.createSpyObj<RentalService>('RentalService', ['getBookings', 'quote', 'createBooking', 'checkAvailability']);
    rentalService.getBookings.and.returnValue(of({ items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 }));
    rentalService.quote.and.returnValue(of(QUOTE));
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error']);

    TestBed.configureTestingModule({
      declarations: [RentalListComponent],
      imports: [ReactiveFormsModule, MatTableModule, CurrencyTextPipe],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: RentalService, useValue: rentalService },
        { provide: VehicleService, useValue: { getAll: () => of({ items: [] }) } },
        { provide: CustomerService, useValue: { getAll: () => of({ items: [] }) } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        { provide: UiToastService, useValue: toast },
        { provide: AuthService, useValue: { hasPermission: () => true } }
      ]
    });
    fixture = TestBed.createComponent(RentalListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  function el(): HTMLElement {
    return fixture.nativeElement as HTMLElement;
  }

  function fillBooking(discountAmount: number): void {
    component.createForm.patchValue({
      customerId: 3,
      vehicleId: 42,
      rateType: 'Daily',
      startDate: '2026-01-01',
      startTime: '10:00',
      endDate: '2026-01-03',
      endTime: '10:00',
      discountAmount
    });
  }

  // QA H-X6: text longer than its column came back from the API as HTTP 500.
  it('limits the location inputs to the size of their columns', () => {
    expect(el().querySelector<HTMLInputElement>('#rentalPickupLocation')!.maxLength).toBe(200);
    expect(el().querySelector<HTMLInputElement>('#rentalReturnLocation')!.maxLength).toBe(200);
  });

  // QA H2: a discount above the rental charge was accepted and the total silently became 0.
  describe('discount', () => {
    it('shows the API reason when the quote refuses a discount above the rental charge', () => {
      rentalService.quote.and.returnValue(throwError(() => apiRefusal('Discount cannot be more than the rental charge.')));
      fillBooking(99999);

      component.refreshQuote();
      fixture.detectChanges();

      expect(component.quoteText).toBeNull();
      expect(el().querySelector('.rental-quote-error')!.textContent).toContain('Discount cannot be more than the rental charge.');
      expect(el().querySelector('.rental-quote')).toBeNull();
    });

    it('shows the API reason when no rate exists, and clears it once a quote succeeds', () => {
      rentalService.quote.and.returnValue(throwError(() => apiRefusal('No active rate found for quotation.')));
      fillBooking(0);
      component.refreshQuote();
      expect(component.quoteError).toBe('No active rate found for quotation.');

      rentalService.quote.and.returnValue(of(QUOTE));
      component.refreshQuote();
      fixture.detectChanges();

      expect(component.quoteError).toBeNull();
      expect(el().querySelector('.rental-quote-error')).toBeNull();
      expect(el().querySelector('.rental-quote')!.textContent).toContain('2 ×');
    });

    it('flags a negative discount under the field and asks for no quote with it', () => {
      fillBooking(-50);
      component.createForm.get('discountAmount')!.markAsTouched();
      rentalService.quote.calls.reset();

      component.refreshQuote();
      fixture.detectChanges();

      expect(component.createForm.get('discountAmount')!.hasError('min')).toBeTrue();
      expect(component.fieldErrorMessage('discountAmount')).toBe('Discount cannot be negative.');
      expect(el().textContent).toContain('Discount cannot be negative.');
      expect(rentalService.quote).not.toHaveBeenCalled();

      component.create();
      expect(rentalService.createBooking).not.toHaveBeenCalled();
    });

    it('shows the API reason when saving is refused', () => {
      rentalService.createBooking.and.returnValue(throwError(() => apiRefusal('Discount cannot be more than the rental charge.')));
      fillBooking(99999);

      component.create();

      expect(toast.error).toHaveBeenCalledOnceWith('Discount cannot be more than the rental charge.');
      expect(component.creating).toBeFalse();
    });
  });
});
