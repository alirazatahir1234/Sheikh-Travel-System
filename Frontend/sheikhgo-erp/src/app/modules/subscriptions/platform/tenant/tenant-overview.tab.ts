import { Component, DestroyRef, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/services/auth.service';
import { SUBSCRIPTION_PERMISSIONS, SubscriptionPaymentStatus, TenantSubscription } from '../../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../../core/subscription/subscription-api.service';
import { CYCLE_LABEL, relativeDays, subscriptionErrorMessage } from '../../../../core/subscription/subscription.util';
import { TenantDatePipe } from '../../../../shared/pipes/tenant-date.pipe';
import { ReasonDialogComponent, ReasonDialogConfig, ReasonDialogResult } from '../../dialogs/reason-dialog.component';
import { ActivityListComponent } from '../../shared/activity-list.component';
import { LifecycleTimelineComponent } from '../../shared/lifecycle-timeline.component';
import { SgsDayPipe, SgsMoneyPipe } from '../../shared/sgs.pipes';
import { ActionSpec } from '../../shared/subscription-actions';
import { UsageMeterComponent } from '../../shared/usage-meter.component';

/** S4 — one status, the dates behind it, the balance, and what the company's users experience. */
@Component({
  selector: 'sgs-tenant-overview-tab',
  standalone: true,
  imports: [
    RouterLink, TenantDatePipe, SgsDayPipe, SgsMoneyPipe, LifecycleTimelineComponent, UsageMeterComponent,
    ActivityListComponent, ReasonDialogComponent
  ],
  templateUrl: './tenant-overview.tab.html'
})
export class TenantOverviewTab {
  private readonly api = inject(SubscriptionApiService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly tenant = input.required<TenantSubscription>();

  readonly action = output<ActionSpec>();
  readonly payment = output<void>();
  readonly statement = output<void>();
  readonly changed = output<string>();

  readonly canRecordPayment = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.recordPayment);
  readonly canChangePlan = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.changePlan);

  readonly renewOpen = signal(false);
  readonly renewBusy = signal(false);
  readonly renewError = signal<string | null>(null);

  readonly cycleUnit = computed(() => CYCLE_LABEL[this.tenant().plan.billingCycle] ?? 'period');
  readonly priceUnit = computed(() => this.tenant().plan.pricingModel === 'PerUnit' ? ' / vehicle / month' : ' / month');

  readonly renewConfig = computed<ReasonDialogConfig>(() => {
    const t = this.tenant();
    const turningOn = !t.plan.autoRenew;
    return {
      title: turningOn ? 'Turn auto-renew on' : 'Turn auto-renew off',
      context: `${t.tenantName} · ${t.plan.planName} v${t.plan.planVersion}`,
      status: t.status,
      confirmLabel: turningOn ? 'Turn on' : 'Turn off',
      consequences: turningOn
        ? ['The subscription renews at each period end and the next invoice is issued ahead of it.']
        : ['The subscription ends at the current period end unless it is renewed by hand. No further invoices are issued.']
    };
  });

  /** Words for the payment status (SG-47). */
  paymentStatusLabel(status: SubscriptionPaymentStatus): string {
    switch (status) {
      case 'Paid': return 'Paid';
      case 'NothingDue': return 'Nothing due';
      case 'Due': return 'Due';
      case 'PartiallyPaid': return 'Partly paid';
      case 'Overdue': return 'Overdue';
    }
  }

  relative(date: string | null | undefined): string {
    return relativeDays(this.tenant().dates.today, date);
  }

  setAutoRenew(result: ReasonDialogResult): void {
    const t = this.tenant();
    const autoRenew = !t.plan.autoRenew;
    this.renewBusy.set(true);
    this.renewError.set(null);
    this.api.act(t.tenantId, 'auto-renew', { autoRenew, reason: result.reason, rowVersion: t.rowVersion })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.renewBusy.set(false);
          this.renewOpen.set(false);
          this.changed.emit(autoRenew ? 'Auto-renew is on.' : 'Auto-renew is off.');
        },
        error: err => {
          this.renewBusy.set(false);
          this.renewError.set(subscriptionErrorMessage(err));
        }
      });
  }
}
