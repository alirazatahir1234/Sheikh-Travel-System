import { Component, OnInit } from '@angular/core';
import { FormBuilder, FormGroup } from '@angular/forms';
import { MatTableDataSource } from '@angular/material/table';
import { Router } from '@angular/router';
import { InvoiceService } from '../../../core/services/invoice.service';
import { Invoice, InvoiceBillingSummary, InvoiceFilter } from '../../../core/models/invoice.model';
import { AuthService } from '../../../core/services/auth.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';

/**
 * One CSV cell. Text that a spreadsheet would run as a formula (it starts with = + - @, a tab or a
 * carriage return) gets a leading apostrophe; quotes, commas and line breaks are quoted. Numbers are
 * written as they are, so a negative amount stays a number.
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

/** The invoices as CSV text: a header line, then one line per invoice. */
export function invoicesToCsv(rows: readonly Invoice[]): string {
  const header = [
    'Invoice number', 'Customer', 'Trip', 'Booking', 'Total', 'Paid', 'Balance',
    'Payment status', 'Status', 'Issued', 'Due'
  ];
  const lines = rows.map(r => [
    r.invoiceNumber, r.customerName, r.tripNumber, r.bookingNumber, r.totalAmount, r.paidAmount, r.balance,
    r.paymentStatus, r.status, csvDay(r.issuedAt ?? r.createdAt), csvDay(r.dueDate)
  ].map(csvCell).join(','));
  return [header.join(','), ...lines].join('\n');
}

@Component({
  standalone: false,
  selector: 'app-invoice-list',
  templateUrl: './invoice-list.component.html',
  styleUrls: ['./invoice-list.component.scss']
})
export class InvoiceListComponent implements OnInit {
  displayedColumns = ['invoiceNumber', 'customerName', 'tripNumber', 'totalAmount', 'balance', 'paymentStatus', 'dueDate', 'actions'];
  dataSource = new MatTableDataSource<Invoice>();
  loading = true;
  error: string | null = null;
  totalCount = 0;
  currentPage = 1;
  currentPageSize = 10;
  filterForm: FormGroup;
  billing: InvoiceBillingSummary | null = null;
  exporting = false;

  paymentStatusOptions = [
    { value: '', label: 'All payment statuses' },
    { value: 'Pending', label: 'Pending' },
    { value: 'Paid', label: 'Paid' },
    { value: 'Overdue', label: 'Overdue' },
  ];

  paymentStatusColors: Record<string, string> = {
    Pending: '#1565c0',
    Paid: '#2e7d32',
    Overdue: '#c62828'
  };

  constructor(
    private fb: FormBuilder,
    private invoiceService: InvoiceService,
    private router: Router,
    public auth: AuthService,
    private toast: UiToastService
  ) {
    this.filterForm = this.fb.group({
      tripId: [null],
      paymentStatus: [''],
      issuedFrom: [''],
      issuedTo: [''],
    });
  }

  ngOnInit(): void {
    this.load();
    if (this.auth.hasPermission('Invoice.View')) {
      this.invoiceService.getBillingSummary().subscribe({
        next: s => { this.billing = s; },
        error: () => { this.billing = null; }
      });
    }
  }

  private buildFilter(): InvoiceFilter {
    const v = this.filterForm.value;
    return {
      tripId: v.tripId || null,
      paymentStatus: v.paymentStatus || null,
      issuedFrom: v.issuedFrom || null,
      issuedTo: v.issuedTo || null
    };
  }

  load(page = 1, pageSize = this.currentPageSize): void {
    this.currentPage = page;
    this.currentPageSize = pageSize;
    this.loading = true;
    this.error = null;
    this.invoiceService.getAll(page, pageSize, this.buildFilter()).subscribe({
      next: r => {
        this.dataSource.data = r.items;
        this.totalCount = r.totalCount;
        this.loading = false;
      },
      error: () => { this.loading = false; this.error = 'Failed to load invoices.'; }
    });
  }

  applyFilter(): void { this.load(1); }
  clearFilter(): void {
    this.filterForm.reset({ tripId: null, paymentStatus: '', issuedFrom: '', issuedTo: '' });
    this.load(1);
  }

  open(id: number): void { void this.router.navigate(['/invoices', id]); }

  /** Downloads every invoice that matches the current filter (not only the page on screen) as CSV. */
  exportCsv(): void {
    if (this.exporting) return;
    this.exporting = true;
    this.invoiceService.exportCsv(this.buildFilter()).subscribe({
      next: r => {
        this.exporting = false;
        if (!r.items.length) {
          this.toast.info('There are no invoices to export for the current filter.');
          return;
        }
        // The BOM makes Excel read the file as UTF-8.
        const blob = new Blob(['\uFEFF' + invoicesToCsv(r.items)], { type: 'text/csv;charset=utf-8' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url; a.download = `invoices-${new Date().toISOString().slice(0, 10)}.csv`;
        a.click(); URL.revokeObjectURL(url);
      },
      error: () => { this.exporting = false; this.toast.error('Export failed.'); }
    });
  }
}
