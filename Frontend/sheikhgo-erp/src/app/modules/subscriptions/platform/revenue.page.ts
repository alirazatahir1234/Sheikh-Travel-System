import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { SubscriptionsPage } from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { formatDay, statusCounterSum, subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { SgsAmountsPipe, SgsMoneyPipe, SgsReportingAmountsPipe, SgsReportingMoneyPipe } from '../shared/sgs.pipes';
import { StatusChipComponent } from '../shared/status-chip.component';
import { SubscriptionsNavComponent } from './subscriptions-nav.component';

/**
 * Revenue — the same figures as the Subscriptions overview, from the same request, so the two
 * pages cannot disagree. Money is shown per currency and never added across currencies.
 */
@Component({
  selector: 'app-subscription-revenue-page',
  standalone: true,
  imports: [RouterLink, SgsAmountsPipe, SgsMoneyPipe, SgsReportingAmountsPipe, SgsReportingMoneyPipe, StatusChipComponent, SubscriptionsNavComponent],
  template: `
    <div class="sgs sgs-page">
      <div class="sgs-crumbs">Platform › Commercial</div>
      <div class="sgs-head">
        <div>
          <h1 class="sgs-title">Revenue</h1>
          <p class="sgs-sub">Recurring revenue (MRR, ARR) from the subscriptions, money collected from recorded payments. Same source as Subscriptions.</p>
        </div>
        <div class="sgs-actions"><button type="button" class="sgs-btn" (click)="load()" [disabled]="loading()">Refresh</button></div>
      </div>
      <sgs-subscriptions-nav active="revenue" />

      @if (error()) { <div class="sgs-error" role="alert">{{ error() }}</div> }
      @else if (loading() && !page()) { <div class="sgs-loading">Loading…</div> }

      @if (page(); as data) {
        @let k = data.kpis;
        <div class="sgs-kpis" style="grid-template-columns:repeat(auto-fit,minmax(170px,1fr))">
          <div class="sgs-kpi money"><div class="label">MRR · now</div><div class="value" [title]="k.mrr | sgsReportingAmounts">{{ k.mrr | sgsReportingAmounts }}</div><div class="hint">a yearly plan counts 1/12 a month</div></div>
          <div class="sgs-kpi money"><div class="label">ARR · now</div><div class="value" [title]="(k.arr ?? []) | sgsReportingAmounts">{{ (k.arr ?? []) | sgsReportingAmounts }}</div><div class="hint">yearly value of the same subscriptions</div></div>
          <div class="sgs-kpi money"><div class="label">Collected · this month</div><div class="value" [title]="(k.collectedThisMonth ?? []) | sgsAmounts">{{ (k.collectedThisMonth ?? []) | sgsAmounts }}</div>
            <div class="hint">all time {{ (k.collectedAllTime ?? []) | sgsAmounts }}</div></div>
          <div class="sgs-kpi money"><div class="label">Pending payments · now</div><div class="value" [title]="k.outstanding | sgsAmounts">{{ k.outstanding | sgsAmounts }}</div>
            <div class="hint">open invoices · {{ k.tenantsWithOutstanding }} compan{{ k.tenantsWithOutstanding === 1 ? 'y' : 'ies' }}</div></div>
          <div class="sgs-kpi"><div class="label">Expired subscriptions</div><div class="value">{{ k.expired }}</div><div class="hint">period ended, not renewed</div></div>
          <div class="sgs-kpi money"><div class="label">Past due</div><div class="value">{{ k.pastDueOutstanding | sgsAmounts }}</div><div class="hint">{{ k.pastDue }} compan{{ k.pastDue === 1 ? 'y' : 'ies' }}</div></div>
          <div class="sgs-kpi money"><div class="label">Restricted</div><div class="value">{{ k.restrictedOutstanding | sgsAmounts }}</div><div class="hint">{{ k.restricted }} compan{{ k.restricted === 1 ? 'y' : 'ies' }}</div></div>
          <div class="sgs-kpi"><div class="label">Paying companies</div><div class="value">{{ paying() }}</div><div class="hint">of {{ total() }} in total</div></div>
        </div>

        <div class="sgs-grid cols-2">
          <div>
            <div class="sgs-card-head" style="margin-bottom:8px"><h2 class="sgs-section-title">Owed now</h2></div>
            <div class="sgs-table-wrap">
              <table class="sgs-table">
                <thead><tr><th>Company</th><th>Status</th><th>What happens next</th><th class="sgs-right">Outstanding</th></tr></thead>
                <tbody>
                  @for (row of owing(); track row.tenantId) {
                    <tr>
                      <td><a class="sgs-link" [routerLink]="['/platform/subscriptions', row.tenantId, 'billing']">{{ row.tenantName }}</a></td>
                      <td><sgs-status-chip [status]="row.status" [hold]="row.isManualHold" /></td>
                      <td [class.sgs-danger-text]="row.keyDateUrgent">{{ keyDate(row.keyDateLabel, row.keyDate) }}</td>
                      <td class="sgs-right sgs-num sgs-strong">{{ row.outstanding | sgsMoney:row.currencyCode }}</td>
                    </tr>
                  } @empty { <tr><td colspan="4" class="sgs-empty">Nobody owes anything.</td></tr> }
                </tbody>
              </table>
            </div>
          </div>
          <div>
            <div class="sgs-card-head" style="margin-bottom:8px"><h2 class="sgs-section-title">Next invoices</h2></div>
            <div class="sgs-table-wrap">
              <table class="sgs-table">
                <thead><tr><th>Company</th><th>Plan</th><th>Next invoice</th><th class="sgs-right">Monthly value</th></tr></thead>
                <tbody>
                  @for (row of renewing(); track row.tenantId) {
                    <tr>
                      <td><a class="sgs-link" [routerLink]="['/platform/subscriptions', row.tenantId]">{{ row.tenantName }}</a></td>
                      <td>{{ row.planName }} v{{ row.planVersion }} <span class="sgs-muted">· {{ row.billingCycle }}</span></td>
                      <td>{{ keyDate('', row.keyDate) }}</td>
                      <td class="sgs-right sgs-num">{{ row.mrr | sgsReportingMoney:row.currencyCode }}</td>
                    </tr>
                  } @empty { <tr><td colspan="4" class="sgs-empty">No renewals coming up.</td></tr> }
                </tbody>
              </table>
            </div>
          </div>
        </div>
      }
    </div>
  `
})
export class SubscriptionRevenuePage implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly destroyRef = inject(DestroyRef);

  readonly page = signal<SubscriptionsPage | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  readonly total = computed(() => this.page()?.kpis.total ?? 0);
  /** The statuses that count towards MRR, as the API counts them. */
  readonly paying = computed(() => {
    const k = this.page()?.kpis;
    return k ? k.active + k.pastDue + k.restricted + k.cancelled : 0;
  });
  readonly owing = computed(() => (this.page()?.rows ?? []).filter(r => r.outstanding > 0));
  readonly renewing = computed(() => (this.page()?.rows ?? [])
    .filter(r => r.keyDateLabel === 'Next invoice' && !!r.keyDate)
    .sort((a, b) => (a.keyDate ?? '').localeCompare(b.keyDate ?? '')));

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getPage().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: page => {
        this.page.set(page);
        this.loading.set(false);
        if (statusCounterSum(page.kpis) !== page.kpis.total) {
          console.warn('[subscriptions] status counters do not add up to the total', page.kpis);
        }
      },
      error: err => { this.loading.set(false); this.error.set(subscriptionErrorMessage(err, 'The revenue figures could not be loaded.')); }
    });
  }

  keyDate(label: string, date: string | null | undefined): string {
    return [label, date ? formatDay(date, true) : ''].filter(Boolean).join(' ');
  }
}
