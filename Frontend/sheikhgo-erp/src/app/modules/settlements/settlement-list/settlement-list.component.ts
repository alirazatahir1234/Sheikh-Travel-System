import { Component, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, FormGroup, ValidationErrors, Validators } from '@angular/forms';
import { MatTableDataSource } from '@angular/material/table';
import { Router } from '@angular/router';
import { SettlementService } from '../../../core/services/settlement.service';
import { DriverService } from '../../../core/services/driver.service';
import { Settlement } from '../../../core/models/settlement.model';
import { DriverListItem } from '../../../core/models/driver.model';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';

/** A settlement period cannot end before it starts. Both values are `yyyy-MM-dd` strings of a date input. */
export function settlementPeriodOrder(group: AbstractControl): ValidationErrors | null {
  const start = group.get('periodStart')?.value as string | null;
  const end = group.get('periodEnd')?.value as string | null;
  return start && end && end < start ? { periodOrder: true } : null;
}

type DraftField = 'driverId' | 'periodStart' | 'periodEnd';

@Component({
  standalone: false,
  selector: 'app-settlement-list',
  templateUrl: './settlement-list.component.html',
  styleUrls: ['./settlement-list.component.scss']
})
export class SettlementListComponent implements OnInit {
  displayedColumns = ['driverName', 'period', 'grossCollected', 'fuelDeducted', 'payable', 'status', 'actions'];
  dataSource = new MatTableDataSource<Settlement>();
  drivers: DriverListItem[] = [];
  loading = true;
  error: string | null = null;
  generating = false;
  filterForm: FormGroup;
  draftForm: FormGroup;

  statusOptions = [
    { value: '', label: 'All' },
    { value: 'Draft', label: 'Draft' },
    { value: 'Approved', label: 'Approved' },
    { value: 'Paid', label: 'Paid' }
  ];

  statusColors: Record<string, string> = {
    Draft: '#757575',
    Approved: '#1565c0',
    Paid: '#2e7d32'
  };

  constructor(
    private fb: FormBuilder,
    private settlementService: SettlementService,
    private driverService: DriverService,
    private router: Router,
    private toast: UiToastService,
    private auth: AuthService
  ) {
    this.filterForm = this.fb.group({ driverId: [null], status: [''] });
    this.draftForm = this.fb.group({
      driverId: [null, Validators.required],
      periodStart: ['', Validators.required],
      periodEnd: ['', Validators.required],
      adjustments: [0]
    }, { validators: settlementPeriodOrder });
  }

  get canManage(): boolean {
    return this.auth.hasPermission('Settlement.Manage');
  }

  /** A required draft field shows its message once the user has been in it (or tried to generate). */
  showRequired(field: DraftField): boolean {
    const control = this.draftForm.get(field);
    return !!control && control.hasError('required') && (control.touched || control.dirty);
  }

  /** Both dates are set and the end is before the start. */
  get periodOrderInvalid(): boolean {
    return this.draftForm.hasError('periodOrder');
  }

  /** Why Generate is disabled: what is still missing, in the order of the form. Empty when nothing is. */
  get draftHint(): string {
    const labels: Record<DraftField, string> = {
      driverId: 'a driver',
      periodStart: 'the period start',
      periodEnd: 'the period end'
    };
    const missing = (Object.keys(labels) as DraftField[])
      .filter(field => this.draftForm.get(field)?.hasError('required'))
      .map(field => labels[field]);
    if (!missing.length) return '';
    const last = missing.pop() as string;
    return `To generate a draft, select ${missing.length ? `${missing.join(', ')} and ${last}` : last}.`;
  }

  ngOnInit(): void {
    this.driverService.getAll(1, 200).subscribe({
      next: r => { this.drivers = r.items; },
      error: () => undefined
    });
    this.load();
  }

  load(page = 1): void {
    this.loading = true;
    this.error = null;
    const v = this.filterForm.value;
    this.settlementService.getAll(page, 20, {
      driverId: v.driverId || null,
      status: v.status || null
    }).subscribe({
      next: r => { this.dataSource.data = r.items; this.loading = false; },
      error: () => { this.loading = false; this.error = 'Failed to load settlements.'; }
    });
  }

  applyFilter(): void { this.load(1); }

  open(id: number): void { void this.router.navigate(['/settlements', id]); }

  generate(): void {
    if (this.generating) return;
    if (this.draftForm.invalid) {
      this.draftForm.markAllAsTouched();
      return;
    }
    this.generating = true;
    const v = this.draftForm.value;
    this.settlementService.generateDraft({
      driverId: +v.driverId,
      periodStart: v.periodStart,
      periodEnd: v.periodEnd,
      adjustments: +v.adjustments || 0
    }).subscribe({
      next: id => {
        this.generating = false;
        this.toast.success('Draft settlement created');
        void this.router.navigate(['/settlements', id]);
      },
      error: (err: unknown) => {
        this.generating = false;
        this.toast.error(apiErrorMessage(err, 'Could not generate settlement'));
      }
    });
  }
}
