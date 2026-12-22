import { Component, OnInit } from '@angular/core';
import { FormBuilder, FormGroup, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { PaymentService } from '../../../core/services/payment.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { PaymentMethod } from '../../../core/models/payment.model';
import { apiErrorMessage } from '../../../core/utils/api-error.util';

@Component({
  standalone: false,
  selector: 'app-payment-form',
  templateUrl: './payment-form.component.html',
  styleUrls: ['./payment-form.component.scss']
})
export class PaymentFormComponent implements OnInit {
  form: FormGroup;
  loading = false;
  methods: PaymentMethod[] = ['Cash', 'Card', 'BankTransfer'];
  /** When opened from booking detail / “pay remaining”, return there after save. */
  private returnToBookingId: number | null = null;

  constructor(
    private fb: FormBuilder,
    private paymentService: PaymentService,
    private router: Router,
    private route: ActivatedRoute,
    private toast: UiToastService
  ) {
    this.form = this.fb.group({
      bookingId: [null, [Validators.required, Validators.min(1), Validators.pattern(/^\d+$/)]],
      // The API takes any amount above zero and stores two decimals.
      amount: [null, [Validators.required, Validators.min(0.01), Validators.pattern(/^\d+(\.\d{1,2})?$/)]],
      paymentMethod: ['Cash', Validators.required],
      transactionReference: ['']
    });
  }

  ngOnInit(): void {
    const q = this.route.snapshot.queryParamMap;
    const bidRaw = q.get('bookingId');
    const amtRaw = q.get('amount');
    const patch: { bookingId?: number; amount?: number } = {};

    if (bidRaw != null && bidRaw !== '') {
      const n = Number(bidRaw);
      if (Number.isFinite(n) && n >= 1) {
        patch.bookingId = Math.floor(n);
        this.returnToBookingId = patch.bookingId;
      }
    }
    if (amtRaw != null && amtRaw !== '') {
      const a = Number(amtRaw);
      // Keep the paise: a remaining balance of 999.50 must not be prefilled as 999.
      if (Number.isFinite(a) && a > 0) patch.amount = Math.round(a * 100) / 100;
    }
    if (Object.keys(patch).length) this.form.patchValue(patch);
  }

  /** The booking ID message to show, once the user has been in the field or tried to save. */
  get bookingIdError(): string | null {
    const control = this.form.get('bookingId');
    if (!control || control.valid || !(control.touched || control.dirty)) return null;
    return control.hasError('required') ? 'Enter the booking ID.' : 'Enter a valid booking ID.';
  }

  /** The amount message to show, once the user has been in the field or tried to save. */
  get amountError(): string | null {
    const control = this.form.get('amount');
    if (!control || control.valid || !(control.touched || control.dirty)) return null;
    if (control.hasError('required')) return 'Enter the amount.';
    if (Number(control.value) <= 0) return 'Enter an amount greater than zero.';
    return 'Use at most two decimal places.';
  }

  submit(): void {
    // A second click or Enter while the request is in flight must not record the payment twice.
    if (this.loading) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.loading = true;
    this.paymentService.create(this.form.value).subscribe({
      next: () => {
        this.toast.success('Payment recorded.');
        if (this.returnToBookingId != null) {
          this.router.navigate(['/bookings', this.returnToBookingId]);
        } else {
          this.router.navigate(['/payments']);
        }
      },
      error: (err: unknown) => {
        this.loading = false;
        // The API says why, e.g. "Payment amount exceeds remaining balance of 500.00."
        this.toast.error(apiErrorMessage(err, 'Failed to record payment.'));
      }
    });
  }
}
