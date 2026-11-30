import { Component, DestroyRef, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Subject, of } from 'rxjs';
import { catchError, debounceTime, map, switchMap, tap } from 'rxjs/operators';
import {
  ConsequencePreview, SubscriptionActionResult, SubscriptionInvoice, TenantSubscription
} from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { formatMoney, subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { ActionDialogComponent } from '../shared/action-dialog.component';

const METHODS = ['Bank transfer (IBFT)', 'Cash', 'Cheque', 'Card', 'Mobile wallet', 'Other'];
const MAX_PROOF_BYTES = 10 * 1024 * 1024;
const PROOF_TYPES = /\.(pdf|png|jpe?g|webp)$/i;

/**
 * S8 "Record payment": money received against one invoice, with a reference and the proof.
 * The dialog keeps one idempotency key for its whole life, so a double click or a retry after
 * a timeout records the payment once.
 */
@Component({
  selector: 'sgs-record-payment-dialog',
  standalone: true,
  imports: [FormsModule, ActionDialogComponent],
  template: `
    <sgs-action-dialog
      title="Record payment"
      [context]="context()"
      [status]="tenant().status"
      [confirmLabel]="confirmLabel()"
      [confirmDisabled]="invalid()"
      [busy]="busy()"
      [error]="error()"
      [preview]="preview()"
      [previewLoading]="previewLoading()"
      [previewError]="previewError()"
      (closed)="closed.emit()"
      (confirmed)="confirm()">

      <div class="sgs-field">
        <label for="sgs-pay-invoice">Apply to</label>
        <select id="sgs-pay-invoice" class="sgs-select" [(ngModel)]="invoiceId" (ngModelChange)="onInvoiceChange()">
          @if (loading()) { <option [ngValue]="null">Loading invoices…</option> }
          @else if (!invoices().length) { <option [ngValue]="null">No open invoice</option> }
          @for (invoice of invoices(); track invoice.id) {
            <option [ngValue]="invoice.id">{{ invoice.number }} · {{ money(invoice.balance, invoice.currencyCode) }}</option>
          }
        </select>
      </div>

      <div class="sgs-field-row">
        <div class="sgs-field">
          <label for="sgs-pay-amount">Amount</label>
          <input id="sgs-pay-amount" class="sgs-input" type="number" min="0" step="any" inputmode="decimal"
                 [(ngModel)]="amount" (ngModelChange)="changed()" />
        </div>
        <div class="sgs-field">
          <label for="sgs-pay-currency">Currency</label>
          <input id="sgs-pay-currency" class="sgs-input" type="text" [value]="currencyCode()" disabled />
          <span class="help">The invoice's currency.</span>
        </div>
      </div>

      <div class="sgs-field-row">
        <div class="sgs-field">
          <label for="sgs-pay-date">Received on</label>
          <input id="sgs-pay-date" class="sgs-input" type="date" [max]="tenant().dates.today" [(ngModel)]="receivedOn" (ngModelChange)="changed()" />
        </div>
        <div class="sgs-field">
          <label for="sgs-pay-method">Method</label>
          <select id="sgs-pay-method" class="sgs-select" [(ngModel)]="method" (ngModelChange)="changed()">
            @for (option of methods; track option) { <option [value]="option">{{ option }}</option> }
          </select>
        </div>
      </div>

      <div class="sgs-field">
        <label for="sgs-pay-ref">Reference *</label>
        <input id="sgs-pay-ref" class="sgs-input" type="text" maxlength="100" autocomplete="off" placeholder="Bank or receipt reference"
               [(ngModel)]="reference" (ngModelChange)="changed()" />
      </div>

      <div class="sgs-field">
        <label for="sgs-pay-proof">Proof *</label>
        <input id="sgs-pay-proof" class="sgs-input" style="padding-top:5px" type="file" accept=".pdf,.png,.jpg,.jpeg,.webp"
               (change)="onFile($event)" />
        @if (proofError()) { <span class="error">{{ proofError() }}</span> }
        @else { <span class="help">PDF or image, at most 10 MB. Stored privately with the payment.</span> }
      </div>

      <label class="sgs-check">
        <input type="checkbox" [(ngModel)]="emailReceipt" (ngModelChange)="changed()" /> Email a receipt to the billing contact
      </label>

      <div class="sgs-field">
        <label for="sgs-pay-note">Note</label>
        <textarea id="sgs-pay-note" class="sgs-textarea" rows="2" maxlength="400" [(ngModel)]="note" (ngModelChange)="changed()"></textarea>
      </div>
    </sgs-action-dialog>
  `
})
export class RecordPaymentDialogComponent implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly destroyRef = inject(DestroyRef);

  readonly tenant = input.required<TenantSubscription>();
  /** Preselects an invoice; otherwise the oldest open one. */
  readonly preselectInvoiceId = input<number | null>(null);

  readonly closed = output<void>();
  readonly done = output<SubscriptionActionResult>();

  readonly methods = METHODS;
  readonly invoices = signal<SubscriptionInvoice[]>([]);
  readonly loading = signal(true);

  invoiceId: number | null = null;
  amount: number | null = null;
  receivedOn = '';
  method = METHODS[0];
  reference = '';
  note = '';
  emailReceipt = true;
  private proof: File | null = null;

  readonly proofError = signal<string | null>(null);
  readonly preview = signal<ConsequencePreview | null>(null);
  readonly previewLoading = signal(false);
  readonly previewError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  private readonly revision = signal(0);

  private readonly idempotencyKey = newKey();
  private readonly previewRequests = new Subject<{ invoiceId: number; amount: number; currencyCode: string } | null>();

  readonly selected = computed(() => {
    this.revision();
    return this.invoices().find(i => i.id === this.invoiceId) ?? null;
  });
  readonly currencyCode = computed(() => this.selected()?.currencyCode ?? this.tenant().balance.currencyCode);
  readonly context = computed(() => {
    const t = this.tenant();
    return `${t.tenantName} · outstanding ${formatMoney(t.balance.outstanding, t.balance.currencyCode)}`;
  });
  readonly confirmLabel = computed(() => {
    this.revision();
    return this.amount && this.amount > 0 ? `Record ${formatMoney(this.amount, this.currencyCode())}` : 'Record payment';
  });
  readonly invalid = computed(() => {
    this.revision();
    return this.validationMessage() !== null;
  });

  ngOnInit(): void {
    const t = this.tenant();
    this.receivedOn = t.dates.today;

    this.previewRequests.pipe(
      debounceTime(300),
      tap(() => this.previewError.set(null)),
      switchMap(request => {
        if (!request) {
          this.previewLoading.set(false);
          return of(null);
        }
        this.previewLoading.set(true);
        return this.api.previewPayment(t.tenantId, request.invoiceId, request.amount, request.currencyCode).pipe(
          map(result => result.preview ?? null),
          catchError(err => {
            this.previewError.set(subscriptionErrorMessage(err, 'The preview could not be worked out.'));
            return of(null);
          }),
          tap(() => this.previewLoading.set(false))
        );
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(preview => this.preview.set(preview));

    this.api.getBilling(t.tenantId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: page => {
        const open = page.invoices
          .filter(i => i.kind === 'Invoice' && i.balance > 0 && i.actions.includes('RecordPayment'))
          .sort((a, b) => a.dueOn.localeCompare(b.dueOn));
        this.invoices.set(open);
        this.loading.set(false);
        const wanted = this.preselectInvoiceId();
        this.invoiceId = (open.find(i => i.id === wanted) ?? open[0])?.id ?? null;
        this.onInvoiceChange();
      },
      error: err => {
        this.loading.set(false);
        this.error.set(subscriptionErrorMessage(err, 'The invoices could not be loaded.'));
      }
    });
  }

  money(amount: number, currencyCode: string): string {
    return formatMoney(amount, currencyCode);
  }

  onInvoiceChange(): void {
    const invoice = this.invoices().find(i => i.id === this.invoiceId);
    this.amount = invoice ? invoice.balance : null;
    this.changed();
  }

  onFile(event: Event): void {
    const file = (event.target as HTMLInputElement).files?.[0] ?? null;
    this.proof = null;
    this.proofError.set(null);
    if (file) {
      if (!PROOF_TYPES.test(file.name)) this.proofError.set('The proof must be a PDF or an image (PNG, JPG, WEBP).');
      else if (file.size > MAX_PROOF_BYTES) this.proofError.set('The proof must be at most 10 MB.');
      else if (file.size === 0) this.proofError.set('That file is empty.');
      else this.proof = file;
    }
    this.changed();
  }

  changed(): void {
    this.revision.update(v => v + 1);
    this.error.set(null);
    const ready = this.invoiceId !== null && !!this.amount && this.amount > 0;
    this.previewRequests.next(ready
      ? { invoiceId: this.invoiceId as number, amount: this.amount as number, currencyCode: this.currencyCode() }
      : null);
  }

  confirm(): void {
    const problem = this.validationMessage();
    if (problem || !this.proof || this.invoiceId === null || !this.amount) {
      this.error.set(problem ?? 'Fill in the payment.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.api.recordPayment(this.tenant().tenantId, this.invoiceId, {
      amount: this.amount,
      currencyCode: this.currencyCode(),
      receivedOn: this.receivedOn,
      method: this.method,
      reference: this.reference.trim(),
      reason: this.note.trim() || `Payment ${this.reference.trim()}`,
      emailReceipt: this.emailReceipt,
      proof: this.proof,
      idempotencyKey: this.idempotencyKey
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: result => {
        this.busy.set(false);
        this.done.emit(result);
      },
      error: err => {
        this.busy.set(false);
        this.error.set(subscriptionErrorMessage(err, 'The payment could not be recorded.'));
      }
    });
  }

  private validationMessage(): string | null {
    if (this.invoiceId === null) return 'Choose the invoice the payment is for.';
    if (!this.amount || this.amount <= 0) return 'The amount must be more than zero.';
    const invoice = this.selected();
    if (invoice && this.amount > invoice.balance) return `The amount is more than the invoice's balance (${formatMoney(invoice.balance, invoice.currencyCode)}).`;
    if (!this.receivedOn) return 'Choose the date the money was received.';
    if (!this.reference.trim()) return 'A payment reference is required.';
    if (this.proofError()) return this.proofError();
    if (!this.proof) return 'Attach the proof of payment.';
    return null;
  }
}

function newKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') return crypto.randomUUID();
  // RFC 4122 version 4 from random values, for browsers without randomUUID.
  const bytes = new Uint8Array(16);
  crypto.getRandomValues(bytes);
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hex = Array.from(bytes, b => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}
