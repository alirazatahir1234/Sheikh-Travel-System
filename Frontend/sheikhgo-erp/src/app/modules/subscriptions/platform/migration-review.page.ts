import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { MigrationReviewRow } from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { TenantDatePipe } from '../../../shared/pipes/tenant-date.pipe';
import { SgsDayPipe, SgsMoneyPipe } from '../shared/sgs.pipes';
import { StatusChipComponent } from '../shared/status-chip.component';
import { SubscriptionsNavComponent } from './subscriptions-nav.component';

/**
 * What the one-off migration did to each company: the old label next to the status the new
 * rules work out, with the reason. Read it once after go-live, before trusting the dunning dates.
 */
@Component({
  selector: 'app-subscription-migration-review-page',
  standalone: true,
  imports: [RouterLink, TenantDatePipe, SgsDayPipe, SgsMoneyPipe, StatusChipComponent, SubscriptionsNavComponent],
  template: `
    <div class="sgs sgs-page">
      <div class="sgs-crumbs">Platform › Commercial</div>
      <div class="sgs-head">
        <div>
          <h1 class="sgs-title">Migration review</h1>
          <p class="sgs-sub">Each company's old subscription label next to the status worked out from its invoices.</p>
        </div>
      </div>
      <sgs-subscriptions-nav active="migration" />

      @if (error()) { <div class="sgs-error" role="alert">{{ error() }}</div> }
      @else if (loading()) { <div class="sgs-loading">Loading…</div> }
      @else {
        @if (changedCount()) {
          <div class="sgs-notice" role="status">
            <span class="text"><b>{{ changedCount() }} of {{ rows().length }}</b> companies have a status that differs from the old label. Check those first.</span>
          </div>
        }
        <div class="sgs-table-wrap">
          <table class="sgs-table">
            <thead>
              <tr>
                <th>Company</th><th>Before</th><th>Now</th><th>Plan</th><th class="sgs-right">Recurring</th>
                <th>Oldest unpaid due</th><th>Suspends</th><th>Why</th><th>Migrated</th>
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.tenantId) {
                <tr>
                  <td><a class="sgs-link" [routerLink]="['/platform/subscriptions', row.tenantId]">{{ row.tenantName || ('Company ' + row.tenantId) }}</a></td>
                  <td>
                    <div>{{ row.oldStatus || '—' }}</div>
                    @if (row.oldTenantIsActive === false) { <div class="second-line sgs-danger-text">company was switched off</div> }
                    @if (row.oldMonthlyAmount !== null && row.oldMonthlyAmount !== undefined) {
                      <div class="second-line">{{ row.oldMonthlyAmount | sgsMoney:row.oldCurrencyCode }}</div>
                    }
                  </td>
                  <td><sgs-status-chip [status]="row.newStatus" /></td>
                  <td>
                    <div>{{ row.planCode }}@if (row.planVersion) { v{{ row.planVersion }} }</div>
                    <div class="second-line">{{ row.billingCycle }}@if (row.licensedUnits) { · {{ row.licensedUnits }} units }</div>
                  </td>
                  <td class="sgs-right sgs-num">{{ row.recurringAmount | sgsMoney:row.currencyCode }}</td>
                  <td>{{ row.oldestUnpaidDueOn | sgsDay:true }}</td>
                  <td>{{ row.suspendsOn | sgsDay:true }}</td>
                  <td class="sgs-muted" style="max-width:280px">{{ row.reason }}</td>
                  <td class="sgs-nowrap">{{ row.migratedAtUtc | tenantDate:'d MMM y HH:mm' }}</td>
                </tr>
              } @empty {
                <tr><td colspan="9" class="sgs-empty">The migration has not recorded any company yet.</td></tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `
})
export class SubscriptionMigrationReviewPage implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly destroyRef = inject(DestroyRef);

  readonly rows = signal<MigrationReviewRow[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  readonly changedCount = computed(() =>
    this.rows().filter(r => (r.oldStatus ?? '').replace(/\s+/g, '').toLowerCase() !== r.newStatus.toLowerCase()).length);

  ngOnInit(): void {
    this.api.getMigrationReview().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: rows => { this.rows.set(rows); this.loading.set(false); },
      error: err => { this.loading.set(false); this.error.set(subscriptionErrorMessage(err, 'The migration review could not be loaded.')); }
    });
  }
}
