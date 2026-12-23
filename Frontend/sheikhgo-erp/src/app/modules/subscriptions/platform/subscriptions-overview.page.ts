import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Subject, forkJoin, of } from 'rxjs';
import { catchError, debounceTime, map, switchMap, tap } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import { EntitlementStore } from '../../../core/subscription/entitlement.store';
import {
  NeedsActionItem, SUBSCRIPTION_PERMISSIONS, SUBSCRIPTION_STATUSES, SubscriptionActionResult,
  SubscriptionListRow, SubscriptionStatus, SubscriptionsPage, TenantSubscription
} from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import {
  STATUS_TOKENS, formatAmounts, formatDay, statusCount, subscriptionErrorMessage, usagePercent
} from '../../../core/subscription/subscription.util';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TenantDatePipe } from '../../../shared/pipes/tenant-date.pipe';
import { ReasonDialogComponent, ReasonDialogConfig, ReasonDialogResult } from '../dialogs/reason-dialog.component';
import { RecordPaymentDialogComponent } from '../dialogs/record-payment-dialog.component';
import { SubscriptionActionDialogComponent, SubscriptionDialogKind } from '../dialogs/subscription-action-dialog.component';
import { SgsMoneyPipe, SgsNumberPipe } from '../shared/sgs.pipes';
import { StatusChipComponent } from '../shared/status-chip.component';
import { ActionSpec, actionSpec, downloadText, toCsv } from '../shared/subscription-actions';
import { SubscriptionsNavComponent } from './subscriptions-nav.component';

type QuickFilter = '' | 'needsAction' | 'suspendsSoon' | 'overLimit';

interface KpiTile {
  key: string;
  label: string;
  value: string;
  hint: string;
  dot?: string;
  status?: SubscriptionStatus;
}

