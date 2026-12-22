import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { InvoiceService } from '../../../core/services/invoice.service';
import { Invoice, InvoiceBillingSummary } from '../../../core/models/invoice.model';
import { MoneyExactPipe } from '../../../shared/pipes/money.pipes';
import { InvoiceListComponent } from './invoice-list.component';

function makeInvoice(overrides: Partial<Invoice> = {}): Invoice {
  return {
    id: 1,
    customerId: 7,
    invoiceNumber: 'INV-2026-0001',
    totalAmount: 1500,
    paidAmount: 500.5,
    balance: 999.5,
    status: 'Pending',
    paymentStatus: 'Pending',
    createdAt: '2026-12-01T00:00:00Z',
    ...overrides
  };
}

describe('InvoiceListComponent', () => {
  let fixture: ComponentFixture<InvoiceListComponent>;

  function setup(billing: InvoiceBillingSummary, items: Invoice[]): void {
    TestBed.configureTestingModule({
      declarations: [InvoiceListComponent],
      imports: [ReactiveFormsModule, MatCardModule, MatTableModule, MoneyExactPipe],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        {
          provide: InvoiceService,
          useValue: {
            getAll: () => of({ items, totalCount: items.length, page: 1, pageSize: 10 }),
            getBillingSummary: () => of(billing)
          }
        },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } }
      ]
    });
    fixture = TestBed.createComponent(InvoiceListComponent);
    fixture.detectChanges();
  }

  function text(selector: string): string[] {
    return Array.from((fixture.nativeElement as HTMLElement).querySelectorAll(selector))
      .map(el => (el.textContent ?? '').trim());
  }

  it('shows the KPI amounts with the currency label, like Reports and the Dashboard', () => {
    setup(
      { totalBilled: 0, totalCollected: 0, outstanding: 0, pendingCount: 0, overdueCount: 0, paidCount: 0 },
      []
    );

    // Total billed, Collected, then the overdue count (Outstanding is hidden at zero).
    expect(text('.kpi-card strong')).toEqual(['Rs. 0', 'Rs. 0', '0']);
  });

  it('keeps paise in the KPI amounts and the row amounts', () => {
    setup(
      { totalBilled: 1500, totalCollected: 500.5, outstanding: 999.5, pendingCount: 1, overdueCount: 0, paidCount: 0 },
      [makeInvoice()]
    );

    expect(text('.kpi-card strong')).toEqual(['Rs. 1,500', 'Rs. 500.50', 'Rs. 999.50', '0']);
    expect(text('td.mat-column-totalAmount')).toEqual(['Rs. 1,500']);
    expect(text('td.mat-column-balance')).toEqual(['Rs. 999.50']);
  });
});
