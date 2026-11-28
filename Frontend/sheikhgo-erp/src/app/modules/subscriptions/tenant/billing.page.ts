import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { EntitlementStore } from '../../../core/subscription/entitlement.store';
import {
  MySubscription, SUBSCRIPTION_BILLING_CYCLES, SubscriptionBillingCycle, SubscriptionInvoice
} from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { formatDay, formatMoney, subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { ReasonDialogComponent, ReasonDialogConfig, ReasonDialogResult } from '../dialogs/reason-dialog.component';
import { SgsDayPipe, SgsMoneyPipe } from '../shared/sgs.pipes';
import { StatusChipComponent } from '../shared/status-chip.component';
import { UsageMeterComponent } from '../shared/usage-meter.component';

type Ask = 'change' | 'cancel';

/**
 * S9 — Settings › Billing & subscription: the company's own plan, balance, usage and invoices.
 * The company is the one in the token; there is no company to choose here. The page stays
 * reachable while the account is suspended, so the invoice can always be found and paid.
 */
@Component({
  selector: 'app-billing-subscription-page',
  standalone: true,
  imports: [RouterLink, SgsDayPipe, SgsMoneyPipe, StatusChipComponent, UsageMeterComponent, ReasonDialogComponent],
  templateUrl: './billing.page.html'
})
export class BillingSubscriptionPage implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly store = inject(EntitlementStore);
  private readonly toast = inject(UiToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  readonly data = signal<MySubscription | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  readonly ask = signal<Ask | null>(null);
  readonly askBusy = signal(false);
  readonly askError = signal<string | null>(null);
  readonly working = signal(false);
  /** A module the user asked to upgrade for (from the locked-module page). */
  private requestedModule = '';

  readonly paused = computed(() => {
    const access = this.data()?.accessLevel;
    return access === 'BillingOnly' || access === 'None';
  });

  readonly planLine = computed(() => {
    const d = this.data();
    if (!d) return '';
    const units = `${d.licensedUnits} vehicle${d.licensedUnits === 1 ? '' : 's'}`;
    return `${units} · ${d.billingCycle.toLowerCase()} · ${formatMoney(d.recurringAmount, d.currencyCode)}`;
  });

  readonly renewLine = computed(() => {
    const d = this.data();
    if (!d) return '';
    if (d.status === 'Trial' && d.trialEndsOn) return `trial ends ${formatDay(d.trialEndsOn, true)}`;
    if (d.cancelAtPeriodEnd) return `ends ${formatDay(d.currentPeriodEnd, true)} — cancelled`;
    if (d.autoRenew && d.renewsOn) return `auto-renews ${formatDay(d.renewsOn, true)}`;
    return `current period ends ${formatDay(d.currentPeriodEnd, true)}`;
  });

  ngOnInit(): void {
    this.requestedModule = this.route.snapshot.queryParamMap.get('request') ?? '';
    this.load(() => {
      if (this.requestedModule && this.data()?.canManage && !this.data()?.hasOpenChangeRequest) this.ask.set('change');
    });
  }

  load(then?: () => void): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getMySubscription().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: data => {
        this.data.set(data);
        this.loading.set(false);
        then?.();
      },
      error: err => {
        this.loading.set(false);
        this.error.set(subscriptionErrorMessage(err, 'Your subscription could not be loaded.'));
      }
    });
  }

  statusLabel(invoice: SubscriptionInvoice): string {
    if (invoice.isOverdue) return 'Overdue';
    return invoice.status === 'PartiallyPaid' ? 'Partially paid' : invoice.status;
  }

  statusTone(invoice: SubscriptionInvoice): string {
    if (invoice.isOverdue) return 'bad';
    return invoice.status === 'Paid' ? 'good' : invoice.status === 'Open' || invoice.status === 'PartiallyPaid' ? 'warn' : '';
  }

  askConfig(): ReasonDialogConfig {
    const d = this.data();
    if (this.ask() === 'cancel') {
      return {
        title: 'Cancel at period end', context: d ? `${d.tenantName} · ${d.planName}` : null, confirmLabel: 'Cancel at period end',
        danger: true, reasonLabel: 'Why are you cancelling? (optional)', reasonRequired: false,
        reasonPlaceholder: 'This helps us improve',
        consequences: [
          d ? `Everything keeps working until ${formatDay(d.currentPeriodEnd, true)}. After that the account expires.` : 'The account expires at the period end.',
          'No further invoices are issued. You can undo this any time before the period ends.'
        ]
      };
    }
    return {
      title: 'Request plan change', context: d ? `${d.tenantName} · currently ${d.planName}, ${d.licensedUnits} vehicles` : null,
      confirmLabel: 'Send request', reasonLabel: 'Note', reasonRequired: false,
      reasonPlaceholder: 'Anything SheikhGo billing should know',
      fields: [
        { key: 'planCode', label: 'Plan you want', type: 'text', placeholder: 'For example Pro', value: '' },
        { key: 'units', label: 'Number of vehicles', type: 'number', min: 1, value: null },
        { key: 'billingCycle', label: 'Billing cycle', type: 'select', value: '', placeholder: 'No change',
          options: SUBSCRIPTION_BILLING_CYCLES.map(c => ({ value: c, label: c })) }
      ],
      consequences: ['SheikhGo billing reviews the request and confirms the price before anything changes.']
    };
  }

  /** The note a request starts with when it comes from a locked module. */
  private defaultNote(): string {
    return this.requestedModule ? `Requested from the locked ${this.requestedModule} module.` : '';
  }

  confirmAsk(result: ReasonDialogResult): void {
    let call: Observable<boolean>;
    let message: string;
    if (this.ask() === 'cancel') {
      call = this.api.cancelAtPeriodEnd(result.reason);
      message = 'Your subscription will end at the period end.';
    } else {
      const planCode = String(result.values['planCode'] ?? '').trim() || null;
      const units = result.values['units'] ? Number(result.values['units']) : null;
      const cycle = (String(result.values['billingCycle'] ?? '') || null) as SubscriptionBillingCycle | null;
      const note = result.reason || this.defaultNote();
      if (!planCode && !units && !cycle && !note) {
        this.askError.set('Say what you would like to change.');
        return;
      }
      call = this.api.requestChange({ planCode, units, billingCycle: cycle, note });
      message = 'Request sent. SheikhGo billing will contact you.';
    }
    this.askBusy.set(true);
    this.askError.set(null);
    call.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.askBusy.set(false);
        this.ask.set(null);
        this.toast.success(message);
        this.store.refresh().subscribe();
        this.load();
      },
      error: err => { this.askBusy.set(false); this.askError.set(subscriptionErrorMessage(err, 'The request could not be sent.')); }
    });
  }

  undoCancel(): void {
    this.working.set(true);
    this.api.undoCancel().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.working.set(false);
        this.toast.success('Your subscription continues.');
        this.store.refresh().subscribe();
        this.load();
      },
      error: err => { this.working.set(false); this.toast.error(subscriptionErrorMessage(err, 'The cancellation could not be undone.')); }
    });
  }
}
