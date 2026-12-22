import { HttpErrorResponse } from '@angular/common/http';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, convertToParamMap, Router } from '@angular/router';
import { of, Subject, throwError } from 'rxjs';
import { PaymentService } from '../../../core/services/payment.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { CurrencyTextPipe } from '../../../shared/pipes/money.pipes';
import { PaymentFormComponent } from './payment-form.component';

describe('PaymentFormComponent', () => {
  let fixture: ComponentFixture<PaymentFormComponent>;
  let component: PaymentFormComponent;
  let payments: jasmine.SpyObj<PaymentService>;
  let toast: jasmine.SpyObj<UiToastService>;
  let router: jasmine.SpyObj<Router>;

  function setup(query: Record<string, string> = {}): void {
    payments = jasmine.createSpyObj<PaymentService>('PaymentService', ['create']);
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error']);
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));

    TestBed.configureTestingModule({
      declarations: [PaymentFormComponent],
      imports: [ReactiveFormsModule, CurrencyTextPipe],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: PaymentService, useValue: payments },
        { provide: UiToastService, useValue: toast },
        { provide: Router, useValue: router },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(query) } } }
      ]
    });
    fixture = TestBed.createComponent(PaymentFormComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  function errors(): string[] {
    return Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.stb-error'))
      .map(el => (el.textContent ?? '').trim());
  }

  function submitButton(): HTMLButtonElement {
    return (fixture.nativeElement as HTMLElement).querySelector('button[type="submit"]') as HTMLButtonElement;
  }

  function fill(bookingId: number | null, amount: number | null): void {
    component.form.patchValue({ bookingId, amount });
    fixture.detectChanges();
  }

  it('tells the user what is missing instead of doing nothing on an empty submit', () => {
    setup();

    component.submit();
    fixture.detectChanges();

    expect(payments.create).not.toHaveBeenCalled();
    expect(errors()).toEqual(['Enter the booking ID.', 'Enter the amount.']);
    const amount = (fixture.nativeElement as HTMLElement).querySelector('#payment-amount') as HTMLElement;
    expect(amount.getAttribute('aria-invalid')).toBe('true');
    expect(amount.getAttribute('aria-describedby')).toBe('payment-amount-error');
  });

  it('refuses a zero or negative amount with a message', () => {
    setup();

    for (const amount of [0, -500]) {
      fill(42, amount);
      component.submit();
      fixture.detectChanges();

      expect(errors()).withContext(String(amount)).toEqual(['Enter an amount greater than zero.']);
    }
    expect(payments.create).not.toHaveBeenCalled();
  });

  it('refuses more than two decimal places and a booking ID that is not a whole positive number', () => {
    setup();

    fill(42, 10.005);
    component.submit();
    fixture.detectChanges();
    expect(errors()).toEqual(['Use at most two decimal places.']);

    fill(0, 100);
    component.submit();
    fixture.detectChanges();
    expect(errors()).toEqual(['Enter a valid booking ID.']);

    fill(4.5, 100);
    component.submit();
    fixture.detectChanges();
    expect(errors()).toEqual(['Enter a valid booking ID.']);

    expect(payments.create).not.toHaveBeenCalled();
  });

  it('accepts an amount with paise, as the API does', () => {
    setup();
    payments.create.and.returnValue(of(7));

    fill(42, 0.5);
    component.submit();

    expect(payments.create).toHaveBeenCalledOnceWith(
      jasmine.objectContaining({ bookingId: 42, amount: 0.5, paymentMethod: 'Cash' }));
    expect(toast.success).toHaveBeenCalledWith('Payment recorded.');
    expect(router.navigate).toHaveBeenCalledWith(['/payments']);
  });

  it('records the payment once when Record Payment is hit twice while the request is in flight', () => {
    setup();
    const pending = new Subject<number>();
    payments.create.and.returnValue(pending.asObservable());
    fill(42, 1500);

    component.submit();
    component.submit();
    fixture.detectChanges();

    expect(payments.create).toHaveBeenCalledTimes(1);
    expect(submitButton().disabled).toBeTrue();
  });

  it('shows why the server refused a payment above the remaining balance, and lets the user correct it', () => {
    setup();
    payments.create.and.returnValue(throwError(() => new HttpErrorResponse({
      status: 200,
      error: { success: false, message: 'Payment amount exceeds remaining balance of 500.00.' }
    })));
    fill(42, 900);

    component.submit();
    fixture.detectChanges();

    expect(toast.error).toHaveBeenCalledWith('Payment amount exceeds remaining balance of 500.00.');
    expect(component.loading).toBeFalse();
    expect(submitButton().disabled).toBeFalse();
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('prefills the remaining balance with its paise and returns to the booking after saving', () => {
    setup({ bookingId: '42', amount: '999.50' });
    payments.create.and.returnValue(of(7));

    expect(component.form.value.bookingId).toBe(42);
    expect(component.form.value.amount).toBe(999.5);

    component.submit();

    expect(router.navigate).toHaveBeenCalledWith(['/bookings', 42]);
  });
});
