import { Component, OnInit } from '@angular/core';
import { FormBuilder, FormGroup, Validators } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, Router } from '@angular/router';
import { Observable, finalize } from 'rxjs';
import { RentalService } from '../../../core/services/rental.service';
import { RentalBookingDetail, RentalPayment } from '../../../core/models/rental.model';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';

@Component({
  standalone: false,
  selector: 'app-rental-detail',
  templateUrl: './rental-detail.component.html',
  styleUrls: ['./rental-detail.component.scss']
})
export class RentalDetailComponent implements OnInit {
  booking: RentalBookingDetail | null = null;
  payments: RentalPayment[] = [];
  loading = true;
  error: string | null = null;
  /**
   * True while one action of this page (confirm, cancel, pickup, return, close, sign, payment) is waiting
   * for the API. Every action button is disabled meanwhile and a second call is dropped: a double click
   * on "Record payment" used to store the payment twice.
   */
  busy = false;
  pickupForm: FormGroup;
  returnForm: FormGroup;
  paymentForm: FormGroup;
  signForm: FormGroup;

  constructor(
    private route: ActivatedRoute,
    private router: Router,
    private rentalService: RentalService,
    private fb: FormBuilder,
    private toast: UiToastService,
    private dialog: MatDialog,
    public auth: AuthService
  ) {
    this.pickupForm = this.fb.group({
      odometer: [null],
      fuelLevel: [''],
      notes: [''],
      holdDeposit: [true]
    });
    this.returnForm = this.fb.group({
      odometer: [null],
      fuelLevel: [''],
      notes: [''],
      damageCharges: [0],
      damageNotes: [''],
      depositRefund: [null]
    });
    this.paymentForm = this.fb.group({
      amount: [null, [Validators.required, Validators.min(0.01)]],
      paymentMethod: ['Cash', Validators.required],
      transactionReference: [''],
      notes: ['']
    });
    this.signForm = this.fb.group({
      signedBy: ['', Validators.required]
    });
  }

  get canManage(): boolean {
    return this.auth.hasPermission('Rental.Manage');
  }

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      void this.router.navigate(['/rental']);
      return;
    }
    this.reload(id);
  }

  reload(id = this.booking?.id): void {
    if (!id) return;
    this.loading = true;
    this.error = null;
    this.rentalService.getBooking(id).subscribe({
      next: b => {
        this.booking = b;
        this.loading = false;
        this.paymentForm.patchValue({ amount: Math.max(0, (b.totalAmount + b.depositAmount) - b.paidAmount) });
      },
      error: () => { this.loading = false; this.error = 'Failed to load rental.'; }
    });
    this.rentalService.getPayments(id).subscribe({
      next: p => { this.payments = p; },
      error: () => { this.payments = []; }
    });
  }

  confirm(): void {
    const id = this.booking?.id;
    if (!id) return;
    this.run(() => this.rentalService.confirm(id), 'Confirmed', 'Confirm failed');
  }

  cancel(): void {
    if (!this.booking || this.busy) return;
    const booking = this.booking;
    this.dialog
      .open<ConfirmDialogComponent, ConfirmDialogData, boolean>(ConfirmDialogComponent, {
        width: '440px',
        data: {
          title: 'Cancel rental',
          message: `Cancel rental ${booking.rentalNumber}? The vehicle becomes free for this period again. A cancelled rental cannot be reopened.`,
          confirmText: 'Cancel rental',
          cancelText: 'Keep rental',
          confirmColor: 'warn'
        }
      })
      .afterClosed()
      .subscribe(confirmed => {
        if (!confirmed) return;
        this.run(() => this.rentalService.cancel(booking.id), 'Cancelled', 'Cancel failed');
      });
  }

  pickup(): void {
    const id = this.booking?.id;
    if (!id) return;
    const v = this.pickupForm.value;
    this.run(() => this.rentalService.pickup(id, {
      odometer: v.odometer,
      fuelLevel: v.fuelLevel || null,
      notes: v.notes || null,
      holdDeposit: !!v.holdDeposit
    }), 'Picked up', 'Pickup failed');
  }

  returnVehicle(): void {
    const id = this.booking?.id;
    if (!id) return;
    const v = this.returnForm.value;
    this.run(() => this.rentalService.returnVehicle(id, {
      odometer: v.odometer,
      fuelLevel: v.fuelLevel || null,
      notes: v.notes || null,
      damageCharges: +v.damageCharges || 0,
      damageNotes: v.damageNotes || null,
      depositRefund: v.depositRefund
    }), 'Returned', 'Return failed');
  }

  close(): void {
    const id = this.booking?.id;
    if (!id) return;
    this.run(() => this.rentalService.close(id), 'Closed', 'Close failed');
  }

  sign(): void {
    const id = this.booking?.id;
    if (!id || this.signForm.invalid) return;
    const signedBy = this.signForm.value.signedBy;
    this.run(() => this.rentalService.signAgreement(id, { signedBy }), 'Agreement signed', 'Sign failed');
  }

  recordPayment(): void {
    const id = this.booking?.id;
    if (!id || this.paymentForm.invalid) return;
    const v = this.paymentForm.value;
    this.run(() => this.rentalService.recordPayment(id, {
      amount: +v.amount,
      paymentMethod: v.paymentMethod,
      transactionReference: v.transactionReference || null,
      notes: v.notes || null
    }), 'Payment recorded', 'Payment failed');
  }

  /**
   * Sends one action to the API. While it is in flight `busy` blocks every other action, so a double
   * click cannot send the request twice; `busy` is released when the request ends, either way.
   * The request is built only after the guard, hence the factory.
   */
  private run(request: () => Observable<unknown>, done: string, failed: string): void {
    if (this.busy) return;
    this.busy = true;
    request().pipe(finalize(() => { this.busy = false; })).subscribe({
      next: () => { this.toast.success(done); this.reload(); },
      error: e => this.toast.error(apiErrorMessage(e, failed))
    });
  }
}
