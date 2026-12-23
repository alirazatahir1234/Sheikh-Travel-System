import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/services/auth.service';
import { EntitlementStore } from '../../../../core/subscription/entitlement.store';
import { SubscriptionActionResult, TenantSubscription } from '../../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../../core/subscription/subscription-api.service';
import { STATUS_TOKENS, subscriptionErrorMessage } from '../../../../core/subscription/subscription.util';
import { UiToastService } from '../../../../shared/components/ui/toast/ui-toast.service';
import { TenantDatePipe } from '../../../../shared/pipes/tenant-date.pipe';
import { RecordPaymentDialogComponent } from '../../dialogs/record-payment-dialog.component';
import { SubscriptionActionDialogComponent, SubscriptionDialogKind } from '../../dialogs/subscription-action-dialog.component';
import { SgsDayPipe } from '../../shared/sgs.pipes';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { ActionSpec, allowedActions } from '../../shared/subscription-actions';
import { TenantActivityTab } from './tenant-activity.tab';
import { TenantBillingTab } from './tenant-billing.tab';
import { TenantDevicesTab } from './tenant-devices.tab';
import { TenantEntitlementsTab } from './tenant-entitlements.tab';
import { TenantOverviewTab } from './tenant-overview.tab';

type Tab = 'overview' | 'entitlements' | 'devices' | 'billing' | 'activity';
const TABS: readonly Tab[] = ['overview', 'entitlements', 'devices', 'billing', 'activity'];

/**
 * S4–S7 — one company's subscription. The header says the status, why, and the next action; the
 * tabs hold the detail. Platform scope: the company comes from the route and the API audits
 * every read.
 */
@Component({
  selector: 'app-tenant-subscription-page',
  standalone: true,
  imports: [
    RouterLink, TenantDatePipe, SgsDayPipe, StatusChipComponent, SubscriptionActionDialogComponent,
    RecordPaymentDialogComponent, TenantOverviewTab, TenantEntitlementsTab, TenantDevicesTab,
    TenantBillingTab, TenantActivityTab
  ],
  templateUrl: './tenant-subscription.page.html'
})
export class TenantSubscriptionPage implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly auth = inject(AuthService);
  private readonly entitlements = inject(EntitlementStore);
  private readonly toast = inject(UiToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  readonly tenantId = signal(0);
  readonly tab = signal<Tab>('overview');
  readonly tenant = signal<TenantSubscription | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  /** Bumped after every change so the open tab reloads its own data. */
  readonly refresh = signal(0);

  readonly dialogKind = signal<SubscriptionDialogKind | null>(null);
  readonly paymentOpen = signal(false);
  readonly paymentInvoiceId = signal<number | null>(null);
  readonly moreOpen = signal(false);

  readonly actions = computed<ActionSpec[]>(() =>
    allowedActions(this.tenant()?.actions, code => this.auth.hasPermission(code)));
  readonly mainActions = computed(() => this.actions().slice(0, 3));
  readonly moreActions = computed(() => this.actions().slice(3));

  readonly noticeClass = computed(() => {
    switch (this.tenant()?.status) {
      case 'Active': case 'Trial': return 'info';
      case 'Restricted': return 'orange';
      case 'Suspended': case 'Expired': case 'Terminated': return 'danger';
      default: return '';
    }
  });

  /** What the company's own users see, for the "you are not affected" bar. */
  readonly staffBar = computed(() => {
    const t = this.tenant();
    if (!t || t.access === 'Full') return null;
    return STATUS_TOKENS[t.status].label;
  });

  ngOnInit(): void {
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      const id = Number(params.get('tenantId'));
      const tab = (params.get('tab') ?? 'overview') as Tab;
      this.tab.set(TABS.includes(tab) ? tab : 'overview');
      if (id !== this.tenantId()) {
        this.tenantId.set(id);
        this.tenant.set(null);
        this.load();
      }
    });
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getTenant(this.tenantId()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: tenant => { this.tenant.set(tenant); this.loading.set(false); },
      error: err => {
        this.loading.set(false);
        this.error.set(subscriptionErrorMessage(err, 'The subscription could not be loaded.'));
      }
    });
  }

  /** Something changed (here or in a tab): reload the header, open tab, and global shell state. */
  changed(message?: string): void {
    if (message) this.toast.success(message);
    this.entitlements.notifyChanged();
    this.refresh.update(v => v + 1);
    this.load();
  }

  run(spec: ActionSpec): void {
    this.moreOpen.set(false);
    switch (spec.opens) {
      case 'RecordPayment':
        this.openPayment(null);
        return;
      case 'SendReminder':
        this.sendReminder();
        return;
      case 'Review':
        return;
      default:
        this.dialogKind.set(spec.opens);
    }
  }

  openDialog(kind: SubscriptionDialogKind): void {
    this.dialogKind.set(kind);
  }

  openPayment(invoiceId: number | null): void {
    this.paymentInvoiceId.set(invoiceId);
    this.paymentOpen.set(true);
  }

  sendReminder(): void {
    this.api.sendReminder(this.tenantId()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => this.changed('Statement sent to the billing contact.'),
      error: err => this.toast.error(subscriptionErrorMessage(err, 'The statement could not be sent.'))
    });
  }

  onDone(result: SubscriptionActionResult): void {
    this.dialogKind.set(null);
    this.paymentOpen.set(false);
    this.changed(result.message || 'Saved.');
  }
}
