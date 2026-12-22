import { Component, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, FormGroup, ValidationErrors, Validators } from '@angular/forms';
import { MatTableDataSource } from '@angular/material/table';
import { Router } from '@angular/router';
import { SettlementService } from '../../../core/services/settlement.service';
import { DriverService } from '../../../core/services/driver.service';
import { Settlement, SettlementFilter } from '../../../core/models/settlement.model';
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

/**
 * One CSV cell. Text that a spreadsheet would run as a formula (it starts with = + - @, a tab or a
 * carriage return) gets a leading apostrophe; quotes, commas and line breaks are quoted. Numbers are
 * written as they are, so a negative adjustment or payable stays a number.
 */
function csvCell(value: string | number | null | undefined): string {
  if (typeof value === 'number') return Number.isFinite(value) ? String(value) : '';
  const text = value ?? '';
  const safe = /^[=+\-@\t\r]/.test(text) ? `'${text}` : text;
  return /[",\r\n]/.test(safe) ? `"${safe.replace(/"/g, '""')}"` : safe;
}

/** The calendar day of an API timestamp (`yyyy-MM-dd`), or empty. */
function csvDay(value: string | null | undefined): string {
  return value ? value.slice(0, 10) : '';
}

/** The settlements as CSV text: a header line, then one line per settlement. */
export function settlementsToCsv(rows: readonly Settlement[]): string {
  const header = [
    'Settlement', 'Driver', 'Period start', 'Period end', 'Gross collected', 'Fuel deducted',
    'Allowance', 'Adjustments', 'Payable', 'Status', 'Paid on', 'Reference'
  ];
  const lines = rows.map(r => [
    r.id, r.driverName || `Driver #${r.driverId}`, csvDay(r.periodStart), csvDay(r.periodEnd),
    r.grossCollected, r.fuelDeducted, r.allowanceAmount, r.adjustments, r.payable,
    r.status, csvDay(r.paidAt), r.reference
  ].map(csvCell).join(','));
  return [header.join(','), ...lines].join('\n');
}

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
  exporting = false;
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

  private buildFilter(): SettlementFilter {
    const v = this.filterForm.value;
    return { driverId: v.driverId || null, status: v.status || null };
  }

  load(page = 1): void {
    this.loading = true;
    this.error = null;
    this.settlementService.getAll(page, 20, this.buildFilter()).subscribe({
      next: r => { this.dataSource.data = r.items; this.loading = false; },
      error: () => { this.loading = false; this.error = 'Failed to load settlements.'; }
    });
  }

  applyFilter(): void { this.load(1); }

  open(id: number): void { void this.router.navigate(['/settlements', id]); }

  /** Downloads every settlement that matches the current filter (not only the page on screen) as CSV. */
  exportCsv(): void {
    if (this.exporting) return;
    this.exporting = true;
    this.settlementService.exportCsv(this.buildFilter()).subscribe({
      next: r => {
        this.exporting = false;
        if (!r.items.length) {
          this.toast.info('There are no settlements to export for the current filter.');
          return;
        }
        // The BOM makes Excel read the file as UTF-8.
        const blob = new Blob(['\uFEFF' + settlementsToCsv(r.items)], { type: 'text/csv;charset=utf-8' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url; a.download = `settlements-${new Date().toISOString().slice(0, 10)}.csv`;
        a.click(); URL.revokeObjectURL(url);
      },
      error: () => { this.exporting = false; this.toast.error('Export failed.'); }
    });
  }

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