/** S1 — every company's subscription: KPIs, the "needs action" queue and the list. */
@Component({
  selector: 'app-subscriptions-overview-page',
  standalone: true,
  imports: [
    FormsModule, RouterLink, TenantDatePipe, SgsMoneyPipe, SgsNumberPipe,
    StatusChipComponent, SubscriptionsNavComponent, SubscriptionActionDialogComponent,
    RecordPaymentDialogComponent, ReasonDialogComponent
  ],
  templateUrl: './subscriptions-overview.page.html'
})
export class SubscriptionsOverviewPage implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly auth = inject(AuthService);
  private readonly entitlements = inject(EntitlementStore);
  private readonly toast = inject(UiToastService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly statuses = SUBSCRIPTION_STATUSES;
  readonly statusTokens = STATUS_TOKENS;

  readonly page = signal<SubscriptionsPage | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  // Filters. The KPIs always cover every company; the filters narrow the rows only.
  search = '';
  statusFilter = '';
  planFilter = '';
  readonly quick = signal<QuickFilter>('');
  /** Plan choices, kept from the unfiltered load so narrowing the rows does not shrink the list. */
  readonly planOptions = signal<{ code: string; name: string }[]>([]);

  readonly selected = signal<ReadonlySet<number>>(new Set());
  readonly working = signal(false);

  // Dialogs.
  readonly dialogTenant = signal<TenantSubscription | null>(null);
  readonly dialogKind = signal<SubscriptionDialogKind | null>(null);
  readonly paymentOpen = signal(false);
  readonly closeRequest = signal<{ item: NeedsActionItem; done: boolean } | null>(null);
  readonly closeBusy = signal(false);
  readonly closeError = signal<string | null>(null);
  readonly assignOpen = signal(false);
  assignTenantId: number | null = null;

  private readonly reload$ = new Subject<void>();

  readonly canRunLifecycle = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.suspend);
  readonly canChangePlan = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.changePlan);

  readonly rows = computed(() => this.page()?.rows ?? []);
  readonly queue = computed(() => this.page()?.needsAction ?? []);

  readonly tiles = computed<KpiTile[]>(() => {
    const k = this.page()?.kpis;
    if (!k) return [];
    return [
      { key: 'Active', label: 'Active', status: 'Active', dot: STATUS_TOKENS.Active.dot, value: String(k.active),
        hint: k.cancelled ? `+${k.cancelled} cancelling` : 'in good standing' },
      { key: 'Trial', label: 'Trial', status: 'Trial', dot: STATUS_TOKENS.Trial.dot, value: String(k.trial),
        hint: `ends ≤ 7 d: ${k.trialsEndingWithin7Days}` },
      { key: 'PastDue', label: 'Past due', status: 'PastDue', dot: STATUS_TOKENS.PastDue.dot, value: String(k.pastDue),
        hint: formatAmounts(k.pastDueOutstanding) },
      { key: 'Restricted', label: 'Restricted', status: 'Restricted', dot: STATUS_TOKENS.Restricted.dot, value: String(k.restricted),
        hint: formatAmounts(k.restrictedOutstanding) },
      { key: 'Suspended', label: 'Suspended', status: 'Suspended', dot: STATUS_TOKENS.Suspended.dot, value: String(k.suspended),
        hint: `${k.manualHolds} manual hold${k.manualHolds === 1 ? '' : 's'}` },
      { key: 'Expired', label: 'Expired', status: 'Expired', dot: STATUS_TOKENS.Expired.dot, value: String(k.expired),
        hint: k.expiredRetentionDaysLeft === null || k.expiredRetentionDaysLeft === undefined
          ? 'none in retention' : `retention ${k.expiredRetentionDaysLeft} d left` },
      { key: 'Mrr', label: 'MRR', value: formatAmounts(k.mrr), hint: 'active + dunning' },
      { key: 'Outstanding', label: 'Outstanding', value: formatAmounts(k.outstanding),
        hint: `${k.tenantsWithOutstanding} tenant${k.tenantsWithOutstanding === 1 ? '' : 's'}` }
    ];
  });

  /** One MRR column header per page: the currency when every row shares it, otherwise none. */
  readonly mrrCurrency = computed(() => {
    const codes = new Set(this.rows().map(r => r.currencyCode));
    return codes.size === 1 ? [...codes][0] : null;
  });

  readonly selectedCount = computed(() => this.selected().size);

  ngOnInit(): void {
    this.reload$.pipe(
      debounceTime(200),
      tap(() => { this.loading.set(true); this.error.set(null); }),
      switchMap(() => this.api.getPage({
        status: this.statusFilter, plan: this.planFilter, q: this.search.trim(), filter: this.quick()
      }).pipe(
        catchError(err => {
          this.error.set(subscriptionErrorMessage(err, 'The subscriptions could not be loaded.'));
          return of(null);
        })
      )),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(page => {
      this.loading.set(false);
      if (!page) return;
      this.page.set(page);
      this.selected.set(new Set());
      if (!this.statusFilter && !this.planFilter && !this.search.trim() && !this.quick()) {
        const plans = new Map<string, string>();
        for (const row of page.rows) plans.set(row.planCode, row.planName);
        this.planOptions.set([...plans].map(([code, name]) => ({ code, name })).sort((a, b) => a.name.localeCompare(b.name)));
      }
    });
    this.reload();
  }

  reload(): void {
    this.reload$.next();
  }

  countOf(status: SubscriptionStatus): number {
    const k = this.page()?.kpis;
    return k ? statusCount(k, status) : 0;
  }

  setQuick(filter: QuickFilter): void {
    this.quick.set(this.quick() === filter ? '' : filter);
    this.reload();
  }

  filterByStatus(status: SubscriptionStatus | undefined): void {
    if (!status) return;
    this.statusFilter = this.statusFilter === status ? '' : status;
    this.reload();
  }

  percent(row: SubscriptionListRow): number {
    return usagePercent(row.unitsUsed, row.licensedUnits) ?? 0;
  }

  planLine(row: SubscriptionListRow): string {
    if (row.status === 'Pending') return '';
    if (row.status === 'Trial') return 'Trial';
    return `${row.billingCycle} · ${row.autoRenew ? 'auto-renew' : 'renew off'}`;
  }

  keyDate(row: SubscriptionListRow): string {
    return row.keyDate ? `${row.keyDateLabel} ${formatDay(row.keyDate)}` : row.keyDateLabel;
  }

  primary(row: SubscriptionListRow): ActionSpec | null {
    const spec = actionSpec(row.primaryAction);
    return spec && this.auth.hasPermission(spec.permission) ? spec : null;
  }

  queueButtons(item: NeedsActionItem): ActionSpec[] {
    return item.actions
      .map(code => actionSpec(code))
      .filter((spec): spec is ActionSpec => !!spec && this.auth.hasPermission(spec.permission));
  }

  open(tenantId: number, tab = ''): void {
    void this.router.navigate(tab ? ['/platform/subscriptions', tenantId, tab] : ['/platform/subscriptions', tenantId]);
  }

  // ── Selection and bulk reminder ─────────────────────────────────────────────────────────

  toggle(tenantId: number, checked: boolean): void {
    const next = new Set(this.selected());
    if (checked) next.add(tenantId); else next.delete(tenantId);
    this.selected.set(next);
  }

  toggleAll(checked: boolean): void {
    this.selected.set(checked ? new Set(this.rows().map(r => r.tenantId)) : new Set());
  }

  sendBulkReminders(): void {
    const targets = this.rows().filter(r => this.selected().has(r.tenantId) && r.outstanding > 0);
    if (!targets.length) {
      this.toast.info('None of the selected companies has an open invoice.');
      return;
    }
    this.working.set(true);
    forkJoin(targets.map(row => this.api.sendReminder(row.tenantId).pipe(map(() => true), catchError(() => of(false)))))
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(results => {
        this.working.set(false);
        const sent = results.filter(Boolean).length;
        const failed = results.length - sent;
        if (failed) this.toast.warning(`${sent} reminder${sent === 1 ? '' : 's'} sent, ${failed} failed.`);
        else this.toast.success(`${sent} reminder${sent === 1 ? '' : 's'} sent.`);
        this.reload();
      });
  }

  // ── Actions ─────────────────────────────────────────────────────────────────────────────

  run(spec: ActionSpec, tenantId: number, item?: NeedsActionItem): void {
    switch (spec.opens) {
      case 'SendReminder':
        this.working.set(true);
        this.api.sendReminder(tenantId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
          next: () => { this.working.set(false); this.toast.success('Reminder sent.'); this.reload(); },
          error: err => { this.working.set(false); this.toast.error(subscriptionErrorMessage(err, 'The reminder could not be sent.')); }
        });
        return;
      case 'Review':
        this.open(tenantId, item?.kind === 'OverrideApproval' ? 'entitlements' : '');
        return;
      case 'RecordPayment':
        this.withTenant(tenantId, () => this.paymentOpen.set(true));
        return;
      default:
        this.openDialog(tenantId, spec.opens);
    }
  }

  openDialog(tenantId: number, kind: SubscriptionDialogKind): void {
    this.withTenant(tenantId, () => this.dialogKind.set(kind));
  }

  /** A dialog needs the company's current subscription (and its row version) before it opens. */
  private withTenant(tenantId: number, then: () => void): void {
    this.working.set(true);
    this.api.getTenant(tenantId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: tenant => {
        this.working.set(false);
        this.dialogTenant.set(tenant);
        then();
      },
      error: err => {
        this.working.set(false);
        this.toast.error(subscriptionErrorMessage(err, 'The subscription could not be opened.'));
      }
    });
  }

  closeDialogs(): void {
    this.dialogKind.set(null);
    this.paymentOpen.set(false);
    this.dialogTenant.set(null);
  }

  onDone(result: SubscriptionActionResult): void {
    this.closeDialogs();
    this.toast.success(result.message || 'Saved.');
    this.entitlements.notifyChanged();
    this.reload();
  }

  startAssign(): void {
    this.assignTenantId = this.rows().find(r => r.status === 'Pending')?.tenantId ?? this.rows()[0]?.tenantId ?? null;
    this.assignOpen.set(true);
  }

  confirmAssign(): void {
    const tenantId = this.assignTenantId;
    this.assignOpen.set(false);
    if (tenantId) this.openDialog(tenantId, 'ChangePlan');
  }

  // ── Change requests from companies ──────────────────────────────────────────────────────

  closeRequestConfig(): ReasonDialogConfig {
    const request = this.closeRequest();
    return {
      title: request?.done ? 'Mark request as done' : 'Dismiss request',
      context: request ? `${request.item.tenantName} · ${request.item.line}` : null,
      confirmLabel: request?.done ? 'Mark as done' : 'Dismiss request',
      reasonLabel: 'Note',
      reasonRequired: !request?.done,
      reasonPlaceholder: 'What was agreed with the company'
    };
  }

  confirmCloseRequest(result: ReasonDialogResult): void {
    const request = this.closeRequest();
    if (!request?.item.referenceId) return;
    this.closeBusy.set(true);
    this.closeError.set(null);
    this.api.closeChangeRequest(request.item.referenceId, request.done, result.reason)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.closeBusy.set(false);
          this.closeRequest.set(null);
          this.toast.success(request.done ? 'Request closed as done.' : 'Request dismissed.');
          this.reload();
        },
        error: err => {
          this.closeBusy.set(false);
          this.closeError.set(subscriptionErrorMessage(err));
        }
      });
  }

  // ── Engine and export ───────────────────────────────────────────────────────────────────

  runLifecycle(): void {
    this.working.set(true);
    this.api.runLifecycle().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: stats => {
        this.working.set(false);
        this.toast.success(`Lifecycle run finished: ${stats.evaluated} checked, ${stats.changed} changed, ${stats.invoicesIssued} invoices issued.`);
        this.reload();
      },
      error: err => {
        this.working.set(false);
        this.toast.error(subscriptionErrorMessage(err, 'The lifecycle run failed.'));
      }
    });
  }

  exportCsv(): void {
    const header = ['Company', 'Code', 'Plan', 'Version', 'Cycle', 'Auto-renew', 'Status', 'Manual hold', 'Units used',
      'Licensed units', 'Key date', 'Date', 'Outstanding', 'MRR', 'Currency'];
    const rows = this.rows().map(r => [
      r.tenantName, r.tenantCode ?? '', r.planName, r.planVersion, r.billingCycle, r.autoRenew ? 'Yes' : 'No',
      STATUS_TOKENS[r.status].label, r.isManualHold ? 'Yes' : 'No', r.unitsUsed, r.licensedUnits,
      r.keyDateLabel, r.keyDate ?? '', r.outstanding, r.mrr, r.currencyCode
    ]);
    downloadText('subscriptions.csv', toCsv(header, rows));
  }
}
