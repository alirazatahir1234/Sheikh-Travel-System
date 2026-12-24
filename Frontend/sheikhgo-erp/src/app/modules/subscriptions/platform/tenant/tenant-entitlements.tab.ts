import { Component, DestroyRef, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../../../core/services/auth.service';
import {
  ConsequencePreview, EntitlementModule, EntitlementsPage, OverrideKind, PaidModule, PaidModuleOffer, SUBSCRIPTION_PERMISSIONS,
  SubscriptionBillingCycle, SubscriptionOverride, TenantSubscription
} from '../../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../../core/subscription/subscription-api.service';
import { addDays, subscriptionErrorMessage } from '../../../../core/subscription/subscription.util';
import { TenantDatePipe } from '../../../../shared/pipes/tenant-date.pipe';
import { ReasonDialogComponent, ReasonDialogConfig, ReasonDialogResult } from '../../dialogs/reason-dialog.component';
import { ActionDialogComponent } from '../../shared/action-dialog.component';
import { SgsDayPipe, SgsLimitPipe, SgsMoneyPipe, SgsNumberPipe } from '../../shared/sgs.pipes';

type OverrideUpdate = 'approve' | 'reject' | 'remove' | 'expiry';

const RULES: { key: string; label: string }[] = [
  { key: 'TRIAL_DAYS', label: 'Trial days' },
  { key: 'INVOICE_LEAD_DAYS', label: 'Invoice lead days' },
  { key: 'PAYMENT_TERMS_DAYS', label: 'Payment terms (days)' },
  { key: 'GRACE_DAYS', label: 'Grace days' },
  { key: 'RESTRICT_DAYS', label: 'Restricted days' },
  { key: 'SUSPENDED_INGEST_DAYS', label: 'GPS intake when suspended (days)' },
  { key: 'RETENTION_DAYS', label: 'Retention (days)' }
];

const SOURCE_LABEL: Record<string, string> = {
  Plan: 'Plan', PlanCore: 'Plan · core', Always: 'Always', Override: 'Override', AddOn: 'Add-on', PaidAddOn: 'Paid module',
  NotInPlan: 'Not in plan', ComingSoon: 'Coming soon'
};

const PER_CYCLE: Record<SubscriptionBillingCycle, string> = { Monthly: 'a month', Quarterly: 'a quarter', Yearly: 'a year' };

const NOW_LABEL: Record<string, { text: string; tone: string }> = {
  Available: { text: 'Available', tone: 'good' },
  ReadOnly: { text: 'Read-only', tone: 'warn' },
  Delivering: { text: 'Delivering', tone: 'good' },
  Restricted: { text: '🔒 Restricted', tone: 'bad' },
  Suspended: { text: '🔒 Suspended', tone: 'bad' },
  Pending: { text: 'Pending', tone: 'violet' },
  Off: { text: '—', tone: '' }
};

/**
 * S5 — why each module is on or off (plan, override, or locked by the status), the effective
 * limits, and the overrides. Every exception is an override with a reason and an expiry.
 */
@Component({
  selector: 'sgs-tenant-entitlements-tab',
  standalone: true,
  imports: [FormsModule, TenantDatePipe, SgsDayPipe, SgsLimitPipe, SgsMoneyPipe, SgsNumberPipe, ActionDialogComponent, ReasonDialogComponent],
  templateUrl: './tenant-entitlements.tab.html'
})
export class TenantEntitlementsTab {
  private readonly api = inject(SubscriptionApiService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly tenant = input.required<TenantSubscription>();
  readonly refresh = input(0);
  readonly changed = output<string>();

  readonly rules = RULES;
  readonly page = signal<EntitlementsPage | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly expanded = signal<ReadonlySet<string>>(new Set());

  readonly canOverride = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.override);
  /** Paid modules change what the company is billed, as a plan change does. */
  readonly canChangePlan = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.changePlan);
  private readonly myUserId = this.auth.getCurrentUser()?.userId ?? null;

  // Add override.
  readonly addOpen = signal(false);
  readonly addBusy = signal(false);
  readonly addError = signal<string | null>(null);
  addKind: OverrideKind = 'AddModule';
  addKey = '';
  addValue: number | null = null;
  addExpiresOn = '';
  addReason = '';
  private readonly addRevision = signal(0);

  // Approve / reject / remove / change expiry.
  readonly update = signal<{ item: SubscriptionOverride; kind: OverrideUpdate } | null>(null);
  readonly updateBusy = signal(false);
  readonly updateError = signal<string | null>(null);

  // Add or end a paid module.
  readonly paid = signal<{ action: 'add' | 'end'; item: PaidModule | PaidModuleOffer } | null>(null);
  readonly paidPreview = signal<ConsequencePreview | null>(null);
  readonly paidPreviewLoading = signal(false);
  readonly paidPreviewError = signal<string | null>(null);
  readonly paidBusy = signal(false);
  readonly paidError = signal<string | null>(null);
  paidReason = '';

  readonly groups = computed(() => {
    const modules = this.page()?.modules ?? [];
    const groups: { group: string; modules: EntitlementModule[] }[] = [];
    for (const module of modules) {
      const last = groups[groups.length - 1];
      if (last && last.group === module.group) last.modules.push(module);
      else groups.push({ group: module.group, modules: [module] });
    }
    return groups;
  });

  readonly visibleOverrides = computed(() =>
    (this.page()?.overrides ?? []).filter(o => o.status === 'Pending' || o.status === 'Active'));
  readonly pastOverrides = computed(() =>
    (this.page()?.overrides ?? []).filter(o => o.status !== 'Pending' && o.status !== 'Active'));

  readonly keyOptions = computed(() => {
    this.addRevision();
    const page = this.page();
    if (!page) return [];
    switch (this.addKind) {
      case 'AddModule':
        return page.modules.filter(m => !m.licensed && m.source !== 'ComingSoon' && m.source !== 'Always' && m.now !== 'Pending')
          .map(m => ({ key: m.code, label: m.name }));
      case 'RemoveModule':
        return page.modules.filter(m => m.licensed && (m.source === 'Plan' || m.source === 'AddOn'))
          .map(m => ({ key: m.code, label: m.name }));
      case 'Limit':
        return page.limits.filter(l => l.source !== 'SubscriptionUnits').map(l => ({ key: l.key, label: l.label }));
      case 'Rule':
        return RULES;
    }
  });

  readonly addInvalid = computed(() => {
    this.addRevision();
    return this.addProblem() !== null;
  });

  readonly addNotes = computed(() => {
    this.addRevision();
    const today = this.tenant().dates.today;
    switch (this.addKind) {
      case 'AddModule': {
        const long = !!this.addExpiresOn && this.addExpiresOn > addDays(today, 30);
        return [
          'The module is switched on for this company only, until the end date.',
          long ? 'Longer than 30 days: a second approver must approve it before it takes effect.' : 'Up to 30 days: it takes effect at once.'
        ];
      }
      case 'RemoveModule': return ['The module is switched off for this company although its plan includes it.'];
      case 'Limit': return ['This company gets its own value for the limit. Leave the value empty for unlimited.'];
      case 'Rule': return ['This company gets its own lifecycle rule; its dates are worked out again at once.'];
    }
  });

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
    this.api.getEntitlements(tenantId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: page => { this.page.set(page); this.loading.set(false); },
      error: err => { this.loading.set(false); this.error.set(subscriptionErrorMessage(err, 'The entitlements could not be loaded.')); }
    });
  }

  sourceLabel(module: EntitlementModule): string {
    return SOURCE_LABEL[module.source] ?? module.source;
  }

  now(module: EntitlementModule): { text: string; tone: string } {
    return NOW_LABEL[module.now] ?? { text: module.now, tone: '' };
  }

  featureSummary(module: EntitlementModule): string {
    const licensed = module.features.filter(f => f.licensed).length;
    return `${licensed} of ${module.features.length} features`;
  }

  toggle(code: string): void {
    const next = new Set(this.expanded());
    if (next.has(code)) next.delete(code); else next.add(code);
    this.expanded.set(next);
  }

  // ── Paid modules ────────────────────────────────────────────────────────────────────────

  perCycle(cycle: SubscriptionBillingCycle): string {
    return PER_CYCLE[cycle] ?? '';
  }

  openPaid(action: 'add' | 'end', item: PaidModule | PaidModuleOffer): void {
    this.paidReason = '';
    this.paidError.set(null);
    this.paidPreview.set(null);
    this.paidPreviewError.set(null);
    this.paidPreviewLoading.set(true);
    this.paid.set({ action, item });
    this.api.preview(this.tenant().tenantId, `paid-modules/${action}`, { moduleCode: item.moduleCode })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: result => {
          if (this.paid()?.item !== item) return;
          this.paidPreviewLoading.set(false);
          this.paidPreview.set(result.preview ?? null);
        },
        error: err => {
          if (this.paid()?.item !== item) return;
          this.paidPreviewLoading.set(false);
          this.paidPreviewError.set(subscriptionErrorMessage(err, 'The preview could not be worked out.'));
        }
      });
  }

  confirmPaid(): void {
    const current = this.paid();
    const reason = this.paidReason.trim();
    if (!current) return;
    if (!reason) { this.paidError.set('A reason is required.'); return; }
    this.paidBusy.set(true);
    this.paidError.set(null);
    this.api.act(this.tenant().tenantId, `paid-modules/${current.action}`, {
      moduleCode: current.item.moduleCode, reason, rowVersion: this.page()?.rowVersion ?? this.tenant().rowVersion
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: result => {
        this.paidBusy.set(false);
        this.paid.set(null);
        this.changed.emit(result.message || 'Paid modules updated.');
      },
      error: err => { this.paidBusy.set(false); this.paidError.set(subscriptionErrorMessage(err)); }
    });
  }

  // ── Add ─────────────────────────────────────────────────────────────────────────────────

  openAdd(kind: OverrideKind = 'AddModule', key = ''): void {
    this.addKind = kind;
    this.addKey = key;
    this.addValue = null;
    this.addExpiresOn = kind === 'AddModule' ? addDays(this.tenant().dates.today, 30) : '';
    this.addReason = '';
    this.addError.set(null);
    this.addRevision.update(v => v + 1);
    if (!key) this.addKey = this.keyOptions()[0]?.key ?? '';
    this.addOpen.set(true);
  }

  addChanged(kindChanged = false): void {
    this.addRevision.update(v => v + 1);
    if (kindChanged) {
      this.addKey = this.keyOptions()[0]?.key ?? '';
      this.addValue = null;
      this.addExpiresOn = this.addKind === 'AddModule' ? addDays(this.tenant().dates.today, 30) : '';
      this.addRevision.update(v => v + 1);
    }
    this.addError.set(null);
  }

  private addProblem(): string | null {
    if (!this.addKey) return 'Choose what the override is for.';
    if (this.addKind === 'AddModule' && !this.addExpiresOn) return 'A module outside the plan needs an end date.';
    if (this.addKind === 'Rule' && (this.addValue === null || this.addValue < 0)) return 'Enter the number of days.';
    if (this.addKind === 'Limit' && this.addValue !== null && this.addValue < 0) return 'A limit cannot be negative.';
    if (this.addExpiresOn && this.addExpiresOn < this.tenant().dates.today) return 'The end date is in the past.';
    if (!this.addReason.trim()) return 'A reason is required.';
    return null;
  }

  confirmAdd(): void {
    const problem = this.addProblem();
    if (problem) { this.addError.set(problem); return; }
    this.addBusy.set(true);
    this.addError.set(null);
    const needsValue = this.addKind === 'Limit' || this.addKind === 'Rule';
    this.api.addOverride(this.tenant().tenantId, {
      kind: this.addKind,
      key: this.addKey,
      value: needsValue ? this.addValue : null,
      expiresOn: this.addExpiresOn || null,
      reason: this.addReason.trim()
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.addBusy.set(false);
        this.addOpen.set(false);
        this.changed.emit('Override saved.');
      },
      error: err => { this.addBusy.set(false); this.addError.set(subscriptionErrorMessage(err)); }
    });
  }

  // ── Approve, reject, remove, change expiry ──────────────────────────────────────────────

  /** The two-person rule: whoever asked for an override cannot approve it. The API enforces it too. */
  canApprove(item: SubscriptionOverride): boolean {
    return this.canOverride && (this.myUserId === null || item.requestedByUserId !== this.myUserId);
  }

  updateConfig(): ReasonDialogConfig {
    const current = this.update();
    const item = current?.item;
    const kind = current?.kind ?? 'remove';
    const context = item ? `${this.tenant().tenantName} · ${item.label}` : null;
    switch (kind) {
      case 'approve':
        return { title: 'Approve override', context, confirmLabel: 'Approve', reasonLabel: 'Note', reasonRequired: false,
          consequences: ['The override takes effect at once and expires on its end date.'] };
      case 'reject':
        return { title: 'Reject override', context, confirmLabel: 'Reject', danger: true,
          consequences: ['Nothing changes for the company. The request stays in the log.'] };
      case 'expiry':
        return { title: 'Change expiry', context, confirmLabel: 'Save expiry',
          fields: [{ key: 'expiresOn', label: 'Expires on', type: 'date', value: item?.expiresOn ?? '', min: this.tenant().dates.today,
            help: 'Leave empty for no end date (not allowed for a module outside the plan).' }] };
      default:
        return { title: 'Remove override', context, confirmLabel: 'Remove override', danger: true,
          consequences: ['The company goes back to what its plan says for this item.'] };
    }
  }

  confirmUpdate(result: ReasonDialogResult): void {
    const current = this.update();
    if (!current) return;
    this.updateBusy.set(true);
    this.updateError.set(null);
    const expiresOn = current.kind === 'expiry' ? (String(result.values['expiresOn'] ?? '') || null) : null;
    this.api.updateOverride(this.tenant().tenantId, current.item.id, current.kind, { reason: result.reason, expiresOn })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.updateBusy.set(false);
          this.update.set(null);
          this.changed.emit('Override updated.');
        },
        error: err => { this.updateBusy.set(false); this.updateError.set(subscriptionErrorMessage(err)); }
      });
  }

  overrideTitle(item: SubscriptionOverride): string {
    switch (item.kind) {
      case 'AddModule': return `+ ${item.label}`;
      case 'RemoveModule': return `− ${item.label}`;
      default: {
        const from = item.planValue === null || item.planValue === undefined ? '∞' : item.planValue.toLocaleString('en-US');
        const to = item.value === null || item.value === undefined ? '∞' : item.value.toLocaleString('en-US');
        return `${item.label} ${from} → ${to}`;
      }
    }
  }
}
