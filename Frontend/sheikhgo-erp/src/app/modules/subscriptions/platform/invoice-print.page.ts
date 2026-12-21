import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { InvoiceDocument } from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { SgsDayPipe, SgsMoneyPipe } from '../shared/sgs.pipes';

/**
 * The printable invoice ("PDF" = the browser's Save as PDF). One page for platform staff
 * (`/platform/subscriptions/:tenantId/invoices/:invoiceId/print`) and for the company itself
 * (`/settings/billing/invoices/:invoiceId`, where the company comes from the token).
 */
@Component({
  selector: 'app-subscription-invoice-print-page',
  standalone: true,
  imports: [SgsDayPipe, SgsMoneyPipe],
  template: `
    <div class="sgs sheet-wrap">
      <div class="sgs-toolbar sgs-no-print" style="justify-content:flex-end;max-width:794px;margin:0 auto 12px">
        <button type="button" class="sgs-btn" (click)="back()">Back</button>
        <button type="button" class="sgs-btn primary" (click)="print()" [disabled]="!doc()">Save as PDF</button>
      </div>

      @if (error()) { <div class="sgs-error" role="alert" style="max-width:794px;margin:0 auto">{{ error() }}</div> }
      @else if (!doc()) { <div class="sgs-loading">Loading the invoice…</div> }

      @if (doc(); as d) {
        @let invoice = d.invoice;
        <div class="sheet">
          <div class="top">
            <div>
              <img src="brand/sheikhgo-logo.png" alt="SheikhGo" height="36" />
              <div class="sgs-caption" style="margin-top:6px">SheikhGo Technologies</div>
            </div>
            <div style="text-align:right">
              <div class="doc-title">{{ invoice.kind === 'CreditNote' ? 'Credit note' : 'Invoice' }}</div>
              <div class="sgs-strong">{{ invoice.number }}</div>
              @if (invoice.legacyNumber) { <div class="sgs-caption">previously {{ invoice.legacyNumber }}</div> }
            </div>
          </div>

          <div class="parties">
            <div>
              <div class="sgs-caption">Billed to</div>
              <div class="sgs-strong">{{ d.legalName || d.tenantName }}</div>
              @if (d.legalName && d.legalName !== d.tenantName) { <div class="sgs-muted">Trading as {{ d.tenantName }}</div> }
              @if (d.tenantCode) { <div class="sgs-muted">{{ d.tenantCode }}</div> }
              @if (d.billingContactName) { <div class="sgs-muted">Attn: {{ d.billingContactName }}</div> }
              @if (d.billingAddress) { <div class="sgs-muted" style="white-space:pre-line">{{ d.billingAddress }}</div> }
              @if (d.companyTRN) { <div class="sgs-muted">Tax registration no.: {{ d.companyTRN }}</div> }
              @if (d.billingEmail) { <div class="sgs-muted">{{ d.billingEmail }}</div> }
            </div>
            <dl class="sgs-kv" style="grid-template-columns:auto auto;justify-content:end">
              <dt>Issued</dt><dd>{{ invoice.issuedOn | sgsDay:true }}</dd>
              <dt>Due</dt><dd>{{ invoice.dueOn | sgsDay:true }}</dd>
              @if (invoice.periodStart) { <dt>Service period</dt><dd>{{ invoice.periodStart | sgsDay:true }} – {{ invoice.periodEnd | sgsDay:true }}</dd> }
              <dt>Status</dt><dd>{{ status() }}</dd>
            </dl>
          </div>

          <table class="sgs-table lines">
            <thead><tr><th>Description</th><th class="sgs-right">Qty</th><th class="sgs-right">Unit price</th><th class="sgs-right">Amount</th></tr></thead>
            <tbody>
              @for (line of invoice.lines; track $index) {
                <tr>
                  <td>{{ line.description }}</td>
                  <td class="sgs-right sgs-num">{{ line.quantity }}</td>
                  <td class="sgs-right sgs-num">{{ line.unitPrice | sgsMoney:invoice.currencyCode }}</td>
                  <td class="sgs-right sgs-num">{{ line.amount | sgsMoney:invoice.currencyCode }}</td>
                </tr>
              } @empty {
                <tr><td>{{ invoice.planName || 'Subscription' }}</td><td></td><td></td><td class="sgs-right sgs-num">{{ invoice.total | sgsMoney:invoice.currencyCode }}</td></tr>
              }
            </tbody>
          </table>

          <dl class="sgs-kv totals">
            <dt>Total</dt><dd class="sgs-num">{{ invoice.total | sgsMoney:invoice.currencyCode }}</dd>
            <dt>Paid</dt><dd class="sgs-num">{{ invoice.paid | sgsMoney:invoice.currencyCode }}</dd>
            <dt class="sgs-strong">Balance due</dt><dd class="sgs-num sgs-strong">{{ invoice.balance | sgsMoney:invoice.currencyCode }}</dd>
          </dl>

          @if (d.payments.length) {
            <div class="sgs-caption" style="margin:16px 0 4px;text-transform:uppercase;font-weight:600">Payments received</div>
            <table class="sgs-table lines">
              <tbody>
                @for (pay of d.payments; track pay.id) {
                  <tr>
                    <td>{{ pay.receivedOn | sgsDay:true }}</td><td>{{ pay.method }}</td><td>{{ pay.reference }}</td>
                    <td class="sgs-right sgs-num">{{ pay.amount | sgsMoney:pay.currencyCode }}</td>
                  </tr>
                }
              </tbody>
            </table>
          }

          @if (invoice.notes) { <p class="sgs-muted" style="margin-top:16px">{{ invoice.notes }}</p> }
          <p class="sgs-caption" style="margin-top:24px">Amounts are in {{ invoice.currencyCode }}. Questions about this invoice: contact SheikhGo billing.</p>
        </div>
      }
    </div>
  `,
  styles: [`
    .sheet-wrap { padding: 16px; background: #f4f7fa; min-height: 100vh; }
    .sheet { background: #fff; max-width: 794px; margin: 0 auto; padding: 40px; border: 1px solid #e2e8f0; border-radius: 8px; }
    .top, .parties { display: flex; justify-content: space-between; gap: 24px; margin-bottom: 24px; }
    .doc-title { font-size: 20px; line-height: 28px; font-weight: 700; }
    .lines { border: 1px solid #e2e8f0; }
    .totals { grid-template-columns: auto auto !important; justify-content: end; margin-top: 12px !important; text-align: right; }
    @media (max-width: 600px) { .sheet { padding: 20px; } .top, .parties { flex-direction: column; } }
    @media print {
      @page { size: A4; margin: 14mm; }
      .sheet-wrap { padding: 0; background: #fff; }
      .sheet { border: 0; padding: 0; max-width: none; }
    }
  `]
})
export class SubscriptionInvoicePrintPage implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  readonly doc = signal<InvoiceDocument | null>(null);
  readonly error = signal<string | null>(null);

  readonly status = computed(() => {
    const invoice = this.doc()?.invoice;
    if (!invoice) return '';
    if (invoice.isOverdue) return `Overdue by ${invoice.overdueDays} day${invoice.overdueDays === 1 ? '' : 's'}`;
    return invoice.status === 'PartiallyPaid' ? 'Partially paid' : invoice.status;
  });

  ngOnInit(): void {
    const params = this.route.snapshot.paramMap;
    const invoiceId = Number(params.get('invoiceId'));
    // With a tenant in the route this is the platform view; without, the company's own invoice.
    const tenantId = params.has('tenantId') ? Number(params.get('tenantId')) : null;
    const request = tenantId ? this.api.getInvoice(tenantId, invoiceId) : this.api.getMyInvoice(invoiceId);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: doc => {
        this.doc.set(doc);
        document.title = `${doc.invoice.number} - ${doc.tenantName}`;
      },
      error: err => this.error.set(subscriptionErrorMessage(err, 'The invoice could not be loaded.'))
    });
  }

  print(): void {
    window.print();
  }

  back(): void {
    if (window.history.length > 1) window.history.back(); else window.close();
  }
}
