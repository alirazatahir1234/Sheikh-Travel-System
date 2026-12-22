import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { MatTableModule } from '@angular/material/table';
import { of, Subject } from 'rxjs';
import { RentalRate } from '../../../core/models/rental.model';
import { AuthService } from '../../../core/services/auth.service';
import { RentalService } from '../../../core/services/rental.service';
import { VehicleService } from '../../../core/services/vehicle.service';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { RentalRatesComponent } from './rental-rates.component';

const RATE: RentalRate = {
  id: 11,
  vehicleId: null,
  rateType: 'Daily',
  amount: 5000,
  depositAmount: 0,
  currency: 'PKR',
  isActive: true,
  notes: null
};

describe('RentalRatesComponent', () => {
  let fixture: ComponentFixture<RentalRatesComponent>;
  let component: RentalRatesComponent;
  let rentalService: jasmine.SpyObj<RentalService>;
  let toast: jasmine.SpyObj<UiToastService>;
  let dialog: jasmine.SpyObj<MatDialog>;
  let dialogClosed: Subject<boolean | undefined>;

  function setup(permissions: string[] = ['Rental.View', 'Rental.Rates']): void {
    rentalService = jasmine.createSpyObj<RentalService>('RentalService', ['getRates', 'createRate', 'updateRate', 'deleteRate']);
    rentalService.getRates.and.returnValue(of({ items: [RATE], totalCount: 1, page: 1, pageSize: 50, totalPages: 1 }));
    rentalService.createRate.and.returnValue(of(12));
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error']);
    dialogClosed = new Subject<boolean | undefined>();
    dialog = jasmine.createSpyObj<MatDialog>('MatDialog', ['open']);
    dialog.open.and.returnValue({ afterClosed: () => dialogClosed.asObservable() } as never);

    TestBed.configureTestingModule({
      declarations: [RentalRatesComponent],
      imports: [ReactiveFormsModule, MatTableModule],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: RentalService, useValue: rentalService },
        { provide: VehicleService, useValue: { getAll: () => of({ items: [] }) } },
        { provide: UiToastService, useValue: toast },
        { provide: MatDialog, useValue: dialog },
        { provide: AuthService, useValue: { hasPermission: (p: string) => permissions.includes(p) } }
      ]
    });
    fixture = TestBed.createComponent(RentalRatesComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  function el(): HTMLElement {
    return fixture.nativeElement as HTMLElement;
  }

  // QA H-X8: the API requires Rental.Rates to write a rate; Rental.Manage alone answered 403.
  describe('rate controls follow the API permission', () => {
    it('hides Add, Deactivate and Delete from a user who holds Rental.Manage but not Rental.Rates', () => {
      setup(['Rental.View', 'Rental.Manage']);

      expect(component.canManageRates).toBeFalse();
      expect(el().querySelector('#addRateTitle')).toBeNull();
      expect(el().querySelector('.rental-row-actions')).toBeNull();
      expect(el().querySelector('table')!.textContent).toContain('Daily');
    });

    it('shows them to a user who holds Rental.Rates', () => {
      setup(['Rental.View', 'Rental.Rates']);

      expect(component.canManageRates).toBeTrue();
      expect(el().querySelector('#addRateTitle')).not.toBeNull();
      expect(el().querySelector('.rental-row-actions')!.textContent).toContain('Delete');
    });
  });

  // QA H-X9: Delete acted on a single click; Deactivate and Delete could be sent twice.
  describe('row actions', () => {
    function rowButton(label: string): HTMLButtonElement {
      const found = Array.from(el().querySelectorAll('.rental-row-actions button'))
        .find(b => b.textContent?.trim() === label);
      if (!found) throw new Error(`No "${label}" button in the rates table`);
      return found as HTMLButtonElement;
    }

    it('asks before deleting a rate and deletes only after the user confirms', () => {
      setup();
      rentalService.deleteRate.and.returnValue(of(true));

      rowButton('Delete').click();

      expect(dialog.open).toHaveBeenCalledTimes(1);
      const [dialogComponent, config] = dialog.open.calls.mostRecent().args as [unknown, { data: ConfirmDialogData }];
      expect(dialogComponent).toBe(ConfirmDialogComponent);
      expect(config.data.message).toContain('Daily rate for the fleet default');
      expect(rentalService.deleteRate).not.toHaveBeenCalled();

      dialogClosed.next(true);

      expect(rentalService.deleteRate).toHaveBeenCalledOnceWith(11);
      expect(toast.success).toHaveBeenCalledOnceWith('Rate deleted');
      expect(component.busyRateId).toBeNull();
    });

    it('keeps the rate when the user declines', () => {
      setup();

      component.remove(RATE);
      dialogClosed.next(false);

      expect(rentalService.deleteRate).not.toHaveBeenCalled();
    });

    it('sends one request for a double click on Deactivate and disables the row actions meanwhile', () => {
      setup();
      const response = new Subject<boolean>();
      rentalService.updateRate.and.returnValue(response);

      component.deactivate(RATE);
      component.deactivate(RATE);
      component.remove(RATE);
      fixture.detectChanges();

      expect(rentalService.updateRate).toHaveBeenCalledOnceWith(11, jasmine.objectContaining({ isActive: false, amount: 5000 }));
      expect(dialog.open).not.toHaveBeenCalled();
      expect(rowButton('Deactivate').disabled).toBeTrue();
      expect(rowButton('Delete').disabled).toBeTrue();

      response.next(true);
      response.complete();

      expect(component.busyRateId).toBeNull();
      expect(toast.success).toHaveBeenCalledOnceWith('Rate deactivated');
    });
  });

  // QA H1 (VR-005): a rate of 0 could be saved because the form started at 0 with Save enabled.
  describe('rate amount', () => {
    it('starts empty, so Save is disabled until an amount is entered', () => {
      setup();

      expect(component.form.get('amount')!.value).toBeNull();
      expect(component.form.invalid).toBeTrue();
      expect(el().querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBeTrue();
    });

    it('refuses zero and negative amounts and accepts the smallest positive one', () => {
      setup();
      const amount = component.form.get('amount')!;

      amount.setValue(0);
      expect(amount.hasError('min')).toBeTrue();
      amount.setValue(-5);
      expect(amount.hasError('min')).toBeTrue();
      amount.setValue(0.01);
      expect(amount.valid).toBeTrue();
    });

    it('does not call the API for a zero amount and tells the user why', () => {
      setup();
      const amount = component.form.get('amount')!;
      amount.setValue(0);
      amount.markAsTouched();
      fixture.detectChanges();

      component.create();

      expect(rentalService.createRate).not.toHaveBeenCalled();
      expect(el().querySelector('#rateAmountError')!.textContent).toContain('Rate amount must be greater than zero.');
    });

    it('saves a positive amount and leaves the amount empty, not zero, for the next rate', () => {
      setup();
      component.form.patchValue({ amount: 7500, depositAmount: 1000 });

      component.create();

      expect(rentalService.createRate).toHaveBeenCalledOnceWith(jasmine.objectContaining({ amount: 7500, depositAmount: 1000 }));
      expect(component.form.get('amount')!.value).toBeNull();
      expect(component.showAmountError()).toBeFalse();
    });

    it('keeps the deposit optional: zero is valid and the label says so', () => {
      setup();
      component.form.patchValue({ amount: 7500, depositAmount: 0 });

      expect(component.form.valid).toBeTrue();
      expect(el().querySelector('label[for="rateDeposit"]')!.textContent).toContain('optional');
      expect(el().querySelector('label[for="rateDeposit"]')!.textContent).toContain('0 = no deposit');
    });
  });
});
