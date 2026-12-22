import { Component, OnInit } from '@angular/core';
import { FormBuilder, FormGroup } from '@angular/forms';
import { MatTableDataSource } from '@angular/material/table';
import { Router } from '@angular/router';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { PaymentService } from '../../../core/services/payment.service';
import { Payment, PaymentFilter, PaymentStatus } from '../../../core/models/payment.model';
import { formatMoney } from '../../../core/subscription/subscription.util';
import { DEFAULT_CURRENCY } from '../../../core/models/platform.model';

/**
 * One CSV cell. Text that a spreadsheet would run as a formula (it starts with = + - @, a tab or a
 * carriage return) gets a leading apostrophe; quotes, commas and line breaks are quoted. Numbers are
 * written as they are.
 */
function csvCell(value: string | number | null | undefined): string {
  if (typeof value === 'number') return Number.isFinite(value) ? String(value) : '';
  const text = value ?? '';
  const safe = /^[=+\-@\t\r]/.test(text) ? `'${text}` : text;
  return /[",\r\n]/.test(safe) ? `"${safe.replace(/"/g, '""')}"` : safe;
}

/** The payments as CSV text: a header line, then one line per payment. */
export function paymentsToCsv(rows: readonly Payment[]): string {
  const headers = ['ID', 'Booking ID', 'Amount', 'Method', 'Status', 'Date', 'Reference', 'Notes'];
  const lines = rows.map(p => [
    p.id, p.bookingId, p.amount, p.paymentMethod, p.status,
    new Date(p.paymentDate).toLocaleDateString(),
    p.transactionReference ?? '', p.notes ?? ''
  ].map(csvCell).join(','));
  return [headers.join(','), ...lines].join('\n');
}

@Component({
  standalone: false,
  selector: 'app-payment-list',
  templateUrl: './payment-list.component.html',
  styleUrls: ['./payment-list.component.scss']
})
export class PaymentListComponent implements OnInit {
  displayedColumns = ['bookingId', 'amount', 'paymentMethod', 'status', 'paymentDate', 'actions'];
  dataSource = new MatTableDataSource<Payment>();
  loading = true;
  error: string | null = null;
  totalCount = 0;
  currentPage = 1;
  currentPageSize = 10;

  filterForm: FormGroup;
  statusOptions: { value: string; label: string }[] = [
    { value: '',             label: 'All Statuses'   },
    { value: 'Pending',      label: 'Pending'         },
    { value: 'PartiallyPaid',label: 'Partially Paid'  },
    { value: 'Paid',         label: 'Paid'            },
    { value: 'Refunded',     label: 'Refunded'        }
  ];

  statusColors: Record<string, string> = {
    Paid: '#2e7d32', PartiallyPaid: '#f57f17', Pending: '#1565c0', Refunded: '#c62828'
  };

  constructor(
    private fb: FormBuilder,
    private paymentService: PaymentService,
    private router: Router,
    private toast: UiToastService
  ) {
    this.filterForm = this.fb.group({
      bookingId: [null],
      status:    [''],
      dateFrom:  [''],
      dateTo:    ['']
    });
  }

  ngOnInit(): void { this.load(); }

  private buildFilter(): PaymentFilter {
    const v = this.filterForm.value;
    return {
      bookingId: v.bookingId || null,
      status:    v.status    || null,
      dateFrom:  v.dateFrom || null,
      dateTo:    v.dateTo   || null
    };
  }

  load(page = 1, pageSize = this.currentPageSize): void {
    this.currentPage = page;
    this.currentPageSize = pageSize;
    this.loading = true;
    this.error = null;
    this.paymentService.getAll(page, pageSize, this.buildFilter()).subscribe({
      next: r => { this.dataSource.data = r.items; this.totalCount = r.totalCount; this.loading = false; },
      error: () => { this.loading = false; this.error = 'Failed to load payments.'; }
    });
  }

  applyFilter(): void { this.load(1, this.currentPageSize); }

  clearFilter(): void {
    this.filterForm.reset({ bookingId: null, status: '', dateFrom: '', dateTo: '' });
    this.load(1, this.currentPageSize);
  }

  viewReceipt(id: number): void { this.router.navigate(['/payments', id, 'receipt']); }

  refund(payment: Payment): void {
    if (!confirm(`Refund payment of ${formatMoney(payment.amount, DEFAULT_CURRENCY)} for Booking #${payment.bookingId}?`)) return;
    this.paymentService.updateStatus(payment.id, { status: 'Refunded' }).subscribe({
      next: () => {
        this.toast.success('Payment marked as refunded.');
        this.load(this.currentPage, this.currentPageSize);
      },
      error: () => this.toast.error('Failed to refund payment.')
    });
  }

  exportCsv(): void {
    this.paymentService.exportCsv(this.buildFilter()).subscribe({
      next: r => {
        const blob = new Blob([paymentsToCsv(r.items)], { type: 'text/csv' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url; a.download = `payments-${new Date().toISOString().slice(0,10)}.csv`;
        a.click(); URL.revokeObjectURL(url);
      },
      error: () => this.toast.error('Export failed.')
    });
  }

  getStatusColor(status: string): string {
    return this.statusColors[status] ?? '#666';
  }

  canRefund(payment: Payment): boolean {
    return payment.status === 'Paid' || payment.status === 'PartiallyPaid';
  }
}

