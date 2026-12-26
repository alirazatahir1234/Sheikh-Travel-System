import { Component, OnInit } from '@angular/core';
import { FormBuilder, FormGroup, Validators } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { MatTableDataSource } from '@angular/material/table';
import { finalize } from 'rxjs';
import { RentalService } from '../../../core/services/rental.service';
import { VehicleService } from '../../../core/services/vehicle.service';
import { RentalRate } from '../../../core/models/rental.model';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';

@Component({
  standalone: false,
  selector: 'app-rental-rates',
  templateUrl: './rental-rates.component.html',
  styleUrls: ['./rental-rates.component.scss']
})
export class RentalRatesComponent implements OnInit {
  displayedColumns = ['vehicle', 'rateType', 'amount', 'depositAmount', 'currency', 'isActive', 'actions'];
  dataSource = new MatTableDataSource<RentalRate>();
  loading = true;
  saving = false;
  /** The rate whose Deactivate / Delete is waiting for the API; row actions are disabled meanwhile. */
  busyRateId: number | null = null;
  error: string | null = null;
  form: FormGroup;
  vehicles: Array<{ id: number; name?: string; registrationNumber?: string }> = [];
  rateTypes = ['Hourly', 'Daily', 'Weekly', 'Monthly'];

  constructor(
    private fb: FormBuilder,
    private rentalService: RentalService,
    private vehicleService: VehicleService,
    private toast: UiToastService,
    private dialog: MatDialog,
    public auth: AuthService
  ) {
    this.form = this.fb.group({
      vehicleId: [null],
      rateType: ['Daily', Validators.required],
      // No default amount: a rate of zero prices every booking at zero, and the API refuses it.
      amount: [null, [Validators.required, Validators.min(0.01)]],
      // Zero is a valid deposit: it means the rate takes none.
      depositAmount: [0, Validators.min(0)],
      currency: ['PKR', Validators.maxLength(10)],
      notes: ['']
    });
  }

  /**
   * Add / Deactivate / Delete are offered only with Rental.Rates, the permission the API demands for
   * writing rates. Rental.Manage covers bookings, not tariffs: showing these controls for it led to 403.
   */
  get canManageRates(): boolean {
    return this.auth.hasPermission('Rental.Rates');
  }

  ngOnInit(): void {
    this.vehicleService.getAll(1, 200).subscribe({
      next: r => { this.vehicles = r.items as any[]; },
      error: () => undefined
    });
    this.load();
  }

  load(): void {
    this.loading = true;
    this.error = null;
    this.rentalService.getRates().subscribe({
      next: r => { this.dataSource.data = r.items; this.loading = false; },
      error: () => {
        this.loading = false;
        this.error = 'Unable to load rental rates';
        this.toast.error('Failed to load rates');
      }
    });
  }

  retryLoad(): void { this.load(); }

  trackById(_index: number, row: RentalRate): number {
    return row.id;
  }

  showAmountError(): boolean {
    const control = this.form.get('amount');
    return !!control && control.invalid && (control.touched || control.dirty);
  }

  amountErrorMessage(): string {
    const control = this.form.get('amount');
    if (control?.hasError('required')) return 'Enter the rate amount.';
    if (control?.hasError('min')) return 'Rate amount must be greater than zero.';
    return '';
  }

  activeStatusClass(isActive: boolean): string {
    return isActive ? 'ops-status--green' : 'ops-status--cancelled';
  }

  create(): void {
    if (this.form.invalid || this.saving) return;
    this.saving = true;
    const v = this.form.value;
    this.rentalService.createRate({
      vehicleId: v.vehicleId || null,
      rateType: v.rateType,
      amount: +v.amount,
      depositAmount: +v.depositAmount || 0,
      currency: v.currency || 'PKR',
      notes: v.notes || null
    }).subscribe({
      next: () => {
        this.saving = false;
        this.toast.success('Rate created');
        this.form.patchValue({ depositAmount: 0, notes: '' });
        // reset() also clears touched, so the empty amount is not flagged until the user leaves it again.
        this.form.get('amount')?.reset(null);
        this.load();
      },
      error: e => {
        this.saving = false;
        this.toast.error(e?.error?.message || 'Create failed');
      }
    });
  }

  deactivate(row: RentalRate): void {
    if (this.busyRateId !== null) return;
    this.busyRateId = row.id;
    this.rentalService.updateRate(row.id, {
      vehicleId: row.vehicleId ?? null,
      rateType: row.rateType,
      amount: row.amount,
      depositAmount: row.depositAmount,
      currency: row.currency,
      isActive: false,
      notes: row.notes
    }).pipe(finalize(() => { this.busyRateId = null; })).subscribe({
      next: () => { this.toast.success('Rate deactivated'); this.load(); },
      error: e => this.toast.error(apiErrorMessage(e, 'Update failed'))
    });
  }

  remove(row: RentalRate): void {
    if (this.busyRateId !== null) return;
    this.dialog
      .open<ConfirmDialogComponent, ConfirmDialogData, boolean>(ConfirmDialogComponent, {
        width: '440px',
        data: {
          title: 'Delete rate',
          message: `Delete the ${row.rateType} rate for ${row.vehicleName || 'the fleet default'}? New quotes and bookings will no longer use it. Existing bookings keep their price.`,
          confirmText: 'Delete rate',
          confirmColor: 'warn'
        }
      })
      .afterClosed()
      .subscribe(confirmed => {
        if (!confirmed || this.busyRateId !== null) return;
        this.busyRateId = row.id;
        this.rentalService.deleteRate(row.id).pipe(finalize(() => { this.busyRateId = null; })).subscribe({
          next: () => { this.toast.success('Rate deleted'); this.load(); },
          error: e => this.toast.error(apiErrorMessage(e, 'Delete failed'))
        });
      });
  }
}
