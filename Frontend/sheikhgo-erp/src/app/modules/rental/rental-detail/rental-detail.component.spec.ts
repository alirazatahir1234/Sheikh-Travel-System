import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, Router } from '@angular/router';
import { of, Subject, throwError } from 'rxjs';
import { RentalBookingDetail } from '../../../core/models/rental.model';
import { AuthService } from '../../../core/services/auth.service';
import { RentalService } from '../../../core/services/rental.service';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { RentalDetailComponent } from './rental-detail.component';

function booking(status: string): RentalBookingDetail {
  return {
    id: 5,
    rentalNumber: 'RNT-7-00005',
    customerId: 3,
    customerName: 'Test Customer',
    vehicleId: 42,
    vehicleName: 'Corolla',
    registrationNumber: 'ABC-123',
    rateType: 'Daily',
    rateAmount: 1000,
    startAt: '2026-01-01T05:00:00Z',
    endAt: '2026-01-03T05:00:00Z',
    discountAmount: 0,
    totalAmount: 2000,
    depositAmount: 500,
    depositHeld: 0,
    depositRefunded: 0,
    damageCharges: 0,
    status,
    depositStatus: 'Pending',
    paymentStatus: 'Unpaid',
    paidAmount: 0
  } as RentalBookingDetail;
}

// QA H-X9: the detail page had no in-flight guard and no confirmation.
describe('RentalDetailComponent', () => {
  let fixture: ComponentFixture<RentalDetailComponent>;
  let component: RentalDetailComponent;
  let rentalService: jasmine.SpyObj<RentalService>;
  let toast: jasmine.SpyObj<UiToastService>;
  let dialog: jasmine.SpyObj<MatDialog>;
  let dialogClosed: Subject<boolean | undefined>;

  function setup(status = 'Confirmed'): void {
    rentalService = jasmine.createSpyObj<RentalService>('RentalService', [
      'getBooking', 'getPayments', 'confirm', 'cancel', 'pickup', 'returnVehicle', 'close', 'signAgreement', 'recordPayment'
    ]);
    rentalService.getBooking.and.returnValue(of(booking(status)));
    rentalService.getPayments.and.returnValue(of([]));
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error']);
    dialogClosed = new Subject<boolean | undefined>();
    dialog = jasmine.createSpyObj<MatDialog>('MatDialog', ['open']);
    dialog.open.and.returnValue({ afterClosed: () => dialogClosed.asObservable() } as never);

    TestBed.configureTestingModule({
      declarations: [RentalDetailComponent],
      imports: [ReactiveFormsModule],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: RentalService, useValue: rentalService },
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: { get: () => '5' } } } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        { provide: UiToastService, useValue: toast },
        { provide: MatDialog, useValue: dialog },
        { provide: AuthService, useValue: { hasPermission: () => true } }
      ]
    });
    fixture = TestBed.createComponent(RentalDetailComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  function button(label: string): HTMLButtonElement {
    const found = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button'))
      .find(b => b.textContent?.trim() === label);
    if (!found) throw new Error(`No "${label}" button on the page`);
    return found as HTMLButtonElement;
  }

  describe('record payment', () => {
    it('sends one request for a double click and disables the button until the API answers', () => {
      setup();
      const response = new Subject<number>();
      rentalService.recordPayment.and.returnValue(response);
      component.paymentForm.patchValue({ amount: 2500, paymentMethod: 'Cash' });

      component.recordPayment();
      component.recordPayment();
      fixture.detectChanges();

      expect(rentalService.recordPayment).toHaveBeenCalledTimes(1);
      expect(component.busy).toBeTrue();
      expect(button('Record payment').disabled).toBeTrue();

      response.next(77);
      response.complete();

      expect(component.busy).toBeFalse();
      expect(toast.success).toHaveBeenCalledOnceWith('Payment recorded');
      expect(rentalService.getBooking).toHaveBeenCalledTimes(2);
    });

    it('releases the guard and shows the API reason when the payment is refused', () => {
      setup();
      rentalService.recordPayment.and.returnValue(
        throwError(() => ({ error: { success: false, message: 'Cannot record payment on a cancelled rental.' } })));
      component.paymentForm.patchValue({ amount: 2500, paymentMethod: 'Cash' });

      component.recordPayment();

      expect(component.busy).toBeFalse();
      expect(toast.error).toHaveBeenCalledTimes(1);
      component.recordPayment();
      expect(rentalService.recordPayment).toHaveBeenCalledTimes(2);
    });
  });

  it('blocks every other action while one is in flight', () => {
    setup('Confirmed');
    rentalService.pickup.and.returnValue(new Subject<boolean>());

    component.pickup();
    component.pickup();
    component.confirm();
    component.close();
    component.returnVehicle();
    component.recordPayment();
    component.cancel();
    fixture.detectChanges();

    expect(rentalService.pickup).toHaveBeenCalledTimes(1);
    expect(rentalService.confirm).not.toHaveBeenCalled();
    expect(rentalService.close).not.toHaveBeenCalled();
    expect(rentalService.returnVehicle).not.toHaveBeenCalled();
    expect(rentalService.recordPayment).not.toHaveBeenCalled();
    expect(dialog.open).not.toHaveBeenCalled();
    expect(button('Mark picked up').disabled).toBeTrue();
    expect(button('Cancel').disabled).toBeTrue();
  });

  describe('cancel', () => {
    it('asks before cancelling and calls the API only after the user confirms', () => {
      setup('Confirmed');
      rentalService.cancel.and.returnValue(of(true));

      button('Cancel').click();

      expect(dialog.open).toHaveBeenCalledTimes(1);
      const [component_, config] = dialog.open.calls.mostRecent().args as [unknown, { data: ConfirmDialogData }];
      expect(component_).toBe(ConfirmDialogComponent);
      expect(config.data.message).toContain('RNT-7-00005');
      expect(rentalService.cancel).not.toHaveBeenCalled();

      dialogClosed.next(true);

      expect(rentalService.cancel).toHaveBeenCalledOnceWith(5);
      expect(toast.success).toHaveBeenCalledOnceWith('Cancelled');
    });

    it('does nothing when the user keeps the rental or closes the dialog', () => {
      setup('Draft');

      component.cancel();
      dialogClosed.next(false);
      component.cancel();
      dialogClosed.next(undefined);

      expect(rentalService.cancel).not.toHaveBeenCalled();
    });
  });
});
