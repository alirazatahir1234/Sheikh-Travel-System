import { Component, DestroyRef, HostListener, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { finalize, timeout } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import {
  BILLING_CURRENCIES, PlanCard, PlanCatalog, PlanLimit, PlanVersion, PlanVersionDraft, SUBSCRIPTION_PERMISSIONS
} from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { formatMoney, formatNumber, subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { currencyLabel } from '../../../core/utils/currency-label';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { SubscriptionsNavComponent } from './subscriptions-nav.component';
// MULTI_VERTICAL_BACKEND_PENDING(B.3): replace this client constant with a call to
// `SubscriptionApiService.getVerticals()` once the `/verticals` endpoint lands. The client
// catalog stays as a fallback for offline / failed-call cases.
import {
  ENTERPRISE_VERTICAL,
  findVertical,
  FLEET_TRACKING_VERTICAL,
  PlanVertical,
  PlanVerticalCode,
  PLAN_VERTICAL_CATALOG,
  resolveAddOnModules,
  resolveIncludedModules
} from '../../../core/subscription/plan-vertical-catalog';

const REQUEST_TIMEOUT_MS = 25_000;

/** S2 — plans as cards (one per plan, older versions below) and the module matrix. */
@Component({
  selector: 'app-plan-catalog-page',
  standalone: true,
  imports: [FormsModule, RouterLink, SubscriptionsNavComponent],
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
  readonly currencies = BILLING_CURRENCIES;
  readonly verticals: readonly PlanVertical[] = PLAN_VERTICAL_CATALOG;

  // "+ New plan"
  readonly newOpen = signal(false);
  readonly newSubmitted = signal(false);
  readonly newError = signal<string | null>(null);
  newCode = '';
  newName = '';
  newDescription = '';
  newCurrency = BILLING_CURRENCIES[0].code;
  newVertical: PlanVerticalCode = FLEET_TRACKING_VERTICAL;
  // Only consulted when newVertical === 'ENTERPRISE'. Starts empty — the Super Admin ticks the sub-verticals.
  newIncludedVerticals: PlanVerticalCode[] = [];
  codeManuallyEdited = false;

  /** Non-Enterprise verticals offered as composable children when newVertical === 'ENTERPRISE'. */
  readonly composableVerticals: readonly PlanVertical[] = PLAN_VERTICAL_CATALOG.filter(
    v => v.code !== ENTERPRISE_VERTICAL
  );

  /** The verticals the New Plan draft currently resolves to (self for non-Enterprise, selected list for Enterprise). */
  private resolvedIncludedVerticals(): readonly PlanVerticalCode[] {
    return this.newVertical === ENTERPRISE_VERTICAL
      ? this.newIncludedVerticals
      : [this.newVertical];
  }

  /** Preview: modules a fresh draft for the chosen vertical ships with. */
  get previewIncludedModules(): readonly string[] {
    return resolveIncludedModules(this.newVertical, this.newIncludedVerticals);
  }

  /** Preview: paid add-on modules offered on the chosen vertical. */
  get previewAddOnModules(): readonly string[] {
    return resolveAddOnModules(this.newVertical, this.newIncludedVerticals);
  }

  /** Short human description of the chosen vertical (for the New Plan modal). */
  get selectedVerticalDescription(): string {
    const v = findVertical(this.newVertical);
    return v?.description ?? '';
  }

  isIncludedVertical(code: PlanVerticalCode): boolean {
    return this.newIncludedVerticals.includes(code);
  }

  toggleIncludedVertical(code: PlanVerticalCode, checked: boolean): void {
    if (checked && !this.newIncludedVerticals.includes(code)) {
      this.newIncludedVerticals = [...this.newIncludedVerticals, code];
    } else if (!checked) {
      this.newIncludedVerticals = this.newIncludedVerticals.filter(c => c !== code);
    }
    this.newError.set(null);
  }

  onVerticalChange(code: PlanVerticalCode): void {
    this.newVertical = code;
    // Reset Enterprise sub-selection when switching away.
    if (code !== ENTERPRISE_VERTICAL) {
      this.newIncludedVerticals = [];
    }
    this.newError.set(null);
  }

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
    this.api.getCatalog().pipe(
      timeout(REQUEST_TIMEOUT_MS),
      finalize(() => this.loading.set(false)),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: catalog => { this.catalog.set(catalog); },
      error: err => { this.error.set(subscriptionErrorMessage(err, 'The plan catalog could not be loaded.')); }
    });
  }

  currencyOptionLabel(c: { code: string; name: string }): string {
    return `${currencyLabel(c.code)} — ${c.name}`;
  }

  /** "Rs. 17,000 / year" for a plan with its own yearly price (SG-47), else the monthly price. */
  price(v: PlanVersion): string {
    const per = v.pricingModel === 'PerUnit' ? ' / vehicle' : '';
    if (v.offerYearly && (v.priceYearly ?? 0) > 0) return `${formatMoney(v.priceYearly, v.currencyCode)}${per} / year`;
    return `${formatMoney(v.unitPriceMonthly, v.currencyCode)}${per} / month`;
  }

  priceNote(v: PlanVersion): string {
    const parts = [`min. ${v.minUnits} vehicle${v.minUnits === 1 ? '' : 's'}`];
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
    this.api.createDraft(card.planCode).pipe(
      timeout(REQUEST_TIMEOUT_MS),
      finalize(() => this.working.set(false)),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: id => { void this.router.navigate(['/platform/plans/versions', id]); },
      error: err => { this.toast.error(subscriptionErrorMessage(err, 'A draft could not be started.')); }
    });
  }

  archive(card: PlanCard): void {
    if (!confirm(`Archive ${card.planName}? It can no longer be assigned; companies on it keep it.`)) return;
    this.working.set(true);
    this.api.archivePlan(card.planCode).pipe(
      timeout(REQUEST_TIMEOUT_MS),
      finalize(() => this.working.set(false)),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: () => { this.toast.success(`${card.planName} archived.`); this.load(); },
      error: err => { this.toast.error(subscriptionErrorMessage(err, 'The plan could not be archived.')); }
    });
  }

  /** Brings an archived plan back; its last published version becomes assignable again. */
  restore(card: PlanCard): void {
    this.working.set(true);
    this.api.restorePlan(card.planCode).pipe(
      timeout(REQUEST_TIMEOUT_MS),
      finalize(() => this.working.set(false)),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: () => { this.toast.success(`${card.planName} restored. It can be assigned again.`); this.load(); },
      error: err => { this.toast.error(subscriptionErrorMessage(err, 'The plan could not be restored.')); }
    });
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.newOpen() && !this.working()) {
      this.newOpen.set(false);
    }
  }

  openNew(): void {
    this.newCode = '';
    this.newName = '';
    this.newDescription = '';
    this.newCurrency = this.livePlans().find(p => p.current)?.current?.currencyCode ?? BILLING_CURRENCIES[0].code;
    this.newVertical = FLEET_TRACKING_VERTICAL;
    this.newIncludedVerticals = [];
    this.codeManuallyEdited = false;
    this.newSubmitted.set(false);
    this.newError.set(null);
    this.newOpen.set(true);
  }

  closeNew(): void {
    if (this.working()) return;
    this.newOpen.set(false);
  }

  onBackdropMouseDown(ev: MouseEvent): void {
    if (ev.target === ev.currentTarget) this.closeNew();
  }

  onNameChange(value: string): void {
    this.newName = value;
    this.newError.set(null);
    if (!this.codeManuallyEdited) {
      this.newCode = this.deriveCodeFromName(value);
    }
  }

  onCodeChange(value: string): void {
    this.codeManuallyEdited = value.trim().length > 0;
    this.newCode = value.toUpperCase().replace(/[^A-Z0-9_]/g, '_');
    this.newError.set(null);
  }

  private deriveCodeFromName(name: string): string {
    const cleaned = name
      .trim()
      .toUpperCase()
      .replace(/[^A-Z0-9]+/g, '_')
      .replace(/^[^A-Z]+/, '')
      .replace(/_+/g, '_')
      .replace(/_$/, '')
      .slice(0, 30);
    return cleaned;
  }

  private normalizedCode(): string {
    return this.newCode
      .trim()
      .toUpperCase()
      .replace(/[^A-Z0-9_]/g, '_')
      .replace(/_+/g, '_')
      .replace(/^_+|_+$/g, '');
  }

  get codeValidationMessage(): string | null {
    const code = this.normalizedCode();
    if (!code) return 'Plan code is required.';
    if (!/^[A-Z][A-Z0-9_]{1,29}$/.test(code)) {
      return 'Code must be 2–30 characters (letters, numbers or underscores) starting with a letter.';
    }
    const existing = (this.catalog()?.plans ?? []).some(p => p.planCode.toUpperCase() === code);
    if (existing) return `A plan with code ${code} already exists.`;
    return null;
  }

  get nameValidationMessage(): string | null {
    return this.newName.trim() ? null : 'Plan name is required.';
  }

  get currencyValidationMessage(): string | null {
    const c = this.newCurrency.trim().toUpperCase();
    return /^[A-Z]{3}$/.test(c) ? null : 'Select a billing currency.';
  }

  get descriptionValidationMessage(): string | null {
    return this.newDescription.trim() ? null : 'Plan description is required.';
  }

  get verticalValidationMessage(): string | null {
    if (this.newVertical === ENTERPRISE_VERTICAL && this.newIncludedVerticals.length === 0) {
      return 'Pick at least one included vertical for the Enterprise plan.';
    }
    return null;
  }

  createPlan(): void {
    if (this.working()) return;
    this.newSubmitted.set(true);
    const codeErr = this.codeValidationMessage;
    const nameErr = this.nameValidationMessage;
    const currErr = this.currencyValidationMessage;
    const descErr = this.descriptionValidationMessage;
    const vertErr = this.verticalValidationMessage;

    if (codeErr || nameErr || currErr || descErr || vertErr) {
      this.newError.set([nameErr, codeErr, currErr, descErr, vertErr].filter(Boolean).join(' '));
      return;
    }

    const code = this.normalizedCode();
    const currency = this.newCurrency.trim().toUpperCase();
    const verticalCode = this.newVertical;
    const includedVerticals = this.resolvedIncludedVerticals();
    const resolvedIncluded = resolveIncludedModules(verticalCode, includedVerticals);
    const resolvedAddOns = resolveAddOnModules(verticalCode, includedVerticals);
    // Guard against a draft created before the catalog finished loading — only tick a module
    // the live backend catalog knows about. Fallback to the resolved list when the catalog is empty
    // (first-load race, or a fresh test tenant with no modules seeded yet).
    const assignable = new Set((this.catalog()?.moduleOptions ?? []).map(m => m.code.toUpperCase()));
    const filterValid = (codes: readonly string[]): string[] =>
      assignable.size > 0 ? [...codes].filter(c => assignable.has(c.toUpperCase())) : [...codes];

    const template = this.livePlans().find(p => p.current)?.current;
    const includedModules = filterValid(resolvedIncluded);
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
      // planGroup stays the legacy free-text label; backend (B.4) will prefer `verticalCode` and
      // keep `planGroup` as a derived display field for pre-B.4 clients.
      planGroup: verticalCode,
      allowSelfUpgrade: false,
      allowSelfDowngrade: false,
      changeNotes: null,
      modules: includedModules.length ? includedModules : ['DASHBOARD'],
      addOnModules: filterValid(resolvedAddOns),
      limits: [],
      // MULTI_VERTICAL_BACKEND_PENDING(B.4): backend will persist these columns;
      // today's API ignores unknown fields so this is safe to send.
      verticalCode,
      includedVerticals: verticalCode === ENTERPRISE_VERTICAL ? [...includedVerticals] : null
    };

    this.working.set(true);
    this.newError.set(null);
    this.api.createPlan(code, this.newName.trim(), this.newDescription.trim(), draft)
      .pipe(
        timeout(REQUEST_TIMEOUT_MS),
        finalize(() => this.working.set(false)),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: id => {
          this.newOpen.set(false);
          this.toast.success('Plan draft created. Configure pricing and publish when ready.');
          void this.router.navigate(['/platform/plans/versions', id]);
        },
        error: err => {
          const msg = subscriptionErrorMessage(err, 'The plan could not be created.');
          this.newError.set(msg);
          this.toast.error(msg);
        }
      });
  }
}
