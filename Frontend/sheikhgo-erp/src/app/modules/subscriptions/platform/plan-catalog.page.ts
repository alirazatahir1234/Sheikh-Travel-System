import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import {
  PlanCard, PlanCatalog, PlanLimit, PlanVersion, PlanVersionDraft, PlanVertical, SUBSCRIPTION_PERMISSIONS
} from '../../../core/subscription/subscription.models';
import { startingModules } from '../../../core/subscription/plan-vertical.util';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { formatMoney, formatNumber, subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { SubscriptionsNavComponent } from './subscriptions-nav.component';
import {
  ReasonDialogComponent, ReasonDialogConfig, ReasonDialogResult
} from '../dialogs/reason-dialog.component';

/** S2 — plans as cards (one per plan, older versions below) and the module matrix. */
@Component({
  selector: 'app-plan-catalog-page',
  standalone: true,
  imports: [FormsModule, RouterLink, SubscriptionsNavComponent, ReasonDialogComponent],
  templateUrl: './plan-catalog.page.html'
})
export class PlanCatalogPage implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(UiToastService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly catalog = signal<PlanCatalog | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly working = signal(false);
  readonly showOlder = signal(false);

  readonly canManage = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.plansManage);

  // "+ New plan"
  readonly newOpen = signal(false);
  readonly newError = signal<string | null>(null);
  newCode = '';
  newName = '';
  newDescription = '';
  newCurrency = '';
  private codeManuallyEdited = false;

  /** What kind of business the plan is for; it decides the modules the draft starts with. */
  readonly verticals = signal<PlanVertical[]>([]);
  readonly verticalsError = signal<string | null>(null);
  readonly newVertical = signal('');
  readonly pickedVerticals = signal<string[]>([]);
  readonly selectedVertical = computed(() => this.verticals().find(v => v.code === this.newVertical()) ?? null);
  /** The verticals to pick from when the selected one (Enterprise) is composed of others. */
  readonly composable = computed(() => {
    const parts = this.selectedVertical()?.includedVerticals ?? [];
    return this.verticals().filter(v => parts.includes(v.code));
  });
  readonly starting = computed(() => {
    const vertical = this.selectedVertical();
    return vertical ? startingModules(vertical, this.pickedVerticals(), this.verticals()) : { modules: [], addOns: [] };
  });

  readonly livePlans = computed(() => (this.catalog()?.plans ?? []).filter(p => !p.isArchived));
  readonly archivedPlans = computed(() => (this.catalog()?.plans ?? []).filter(p => p.isArchived));
  readonly olderVersions = computed(() => (this.catalog()?.plans ?? []).flatMap(p => p.olderVersions));
  /** The plans that have a column in the matrix, in card order. */
  readonly matrixPlans = computed(() => this.livePlans().filter(p => !!p.current));
  readonly groups = computed(() => {
    const rows = this.catalog()?.matrix ?? [];
    return rows.map((row, index) => ({ row, firstOfGroup: index === 0 || rows[index - 1].group !== row.group }));
  });

  readonly summary = computed(() => {
    const c = this.catalog();
    if (!c) return '';
    const currencies = [...new Set(c.plans.filter(p => p.current && !p.isArchived).map(p => p.current!.currencyCode))];
    const parts = [`${c.publishedCount} published`, `${c.archivedCount} archived`];
    if (currencies.length) parts.push(`billing currency ${currencies.join(', ')}`);
    return parts.join(' · ');
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getCatalog().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: catalog => { this.catalog.set(catalog); this.loading.set(false); },
      error: err => { this.loading.set(false); this.error.set(subscriptionErrorMessage(err, 'The plan catalog could not be loaded.')); }
    });
  }

  /** "Rs. 17,000 / year" for a plan with its own yearly price (SG-47), else the monthly price. */
  price(v: PlanVersion): string {
    const per = v.pricingModel === 'PerUnit' ? ' / vehicle' : '';
    if (v.offerYearly && (v.priceYearly ?? 0) > 0) return `${formatMoney(v.priceYearly, v.currencyCode)}${per} / year`;
    return `${formatMoney(v.unitPriceMonthly, v.currencyCode)}${per} / month`;
  }

  priceNote(v: PlanVersion): string {
    const parts = [v.pricingModel === 'Flat' ? 'per company' : `min. ${v.minUnits} vehicle${v.minUnits === 1 ? '' : 's'}`];
    const exactYearly = v.offerYearly && (v.priceYearly ?? 0) > 0;
    if (v.offerYearly && !exactYearly) {
      const yearly = v.unitPriceMonthly * 12 * (1 - v.yearlyDiscountPct / 100);
      parts.push(`yearly ${formatMoney(yearly, v.currencyCode)}${v.pricingModel === 'PerUnit' ? ' / vehicle' : ''}`);
    }
    if (exactYearly && v.offerMonthly) {
      parts.push(`monthly ${formatMoney(v.unitPriceMonthly, v.currencyCode)}${v.pricingModel === 'PerUnit' ? ' / vehicle' : ''}`);
    }
    return parts.join(' · ');
  }

  limit(v: PlanVersion, key: string): string {
    const found: PlanLimit | undefined = v.limits.find(l => l.key === key);
    if (!found || found.value === null || found.value === undefined) return '∞';
    return formatNumber(found.value);
  }

  aiCredits(v: PlanVersion): string {
    const found = v.limits.find(l => l.key === 'AI_CREDITS');
    if (!found || found.value === null || found.value === undefined) return '∞';
    return found.value === 0 ? '—' : `${formatNumber(found.value)} / mo`;
  }

  rules(v: PlanVersion): string {
    return `Trial ${v.trialDays ? v.trialDays + ' d' : '—'} · grace ${v.graceDays} d · restrict ${v.restrictDays} d`;
  }

  cell(row: { cells: { planCode: string; state: string }[] }, planCode: string): string {
    const state = row.cells.find(c => c.planCode === planCode)?.state;
    return state === 'Included' ? '✓' : state === 'AddOn' ? '+' : '—';
  }

  cellLabel(row: { cells: { planCode: string; state: string }[] }, planCode: string): string {
    const state = row.cells.find(c => c.planCode === planCode)?.state;
    return state === 'Included' ? 'Included' : state === 'AddOn' ? 'Paid add-on' : 'Not available';
  }

  /** Opens the plan's draft, creating one from the published version when there is none. */
  edit(card: PlanCard): void {
    if (card.draftVersionId) {
      void this.router.navigate(['/platform/plans/versions', card.draftVersionId]);
      return;
    }
    if (!this.canManage) {
      if (card.current) void this.router.navigate(['/platform/plans/versions', card.current.id]);
      return;
    }
    this.working.set(true);
    this.api.createDraft(card.planCode).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: id => { this.working.set(false); void this.router.navigate(['/platform/plans/versions', id]); },
      error: err => { this.working.set(false); this.toast.error(subscriptionErrorMessage(err, 'A draft could not be started.')); }
    });
  }

  // ── Reason dialog for archive / restore ──────────────────────────────
  readonly reasonTarget = signal<PlanCard | null>(null);
  readonly reasonAction = signal<'archive' | 'restore'>('archive');
  readonly reasonBusy = signal(false);
  readonly reasonError = signal<string | null>(null);

  readonly reasonConfig = computed<ReasonDialogConfig | null>(() => {
    const card = this.reasonTarget();
    if (!card) return null;
    const isArchive = this.reasonAction() === 'archive';
    return {
      title: `${isArchive ? 'Archive' : 'Restore'} ${card.planName}`,
      context: isArchive
        ? 'It can no longer be assigned to new companies. Companies already on it keep it.'
        : 'Its last published version becomes assignable again.',
      confirmLabel: isArchive ? 'Archive' : 'Restore',
      danger: isArchive,
      reasonRequired: true,
      reasonPlaceholder: 'Why is this plan being ' + (isArchive ? 'archived' : 'restored') + '?'
    };
  });

  archive(card: PlanCard): void {
    this.reasonAction.set('archive');
    this.reasonError.set(null);
    this.reasonTarget.set(card);
  }

  /** Brings an archived plan back; its last published version becomes assignable again. */
  restore(card: PlanCard): void {
    this.reasonAction.set('restore');
    this.reasonError.set(null);
    this.reasonTarget.set(card);
  }

  confirmReason(result: ReasonDialogResult): void {
    const card = this.reasonTarget();
    if (!card) return;
    this.reasonBusy.set(true);
    this.reasonError.set(null);
    const action = this.reasonAction();
    const call = action === 'archive'
      ? this.api.archivePlan(card.planCode, result.reason)
      : this.api.restorePlan(card.planCode, result.reason);
    call.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.reasonBusy.set(false);
        this.reasonTarget.set(null);
        this.toast.success(`${card.planName} ${action === 'archive' ? 'archived' : 'restored'}.`);
        this.load();
      },
      error: err => {
        this.reasonBusy.set(false);
        this.reasonError.set(subscriptionErrorMessage(err, `The plan could not be ${action === 'archive' ? 'archived' : 'restored'}.`));
      }
    });
  }

  openNew(): void {
    this.newCode = '';
    this.newName = '';
    this.newDescription = '';
    this.codeManuallyEdited = false;
    // The currency other plans bill in is the likely choice; it is shown and can be changed.
    this.newCurrency = this.livePlans().find(p => p.current)?.current?.currencyCode ?? '';
    this.newError.set(null);
    this.newVertical.set(this.verticals()[0]?.code ?? '');
    this.pickedVerticals.set([]);
    this.newOpen.set(true);
    if (!this.verticals().length) this.loadVerticals();
  }

  loadVerticals(): void {
    this.verticalsError.set(null);
    this.api.getPlanVerticals().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: verticals => {
        this.verticals.set(verticals);
        if (!this.newVertical()) this.newVertical.set(verticals[0]?.code ?? '');
      },
      error: err => this.verticalsError.set(subscriptionErrorMessage(err, 'The kinds of business could not be loaded.'))
    });
  }

  onVerticalChange(code: string): void {
    this.newVertical.set(code);
    this.pickedVerticals.set([]);
    this.newError.set(null);
  }

  togglePicked(code: string, picked: boolean): void {
    this.pickedVerticals.update(codes => picked ? [...codes, code] : codes.filter(c => c !== code));
    this.newError.set(null);
  }

  moduleName(code: string): string {
    return this.catalog()?.moduleOptions?.find(m => m.code === code)?.name ?? code;
  }

  onNewNameChange(name: string): void {
    this.newName = name;
    if (!this.codeManuallyEdited) {
      this.newCode = this.formatPlanCode(name);
    }
    if (this.newError()) this.newError.set(null);
  }

  onNewCodeChange(code: string): void {
    this.newCode = code;
    this.codeManuallyEdited = code.trim().length > 0;
    if (this.newError()) this.newError.set(null);
  }

  private formatPlanCode(raw: string): string {
    return raw
      .trim()
      .toUpperCase()
      .replace(/[^A-Z0-9]+/g, '_')
      .replace(/^_+|_+$/g, '')
      .slice(0, 30);
  }

  createPlan(): void {
    const code = this.formatPlanCode(this.newCode || this.newName);
    const currency = this.newCurrency.trim().toUpperCase();
    if (!code || !this.newName.trim()) { this.newError.set('A code and a name are required.'); return; }
    if (!/^[A-Z]{3}$/.test(currency)) { this.newError.set('Enter the billing currency as a three-letter code, for example PKR.'); return; }

    const vertical = this.selectedVertical();
    if (!vertical) { this.newError.set('Choose what kind of business the plan is for.'); return; }
    if (this.composable().length && !this.pickedVerticals().length) {
      this.newError.set(`Pick at least one business for the ${vertical.displayName} plan.`);
      return;
    }

    const template = this.livePlans().find(p => p.current)?.current;
    const draft: PlanVersionDraft = {
      pricingModel: 'PerUnit',
      currencyCode: currency,
      unitPriceMonthly: 0,
      quarterlyDiscountPct: template?.quarterlyDiscountPct ?? 0,
      yearlyDiscountPct: template?.yearlyDiscountPct ?? 0,
      offerMonthly: true,
      offerQuarterly: false,
      offerYearly: true,
      minUnits: 1,
      setupFee: 0,
      trialDays: template?.trialDays ?? 14,
      invoiceLeadDays: template?.invoiceLeadDays ?? 7,
      paymentTermsDays: template?.paymentTermsDays ?? 14,
      graceDays: template?.graceDays ?? 7,
      restrictDays: template?.restrictDays ?? 7,
      suspendedIngestDays: template?.suspendedIngestDays ?? 30,
      retentionDays: template?.retentionDays ?? 90,
      reminderDays: template?.reminderDays ?? [-7, -3, 0],
      planGroup: vertical.code,
      allowSelfUpgrade: false,
      allowSelfDowngrade: false,
      changeNotes: null,
      modules: this.starting().modules,
      addOnModules: this.starting().addOns,
      limits: []
    };

    this.working.set(true);
    this.newError.set(null);
    this.api.createPlan(code, this.newName.trim(), this.newDescription.trim() || null, draft)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: id => {
          this.working.set(false);
          this.newOpen.set(false);
          void this.router.navigate(['/platform/plans/versions', id]);
        },
        error: err => { this.working.set(false); this.newError.set(subscriptionErrorMessage(err, 'The plan could not be created.')); }
      });
  }
}
