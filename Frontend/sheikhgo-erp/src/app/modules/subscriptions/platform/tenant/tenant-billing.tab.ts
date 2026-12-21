import { Component, DestroyRef, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../../core/services/auth.service';
import {
  BillingPage, SUBSCRIPTION_PERMISSIONS, SubscriptionInvoice, SubscriptionPayment, TenantSubscription
} from '../../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../../core/subscription/subscription-api.service';
import { formatMoney, subscriptionErrorMessage } from '../../../../core/subscription/subscription.util';
import { currencyLabel } from '../../../../core/utils/currency-label';
import { UiToastService } from '../../../../shared/components/ui/toast/ui-toast.service';
import { ReasonDialogComponent, ReasonDialogConfig, ReasonDialogResult } from '../../dialogs/reason-dialog.component';
import { SgsDayPipe, SgsMoneyPipe, SgsNumberPipe } from '../../shared/sgs.pipes';

type InvoiceWrite = 'void' | 'credit' | 'manual';

/**
 * S7 — invoices and payments. Money only: lifecycle events live in Activity. What can be done
 * with an invoice depends on its state, and the API says which actions apply.
 */
@Component({
  selector: 'sgs-tenant-billing-tab',
  standalone: true,
  imports: [RouterLink, SgsDayPipe, SgsMoneyPipe, SgsNumberPipe, ReasonDialogComponent],
  templateUrl: './tenant-billing.tab.html'
})
export class TenantBillingTab {
  private readonly api = inject(SubscriptionApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(UiToastService);
  private readonly destroyRef = inject(DestroyRef);

  readonly tenant = input.required<TenantSubscription>();
  readonly refresh = input(0);
  /** Asks the page to open the payment dialog, optionally for one invoice. */
  readonly payment = output<number | null>();
  readonly changed = output<string>();

  readonly page = signal<BillingPage | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly working = signal(false);

  readonly canRecord = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.recordPayment);

  readonly write = signal<{ kind: InvoiceWrite; invoice: SubscriptionInvoice | null } | null>(null);
  readonly writeBusy = signal(false);
  readonly writeError = signal<string | null>(null);

  /** The currency of the amount columns, when every row shares it. */
  readonly currency = computed(() => {
    const codes = new Set((this.page()?.invoices ?? []).map(i => i.currencyCode));
    return codes.size === 1 ? [...codes][0] : null;
  });
  readonly hasOpen = computed(() => (this.page()?.invoices ?? []).some(i => i.actions.includes('RecordPayment')));

  constructor() {
    effect(() => {
      const tenantId = this.tenant().tenantId;
      this.refresh();
      untracked(() => this.load(tenantId));
    });
  }

  private load(tenantId: number): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getBilling(tenantId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: page => { this.page.set(page); this.loading.set(false); },
      error: err => { this.loading.set(false); this.error.set(subscriptionErrorMessage(err, 'The invoices could not be loaded.')); }
    });
  }

  statusLabel(invoice: SubscriptionInvoice): string {
    if (invoice.isOverdue) return `Overdue ${invoice.overdueDays} d`;
    return invoice.status === 'PartiallyPaid' ? 'Partially paid' : invoice.status;
  }

  statusTone(invoice: SubscriptionInvoice): string {
    if (invoice.isOverdue) return 'bad';
    switch (invoice.status) {
      case 'Paid': return 'good';
      case 'Open': case 'PartiallyPaid': return 'warn';
      default: return '';
    }
  }

  can(invoice: SubscriptionInvoice, action: string): boolean {
    if (!invoice.actions.includes(action)) return false;
    return action === 'Send' || action === 'Pdf' ? true : this.canRecord;
  }

  amount(invoice: SubscriptionInvoice, value: number): string {
    return this.currency() ? value.toLocaleString('en-US') : formatMoney(value, invoice.currencyCode);
  }

  send(invoice: SubscriptionInvoice): void {
    this.working.set(true);
    this.api.sendInvoice(this.tenant().tenantId, invoice.id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => { this.working.set(false); this.changed.emit(`${invoice.number} sent to the billing contact.`); },
      error: err => { this.working.set(false); this.toast.error(subscriptionErrorMessage(err, 'The invoice could not be sent.')); }
    });
  }

  openProof(payment: SubscriptionPayment): void {
    this.api.getProof(this.tenant().tenantId, payment.id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: proof => window.open(proof.url, '_blank', 'noopener'),
      error: err => this.toast.error(subscriptionErrorMessage(err, 'The proof could not be opened.'))
    });
  }

  writeConfig(): ReasonDialogConfig {
    const current = this.write();
    const invoice = current?.invoice;
    const t = this.tenant();
    switch (current?.kind) {
      case 'void':
        return {
          title: 'Void invoice', context: invoice ? `${invoice.number} · ${formatMoney(invoice.balance, invoice.currencyCode)} open` : null,
          confirmLabel: 'Void invoice', danger: true,
          consequences: ['The invoice no longer counts as owed; the status is worked out again.', 'It stays in the list as Void. An invoice with payments cannot be voided.']
        };
      case 'credit':
        return {
          title: 'Issue credit note', context: invoice ? `Against ${invoice.number} · total ${formatMoney(invoice.total, invoice.currencyCode)}` : null,
          confirmLabel: 'Issue credit note',
          fields: [{ key: 'amount', label: `Amount (${currencyLabel(invoice?.currencyCode)})`, type: 'number', required: true, min: 0,
            value: invoice && invoice.balance > 0 ? invoice.balance : null }],
          consequences: ['A credit note is issued in the invoice\'s currency and applied to it; any rest is kept as credit for the next invoice.']
        };
      default:
        return {
          title: 'Manual invoice', context: `${t.tenantName} · billed in ${t.plan.currencyCode}`, confirmLabel: 'Issue invoice',
          fields: [
            { key: 'description', label: 'Description', type: 'text', required: true, placeholder: 'What is being charged' },
            { key: 'amount', label: `Amount (${currencyLabel(t.plan.currencyCode)})`, type: 'number', required: true, min: 0 },
            { key: 'dueOn', label: 'Due on', type: 'date', min: t.dates.today, help: 'Empty: the plan\'s payment terms apply.' },
            { key: 'periodStart', label: 'Service period from (optional)', type: 'date' },
            { key: 'periodEnd', label: 'Service period to (optional)', type: 'date' }
          ],
          consequences: ['An invoice with a service period moves "paid through" when it is paid. One without a period is a one-off charge.']
        };
    }
  }

  confirmWrite(result: ReasonDialogResult): void {
    const current = this.write();
    if (!current) return;
    const tenantId = this.tenant().tenantId;
    const text = (key: string): string | null => String(result.values[key] ?? '').trim() || null;
    let call: Observable<unknown>;
    let message: string;
    switch (current.kind) {
      case 'void':
        call = this.api.voidInvoice(tenantId, current.invoice!.id, result.reason);
        message = `${current.invoice!.number} voided.`;
        break;
      case 'credit':
        call = this.api.issueCreditNote(tenantId, current.invoice!.id, Number(result.values['amount']), result.reason);
        message = 'Credit note issued.';
        break;
      default:
        call = this.api.createInvoice(tenantId, {
          description: text('description') ?? '', amount: Number(result.values['amount']),
          dueOn: text('dueOn'), periodStart: text('periodStart'), periodEnd: text('periodEnd'), reason: result.reason
        });
        message = 'Invoice issued.';
    }
    this.writeBusy.set(true);
    this.writeError.set(null);
    call.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.writeBusy.set(false);
        this.write.set(null);
        this.changed.emit(message);
      },
      error: err => { this.writeBusy.set(false); this.writeError.set(subscriptionErrorMessage(err)); }
    });
  }
}
