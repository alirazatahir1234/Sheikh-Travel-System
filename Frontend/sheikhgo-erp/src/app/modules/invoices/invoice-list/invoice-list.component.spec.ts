import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { of, Subject, throwError } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { InvoiceService } from '../../../core/services/invoice.service';
import { Invoice, InvoiceBillingSummary } from '../../../core/models/invoice.model';
import { PagedResult } from '../../../core/models/common.model';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { MoneyExactPipe } from '../../../shared/pipes/money.pipes';
import { InvoiceListComponent, invoicesToCsv } from './invoice-list.component';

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

const NO_BILLING: InvoiceBillingSummary = {
  totalBilled: 0, totalCollected: 0, outstanding: 0, pendingCount: 0, overdueCount: 0, paidCount: 0
};

function page(items: Invoice[]): PagedResult<Invoice> {
  return { items, totalCount: items.length, page: 1, pageSize: 10, totalPages: 1 };
}

describe('InvoiceListComponent', () => {
  let fixture: ComponentFixture<InvoiceListComponent>;
  let component: InvoiceListComponent;
  let invoices: jasmine.SpyObj<InvoiceService>;
  let toast: jasmine.SpyObj<UiToastService>;

  function setup(billing: InvoiceBillingSummary, items: Invoice[]): void {
    invoices = jasmine.createSpyObj<InvoiceService>('InvoiceService', ['getAll', 'getBillingSummary', 'exportCsv']);
    invoices.getAll.and.returnValue(of(page(items)));
    invoices.getBillingSummary.and.returnValue(of(billing));
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error', 'info']);

    TestBed.configureTestingModule({
      declarations: [InvoiceListComponent],
      imports: [ReactiveFormsModule, MatCardModule, MatTableModule, MoneyExactPipe],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: InvoiceService, useValue: invoices },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        { provide: UiToastService, useValue: toast }
      ]
    });
    fixture = TestBed.createComponent(InvoiceListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  function text(selector: string): string[] {
    return Array.from((fixture.nativeElement as HTMLElement).querySelectorAll(selector))
      .map(el => (el.textContent ?? '').trim());
  }

  it('shows the KPI amounts with the currency label, like Reports and the Dashboard', () => {
    setup(NO_BILLING, []);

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

  describe('CSV export', () => {
    let downloads: { name: string; blob: Blob }[];

    beforeEach(() => {
      downloads = [];
      let pending: Blob | null = null;
      spyOn(URL, 'createObjectURL').and.callFake((blob: Blob | MediaSource) => {
        pending = blob as Blob;
        return 'blob:invoices';
      });
      spyOn(URL, 'revokeObjectURL');
      spyOn(HTMLAnchorElement.prototype, 'click').and.callFake(function (this: HTMLAnchorElement) {
        downloads.push({ name: this.download, blob: pending as Blob });
      });
    });

    function exportButton(): HTMLButtonElement {
      return (fixture.nativeElement as HTMLElement).querySelector('.export-btn') as HTMLButtonElement;
    }

    it('exports every invoice of the current filter, not only the page on screen', async () => {
      setup(NO_BILLING, [makeInvoice()]);
      invoices.exportCsv.and.returnValue(of(page([
        makeInvoice({ id: 1, invoiceNumber: 'INV-2026-0001', customerName: 'Acme, Ltd' }),
        makeInvoice({ id: 2, invoiceNumber: 'INV-2026-0002', customerName: 'Beta' })
      ])));
      component.filterForm.patchValue({ tripId: 12, paymentStatus: 'Overdue' });

      exportButton().click();

      expect(invoices.exportCsv).toHaveBeenCalledOnceWith({
        tripId: 12, paymentStatus: 'Overdue', issuedFrom: null, issuedTo: null
      });
      expect(downloads.length).toBe(1);
      expect(downloads[0].name).toMatch(/^invoices-\d{4}-\d{2}-\d{2}\.csv$/);
      const csv = await downloads[0].blob.text();
      const lines = csv.replace(/^\uFEFF/, '').split('\n');
      expect(lines.length).toBe(3);
      expect(lines[0]).toBe('Invoice number,Customer,Trip,Booking,Total,Paid,Balance,Payment status,Status,Issued,Due');
      expect(lines[1]).toBe('INV-2026-0001,"Acme, Ltd",,,1500,500.5,999.5,Pending,Pending,2026-12-01,');
      expect(component.exporting).toBeFalse();
    });

    it('ignores a second click while the export is in flight', () => {
      setup(NO_BILLING, [makeInvoice()]);
      const pending = new Subject<PagedResult<Invoice>>();
      invoices.exportCsv.and.returnValue(pending.asObservable());

      exportButton().click();
      fixture.detectChanges();
      expect(exportButton().disabled).toBeTrue();
      component.exportCsv();

      expect(invoices.exportCsv).toHaveBeenCalledTimes(1);

      pending.next(page([makeInvoice()]));
      fixture.detectChanges();
      expect(exportButton().disabled).toBeFalse();
      expect(downloads.length).toBe(1);
    });

    it('says so instead of downloading an empty file', () => {
      setup(NO_BILLING, []);
      invoices.exportCsv.and.returnValue(of(page([])));

      component.exportCsv();

      expect(downloads.length).toBe(0);
      expect(toast.info).toHaveBeenCalledWith('There are no invoices to export for the current filter.');
    });

    it('reports a failed export and lets the user try again', () => {
      setup(NO_BILLING, [makeInvoice()]);
      invoices.exportCsv.and.returnValue(throwError(() => new Error('offline')));

      component.exportCsv();

      expect(toast.error).toHaveBeenCalledWith('Export failed.');
      expect(component.exporting).toBeFalse();
      expect(downloads.length).toBe(0);
    });
  });
});

describe('invoicesToCsv', () => {
  function cells(invoice: Invoice): string {
    return invoicesToCsv([invoice]).split('\n')[1];
  }

  it('stops a spreadsheet from running a customer name as a formula', () => {
    for (const name of ['=HYPERLINK("http://evil","x")', '+1+1', '-2+3', '@SUM(A1)', '\tcmd', '\rcmd']) {
      const customer = invoicesToCsv([makeInvoice({ customerName: name })]).split('\n')[1].split(',')[1];
      expect(customer.replace(/^"/, '').startsWith("'")).withContext(name).toBeTrue();
    }
  });

  it('quotes commas, quotes and line breaks so a value stays in its column', () => {
    expect(cells(makeInvoice({ customerName: 'Khan "KT" Traders, Lahore' })))
      .toContain('"Khan ""KT"" Traders, Lahore"');
    expect(invoicesToCsv([makeInvoice({ customerName: 'Line one\nLine two' })]))
      .toContain('"Line one\nLine two"');
  });

  it('writes amounts as plain numbers, a negative balance included', () => {
    expect(cells(makeInvoice({ totalAmount: 1500, paidAmount: 1600.25, balance: -100.25 })))
      .toContain(',1500,1600.25,-100.25,');
  });

  it('writes an empty cell for a missing value', () => {
    expect(cells(makeInvoice({ customerName: null, tripNumber: null, bookingNumber: 'BK-9', dueDate: '2026-12-15T00:00:00Z' })))
      .toBe('INV-2026-0001,,,BK-9,1500,500.5,999.5,Pending,Pending,2026-12-01,2026-12-15');
  });
});
