import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize, switchMap, timeout } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import { EntitlementStore } from '../../../core/subscription/entitlement.store';
import {
  BILLING_CURRENCIES, PLAN_GROUPS, PlanLimit, PlanModuleOption, PlanVersion, PlanVersionDraft, PlanVersionEditor,
  PublishApplyMode, SUBSCRIPTION_PERMISSIONS
} from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { formatMoney, formatNumber, subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { currencyLabel } from '../../../core/utils/currency-label';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TenantDatePipe } from '../../../shared/pipes/tenant-date.pipe';
// MULTI_VERTICAL_BACKEND_PENDING(B.3/B.4): the editor reads `verticalCode` / `includedVerticals`
// from the loaded draft when present, warns on cross-vertical ticks, and sends them back verbatim on save.
import {
  classifyModule,
  ENTERPRISE_VERTICAL,
  findVertical,
  PlanVerticalCode
} from '../../../core/subscription/plan-vertical-catalog';

type ModuleState = 'Included' | 'AddOn' | 'None';
type ModuleFilter = 'All' | ModuleState;

/** The module group every plan carries in full: shown locked as "Always included" and always saved as Included. */
export const CORE_MODULE_GROUP = 'Core';

/** One line under each module name. Same wording as the module registry (ModuleRegistrySeed), kept short. */
export const MODULE_DESCRIPTIONS: Record<string, string> = {
  DASHBOARD: 'Operational home dashboards',
  GPS: 'Live tracking and GPS history',
  ACCESS: 'Users, roles and allowance rules',
  FLEET: 'Vehicles, drivers, fuel and maintenance',
  RENTAL: 'Vehicle hire and rentals',
  TRAVEL: 'Roads and route catalog',
  BOOKINGS: 'Booking and trip workflows',
  TRAVEL_AGENCY: 'Travel agency, visa and Umrah work',
  CARGO_CLEARANCE: 'Cargo and customs clearance',
  HR: 'Staff and human resources',
  AI: 'Operations chat and tools',
  CRM: 'Customer records',
  ANALYTICS: 'Analytics, reports and audit logs',
  FINANCE: 'Payments and financial operations'
};

const MODULE_STATE_LABEL: Record<ModuleState, string> = { Included: 'Included', AddOn: 'Add-on', None: 'Off' };

const MODULE_FILTERS: { key: ModuleFilter; label: string }[] = [
  { key: 'All', label: 'All' },
  { key: 'Included', label: 'Included' },
  { key: 'AddOn', label: 'Add-on' },
  { key: 'None', label: 'Off' }
];

/** A server change line about modules ("Added: Fleet"); the live module list replaces these. */
const MODULE_CHANGE_LINE = /^(Added|Removed): /;

interface CycleRow { key: 'Monthly' | 'Quarterly' | 'Yearly'; label: string; months: number; }

/**
 * The yearly price offered in an empty "Price per year" box of a PKR draft (SG-47: Pakistan is sold at
 * Rs. 17,000 a year). Only a starting value for the form: nothing is saved until staff save the draft,
 * and they can change it (e.g. to 16,500) before publishing.
 */
export const SUGGESTED_YEARLY_PRICE_PKR = 17_000;

const CYCLES: CycleRow[] = [
  { key: 'Monthly', label: 'Monthly', months: 1 },
  { key: 'Quarterly', label: 'Quarterly', months: 3 },
  { key: 'Yearly', label: 'Yearly (prepaid)', months: 12 }
];

/** The limits every plan can set; vehicles and GPS devices follow the subscription's licensed units. */
const LIMIT_ROWS: { key: string; label: string; isHard: boolean; note: string }[] = [
  { key: 'USERS', label: 'Users', isHard: true, note: 'platform staff not counted' },
  { key: 'DRIVERS', label: 'Drivers', isHard: true, note: 'driver app logins' },
  { key: 'BRANCHES', label: 'Branches', isHard: true, note: '' },
  { key: 'HISTORY_DAYS', label: 'History visible (days)', isHard: false, note: 'older data hidden, not deleted' },
  { key: 'STORAGE_GB', label: 'Storage (GB)', isHard: false, note: 'warn at 90%' },
  { key: 'AI_CREDITS', label: 'AI credits / month', isHard: true, note: 'resets on period start' }
];

const SECTIONS = [
  { id: 'general', label: 'General' },
  { id: 'pricing', label: 'Pricing' },
  { id: 'modules', label: 'Modules & features' },
  { id: 'limits', label: 'Limits' },
  { id: 'lifecycle', label: 'Lifecycle rules' },
  { id: 'versions', label: 'Versions' }
];

/** S3 — one long form for a plan version. A published version is read-only; changes go into a draft. */
@Component({
  selector: 'app-plan-editor-page',
  standalone: true,
  imports: [FormsModule, RouterLink, TenantDatePipe],
  templateUrl: './plan-editor.page.html',
  styles: [`
    .layout { display: grid; grid-template-columns: 168px minmax(0, 1fr) 280px; gap: 16px; align-items: start; }
    .rail, .side { position: sticky; top: 8px; max-height: calc(100dvh - var(--stb-topbar-h, 72px) - 24px); overflow-y: auto; }
    .rail a { display: block; padding: 6px 10px; border-radius: 6px; color: #64748b; text-decoration: none; font-weight: 500; cursor: pointer; }
    .rail a:hover { background: #f1f5f9; color: #0f172a; }
    .form > section { margin-bottom: 12px; scroll-margin-top: 12px; }
    .num { width: 96px; }
    .rules { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
    .chip-x { background: none; border: 0; cursor: pointer; color: inherit; padding: 0 0 0 4px; font: inherit; }
    .form > fieldset > section { margin-bottom: 12px; scroll-margin-top: 12px; }
    .mod-head { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: flex-start; gap: 12px; }
    .mod-sub { font-size: 12px; line-height: 16px; color: #475569; margin: 2px 0 0; }
    .mod-stats { display: flex; gap: 16px; font-size: 12px; color: #475569; }
    .mod-stats strong { font-size: 18px; line-height: 22px; margin-right: 4px; }
    .mod-bar { display: flex; gap: 2px; height: 6px; margin: 14px 0 16px; border-radius: 999px; overflow: hidden; background: #e2e8f0; }
    .mod-bar > div { min-width: 0; }
    .mod-tools { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; margin-bottom: 8px; }
    .mod-search { flex: 1 1 200px; height: 36px; box-sizing: border-box; padding: 0 12px; border: 1px solid #cbd5e1; border-radius: 8px; font: inherit; color: #0f172a; background: #fff; }
    .mod-search:focus-visible { outline: 2px solid #0f766e; outline-offset: 1px; }
    .mod-chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .mod-chip { height: 32px; padding: 0 12px; border-radius: 999px; border: 1px solid #cbd5e1; background: #fff; color: #334155; font: inherit; font-size: 12px; font-weight: 600; cursor: pointer; }
    .mod-chip.on { background: #0f172a; border-color: #0f172a; color: #fff; }
    .mod-legend { font-size: 12px; line-height: 16px; color: #475569; margin-bottom: 4px; }
    .mod-legend b { color: #0f172a; }
    .mod-empty { padding: 32px 0; text-align: center; color: #475569; }
    .mod-group { margin-top: 18px; }
    .mod-group-head { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; padding-bottom: 8px; border-bottom: 1px solid #e2e8f0; }
    .mod-group-head h3 { margin: 0; font-size: 11px; letter-spacing: 0.06em; text-transform: uppercase; font-weight: 700; color: #334155; }
    .mod-group-count { font-size: 12px; color: #475569; }
    .mod-group-actions { margin-left: auto; display: flex; gap: 14px; }
    .mod-group-actions button { border: 0; background: none; padding: 4px 0; font: inherit; font-size: 12px; font-weight: 600; cursor: pointer; color: #0f766e; }
    .mod-group-actions button.off { color: #475569; }
    .mod-group-actions button:hover { text-decoration: underline; }
    .mod-locked-note { margin-left: auto; font-size: 12px; color: #475569; }
    .modgrid { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(100%, 340px), 1fr)); column-gap: 24px; }
    .modrow { display: flex; align-items: center; gap: 10px; padding: 10px 0; border-bottom: 1px solid #f1f5f9; min-width: 0; }
    .mod-dot { flex: none; width: 8px; height: 8px; border-radius: 50%; background: #cbd5e1; }
    .mod-dot.Included { background: #0f766e; }
    .mod-dot.AddOn { background: #d97706; }
    .mod-text { flex: 1 1 auto; min-width: 0; }
    .mod-name { font-weight: 600; color: #0f172a; overflow-wrap: anywhere; }
    .mod-name.None { color: #475569; }
    .mod-desc { font-size: 12px; line-height: 16px; color: #475569; }
    .mod-lock { flex: none; display: inline-flex; align-items: center; gap: 6px; height: 28px; padding: 0 10px; border-radius: 999px; background: #f0fdfa; color: #115e59; font-size: 12px; font-weight: 600; }
    .seg { flex: none; display: flex; gap: 2px; padding: 2px; border-radius: 8px; background: #f1f5f9; }
    .seg button { height: 30px; padding: 0 10px; border: 0; border-radius: 6px; background: transparent; color: #475569; font: inherit; font-size: 12px; font-weight: 600; cursor: pointer; }
    .seg button:hover:not(:disabled):not(.on) { background: #e2e8f0; color: #0f172a; }
    .seg button:disabled { cursor: default; }
    .seg button.on.Included { background: #0f766e; color: #fff; }
    .seg button.on.AddOn { background: #b45309; color: #fff; }
    .seg button.on.None { background: #475569; color: #fff; }
    .seg button:focus-visible, .mod-chip:focus-visible, .mod-group-actions button:focus-visible { outline: 2px solid #0f766e; outline-offset: 1px; }
    .mod-changes { display: grid; gap: 8px; margin-top: 4px; }
    .mod-changes .from { color: #475569; }
    .mod-changes .to { color: #0f172a; font-weight: 600; }
    @media (max-width: 1100px) {
      .layout { grid-template-columns: minmax(0, 1fr); }
      .rail { display: none; }
      .side { position: static; }
      .rules { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    }
    @media (max-width: 640px) { .modgrid { grid-template-columns: minmax(0, 1fr); } }
  `]
})
export class PlanEditorPage implements OnInit {
  private readonly api = inject(SubscriptionApiService);
  private readonly auth = inject(AuthService);
  private readonly entitlements = inject(EntitlementStore);
  private readonly toast = inject(UiToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly sections = SECTIONS;
  readonly cycles = CYCLES;
  readonly moduleFilters = MODULE_FILTERS;
  readonly moduleStateLabel = MODULE_STATE_LABEL;
  readonly moduleStates: ModuleState[] = ['Included', 'AddOn', 'None'];
  readonly currencies = BILLING_CURRENCIES;
  readonly planGroups = PLAN_GROUPS;

  readonly editor = signal<PlanVersionEditor | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly dirty = signal(false);

  /** The editable copy; `editor().version` stays as loaded. */
  form!: PlanVersionDraft;
  planName = '';
  planDescription = '';
  limits: PlanLimit[] = [];
  moduleState: Record<string, ModuleState> = {};
  /** Bumped on every module change so the computed module views below re-read `moduleState`. */
  private readonly moduleTick = signal(0);
  readonly moduleQuery = signal('');
  readonly moduleFilter = signal<ModuleFilter>('All');
  /** The published version's modules, to list module changes live; null while unknown or for a first version. */
  readonly publishedModules = signal<{ version: number; modules: string[]; addOnModules: string[] } | null>(null);
  newReminder: number | null = null;

  applyMode: PublishApplyMode = 'NextRenewal';
  publishReason = '';
  readonly publishError = signal<string | null>(null);

  private readonly canManage = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.plansManage);
  readonly canMoveTenants = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.changePlan);

  readonly version = computed<PlanVersion | null>(() => this.editor()?.version ?? null);
  readonly editable = computed(() => this.canManage && this.version()?.status === 'Draft');
  readonly moduleGroups = computed(() => {
    const groups = new Map<string, PlanModuleOption[]>();
    for (const option of this.editor()?.moduleOptions ?? []) {
      groups.set(option.group, [...(groups.get(option.group) ?? []), option]);
    }
    return [...groups].map(([group, options]) => ({ group, options }));
  });

  /** How many modules are Included, Add-on and Off right now. */
  readonly moduleCounts = computed(() => {
    this.moduleTick();
    const counts: Record<ModuleState, number> = { Included: 0, AddOn: 0, None: 0 };
    for (const option of this.editor()?.moduleOptions ?? []) counts[this.moduleState[option.code] ?? 'None']++;
    return counts;
  });

  /** The groups and rows on screen after the search box and the Included / Add-on / Off filter. */
  readonly moduleView = computed(() => {
    this.moduleTick();
    const query = this.moduleQuery().trim().toLowerCase();
    const filter = this.moduleFilter();
    return this.moduleGroups()
      .map(({ group, options }) => {
        const locked = group === CORE_MODULE_GROUP;
        const rows = options
          .filter(o => filter === 'All' || this.moduleState[o.code] === filter)
          .filter(o => !query || o.name.toLowerCase().includes(query) || o.code.toLowerCase().includes(query)
            || (MODULE_DESCRIPTIONS[o.code] ?? '').toLowerCase().includes(query))
          .map(o => ({ code: o.code, name: o.name, description: MODULE_DESCRIPTIONS[o.code] ?? '', state: this.moduleState[o.code] ?? 'None' }));
        const included = options.filter(o => this.moduleState[o.code] === 'Included').length;
        return { group, locked, rows, total: options.length, included };
      })
      .filter(g => g.rows.length > 0);
  });

  /** Modules whose state differs from the published version, worked out as staff click. */
  readonly moduleChanges = computed(() => {
    this.moduleTick();
    const published = this.publishedModules();
    if (!published) return [];
    const was = (code: string): ModuleState =>
      published.modules.some(m => m.toUpperCase() === code.toUpperCase()) ? 'Included'
        : published.addOnModules.some(m => m.toUpperCase() === code.toUpperCase()) ? 'AddOn' : 'None';
    return (this.editor()?.moduleOptions ?? [])
      .map(o => ({ name: o.name, from: was(o.code), to: this.moduleState[o.code] ?? 'None' }))
      .filter(c => c.from !== c.to)
      .map(c => ({ name: c.name, from: MODULE_STATE_LABEL[c.from], to: MODULE_STATE_LABEL[c.to] }));
  });

  /** The server's change lines, less the module lines when the live module list above shows them. */
  readonly otherChanges = computed(() => {
    const changes = this.editor()?.publish.changes ?? [];
    return this.publishedModules() ? changes.filter(c => !MODULE_CHANGE_LINE.test(c)) : changes;
  });

  ngOnInit(): void {
    this.route.paramMap.pipe(
      switchMap(params => {
        this.loading.set(true);
        this.error.set(null);
        const id = Number(params.get('id'));
        return this.api.getPlanVersion(id).pipe(timeout(25_000));
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: editor => this.apply(editor),
      error: err => {
        this.loading.set(false);
        this.error.set(subscriptionErrorMessage(err, 'The plan version could not be loaded.'));
      }
    });
  }

  currencyOptions(): readonly { code: string; name: string }[] {
    const current = (this.form?.currencyCode || '').trim().toUpperCase();
    if (!current || this.currencies.some(c => c.code === current)) return this.currencies;
    return [{ code: current, name: current }, ...this.currencies];
  }

  currencyOptionLabel(c: { code: string; name: string }): string {
    return `${currencyLabel(c.code)} — ${c.name}`;
  }

  planGroupOptions(): readonly { code: string; label: string }[] {
    const current = (this.form?.planGroup || '').trim();
    if (!current || this.planGroups.some(g => g.code.toLowerCase() === current.toLowerCase())) return this.planGroups;
    return [{ code: current, label: current }, ...this.planGroups];
  }

  private apply(editor: PlanVersionEditor): void {
    const v = editor.version;
    this.planName = v.planName ?? '';
    this.planDescription = v.planDescription ?? '';
    this.applyMode = editor.publish.tenantsOnPublished > 0 && this.canMoveTenants ? 'NextRenewal' : 'NewOnly';
    this.form = {
      pricingModel: v.pricingModel,
      currencyCode: v.currencyCode,
      unitPriceMonthly: v.unitPriceMonthly,
      priceYearly: v.priceYearly ?? (
        v.status === 'Draft' && v.offerYearly && (v.currencyCode || '').toUpperCase() === 'PKR' ? SUGGESTED_YEARLY_PRICE_PKR : null),
      quarterlyDiscountPct: v.quarterlyDiscountPct,
      yearlyDiscountPct: v.yearlyDiscountPct,
      offerMonthly: v.offerMonthly,
      offerQuarterly: v.offerQuarterly,
      offerYearly: v.offerYearly,
      minUnits: v.minUnits,
      setupFee: v.setupFee,
      trialDays: v.trialDays,
      invoiceLeadDays: v.invoiceLeadDays,
      paymentTermsDays: v.paymentTermsDays,
      graceDays: v.graceDays,
      restrictDays: v.restrictDays,
      suspendedIngestDays: v.suspendedIngestDays,
      retentionDays: v.retentionDays,
      reminderDays: [...v.reminderDays].sort((a, b) => a - b),
      planGroup: v.planGroup,
      allowSelfUpgrade: v.allowSelfUpgrade,
      allowSelfDowngrade: v.allowSelfDowngrade,
      changeNotes: v.changeNotes ?? '',
      modules: [...v.modules],
      addOnModules: [...v.addOnModules],
      limits: [],
      // MULTI_VERTICAL_BACKEND_PENDING(B.4): today's API doesn't ship these; `verticalCode` falls
      // back to `planGroup` so legacy drafts still classify.
      verticalCode: (v as PlanVersion & { verticalCode?: string | null }).verticalCode ?? null,
      includedVerticals: (v as PlanVersion & { includedVerticals?: readonly string[] | null }).includedVerticals ?? null
    };
    this.limits = LIMIT_ROWS.map(row => {
      const saved = v.limits.find(l => l.key === row.key);
      return { key: row.key, label: row.label, value: saved?.value ?? null, isHard: saved?.isHard ?? row.isHard, note: saved?.note ?? row.note };
    });
    this.moduleState = {};
    for (const option of editor.moduleOptions) {
      this.moduleState[option.code] = option.group === CORE_MODULE_GROUP || v.modules.includes(option.code)
        ? 'Included' : v.addOnModules.includes(option.code) ? 'AddOn' : 'None';
    }
    this.moduleTick.update(n => n + 1);
    this.editor.set(editor);
    this.loading.set(false);
    this.dirty.set(false);
    this.loadPublishedModules(v, editor.publish.publishedVersion ?? null);
  }

  /** The editor answer has no module list for the published version, so read it from the catalog once. */
  private loadPublishedModules(v: PlanVersion, publishedVersion: number | null): void {
    if (v.status !== 'Draft' || !publishedVersion) { this.publishedModules.set(null); return; }
    if (this.publishedModules()?.version === publishedVersion) return;
    this.api.getCatalog().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: catalog => {
        const current = catalog.plans.find(p => p.planCode.toUpperCase() === v.planCode.toUpperCase())?.current;
        this.publishedModules.set(current && current.version === publishedVersion
          ? { version: current.version, modules: current.modules ?? [], addOnModules: current.addOnModules ?? [] }
          : null);
      },
      // Without it the panel falls back to the server's change lines after saving.
      error: () => this.publishedModules.set(null)
    });
  }

  // ── Modules ─────────────────────────────────────────────────────────────────────────────

  /**
   * The plan's own vertical, read from `form.verticalCode` (preferred; B.4 will persist it) with
   * `planGroup` as the pre-B.4 fallback. Returns null when the value does not map to a known vertical —
   * in that case we skip the cross-vertical warning rather than guess.
   */
  private ownVertical(): PlanVerticalCode | null {
    const candidate = (this.form?.verticalCode || this.form?.planGroup || '').trim().toUpperCase();
    return candidate && findVertical(candidate) ? (candidate as PlanVerticalCode) : null;
  }

  /** Enterprise plan's composed verticals (B.4 persists it; empty list before then). */
  private ownIncludedVerticals(): readonly PlanVerticalCode[] {
    return this.form?.includedVerticals?.filter(c => !!findVertical(c)) as PlanVerticalCode[] ?? [];
  }

  /**
   * Ticking a module that `classifyModule` says belongs to another vertical is unusual — a Cargo plan
   * ticking RENTAL, say — so surface it. Enterprise plans still get the warning when the module's
   * vertical is not in `includedVerticals`; a backend validator (D) is what actually blocks publish.
   */
  private confirmCrossVertical(code: string): boolean {
    const own = this.ownVertical();
    if (!own) return true;
    const classification = classifyModule(code);
    if (classification.band !== 'VerticalOwned' || !classification.owningVertical) return true;
    const owner = classification.owningVertical;
    if (own === owner) return true;
    if (own === ENTERPRISE_VERTICAL && this.ownIncludedVerticals().includes(owner)) return true;
    const ownName = findVertical(own)?.displayName ?? own;
    const ownerName = findVertical(owner)?.displayName ?? owner;
    return confirm(`"${code}" belongs to the ${ownerName} vertical. This plan is a ${ownName} plan — add it anyway?`);
  }

  setModule(code: string, group: string, state: ModuleState): void {
    if (!this.editable() || group === CORE_MODULE_GROUP || this.moduleState[code] === state) return;
    if ((state === 'Included' || state === 'AddOn') && !this.confirmCrossVertical(code)) return;
    this.moduleState[code] = state;
    this.moduleTick.update(n => n + 1);
    this.touch();
  }

  setGroup(group: string, state: ModuleState): void {
    if (!this.editable() || group === CORE_MODULE_GROUP) return;
    const options = this.moduleGroups().find(g => g.group === group)?.options ?? [];
    if (options.every(o => this.moduleState[o.code] === state)) return;
    for (const option of options) this.moduleState[option.code] = state;
    this.moduleTick.update(n => n + 1);
    this.touch();
  }

  touch(): void {
    this.dirty.set(true);
    this.publishError.set(null);
  }

  scrollTo(id: string): void {
    document.getElementById(`sgs-plan-${id}`)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  // ── Pricing ─────────────────────────────────────────────────────────────────────────────

  offered(row: CycleRow): boolean {
    return row.key === 'Monthly' ? this.form.offerMonthly : row.key === 'Quarterly' ? this.form.offerQuarterly : this.form.offerYearly;
  }

  setOffered(row: CycleRow, value: boolean): void {
    if (row.key === 'Monthly') this.form.offerMonthly = value;
    else if (row.key === 'Quarterly') this.form.offerQuarterly = value;
    else this.form.offerYearly = value;
    this.touch();
  }

  discount(row: CycleRow): number {
    return row.key === 'Monthly' ? 0 : row.key === 'Quarterly' ? this.form.quarterlyDiscountPct : this.form.yearlyDiscountPct;
  }

  setDiscount(row: CycleRow, value: number | null): void {
    const pct = Math.max(0, Math.min(90, Number(value) || 0));
    if (row.key === 'Quarterly') this.form.quarterlyDiscountPct = pct;
    else if (row.key === 'Yearly') this.form.yearlyDiscountPct = pct;
    this.touch();
  }

  /** The plan has its own price for a year: the yearly row costs exactly that, without the discount. */
  get hasYearlyPrice(): boolean {
    return (Number(this.form.priceYearly) || 0) > 0;
  }

  cyclePrice(row: CycleRow): string {
    if (row.key === 'Yearly' && this.hasYearlyPrice) return formatNumber(Number(this.form.priceYearly));
    return formatNumber(Math.round((this.form.unitPriceMonthly || 0) * row.months * (1 - this.discount(row) / 100)));
  }

  effectiveMonthly(row: CycleRow): string {
    if (row.key === 'Yearly' && this.hasYearlyPrice) {
      const monthly = Number(this.form.priceYearly) / 12;
      return formatNumber(monthly, Number.isInteger(Math.round(monthly * 100) / 100) ? 0 : 2);
    }
    return formatNumber(Math.round((this.form.unitPriceMonthly || 0) * (1 - this.discount(row) / 100)));
  }

  money(amount: number): string {
    return formatMoney(amount, this.form.currencyCode);
  }

  // ── Reminders ───────────────────────────────────────────────────────────────────────────

  addReminder(): void {
    if (this.newReminder === null || Number.isNaN(this.newReminder)) return;
    // Reminders go out before or on the due date: 0 or a negative number of days.
    const day = -Math.abs(Math.round(this.newReminder));
    if (day < -60) return;
    if (!this.form.reminderDays.includes(day)) {
      this.form.reminderDays = [...this.form.reminderDays, day].sort((a, b) => a - b);
      this.touch();
    }
    this.newReminder = null;
  }

  removeReminder(day: number): void {
    this.form.reminderDays = this.form.reminderDays.filter(d => d !== day);
    this.touch();
  }

  reminderLabel(day: number): string {
    return day === 0 ? '0' : `−${Math.abs(day)}`;
  }

  // ── Save, publish, delete ───────────────────────────────────────────────────────────────

  private clampInt(val: unknown, min: number, max: number, fallback: number): number {
    if (val === null || val === undefined || val === '') return fallback;
    const n = Math.round(Number(val));
    if (!Number.isFinite(n)) return fallback;
    return Math.max(min, Math.min(max, n));
  }

  private clampDecimal(val: unknown, min: number, max: number, fallback: number): number {
    if (val === null || val === undefined || val === '') return fallback;
    const n = Number(val);
    if (!Number.isFinite(n)) return fallback;
    return Math.max(min, Math.min(max, n));
  }

  private draft(): PlanVersionDraft {
    // Core modules are part of every plan: always saved as Included, whatever an older version held.
    for (const option of this.editor()?.moduleOptions ?? []) {
      if (option.group === CORE_MODULE_GROUP) this.moduleState[option.code] = 'Included';
    }
    const modules = Object.entries(this.moduleState).filter(([, s]) => s === 'Included').map(([code]) => code);
    const addOns = Object.entries(this.moduleState).filter(([, s]) => s === 'AddOn').map(([code]) => code);
    return {
      ...this.form,
      planName: this.planName.trim() || null,
      planDescription: this.planDescription.trim() || null,
      currencyCode: (this.form.currencyCode || BILLING_CURRENCIES[0].code).trim().toUpperCase(),
      unitPriceMonthly: this.clampDecimal(this.form.unitPriceMonthly, 0, 1_000_000_000, 0),
      priceYearly: this.hasYearlyPrice ? this.clampDecimal(this.form.priceYearly, 0, 999_999_999, 0) : null,
      quarterlyDiscountPct: this.clampDecimal(this.form.quarterlyDiscountPct, 0, 90, 0),
      yearlyDiscountPct: this.clampDecimal(this.form.yearlyDiscountPct, 0, 90, 0),
      minUnits: this.clampInt(this.form.minUnits, 1, 100_000, 1),
      setupFee: this.clampDecimal(this.form.setupFee, 0, 1_000_000_000, 0),
      trialDays: this.clampInt(this.form.trialDays, 0, 365, 0),
      invoiceLeadDays: this.clampInt(this.form.invoiceLeadDays, 0, 60, 7),
      paymentTermsDays: this.clampInt(this.form.paymentTermsDays, 0, 120, 14),
      graceDays: this.clampInt(this.form.graceDays, 0, 120, 7),
      restrictDays: this.clampInt(this.form.restrictDays, 0, 120, 7),
      suspendedIngestDays: this.clampInt(this.form.suspendedIngestDays, 0, 365, 30),
      retentionDays: this.clampInt(this.form.retentionDays, 0, 3650, 90),
      planGroup: (this.form.planGroup || 'Standard').trim() || 'Standard',
      changeNotes: this.form.changeNotes?.trim() || null,
      modules,
      addOnModules: addOns,
      limits: this.limits.map(l => ({
        key: l.key, label: l.label,
        value: l.value === null || l.value === undefined || (l.value as unknown) === '' ? null : Math.max(0, Math.round(Number(l.value) || 0)),
        isHard: l.isHard, note: l.note?.trim() || null
      }))
    };
  }

  private validateBeforeSave(): string | null {
    if (!this.planName.trim()) return 'Plan name is required.';
    if (!this.planDescription.trim()) return 'Plan description is required.';
    if (!this.form.offerMonthly && !this.form.offerQuarterly && !this.form.offerYearly) {
      return 'Offer at least one billing cycle (Monthly, Quarterly or Yearly).';
    }
    return null;
  }

  save(then?: () => void): void {
    const v = this.version();
    if (!v || !this.editable() || this.saving()) return;
    const validationError = this.validateBeforeSave();
    if (validationError) {
      this.publishError.set(validationError);
      this.toast.error(validationError);
      return;
    }
    this.saving.set(true);
    this.publishError.set(null);
    let chainingPublish = false;
    this.api.saveDraft(v.id, this.draft()).pipe(
      timeout(25_000),
      switchMap(() => this.api.getPlanVersion(v.id).pipe(timeout(25_000))),
      finalize(() => { if (!chainingPublish) this.saving.set(false); }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: editor => {
        this.apply(editor);
        if (then) {
          chainingPublish = true;
          then();
          return;
        }
        this.toast.success('Draft saved.');
      },
      error: err => {
        const msg = subscriptionErrorMessage(err, 'The draft could not be saved.');
        this.publishError.set(msg);
        this.toast.error(msg);
      }
    });
  }

  publish(): void {
    const v = this.version();
    if (!v || this.saving()) return;
    if (!this.publishReason.trim()) {
      const msg = 'Say why this version is being published.';
      this.publishError.set(msg);
      this.toast.error(msg);
      return;
    }
    // Publish what is on screen: save first, then publish the saved draft.
    this.save(() => {
      const mode: PublishApplyMode = (this.editor()?.publish.tenantsOnPublished ?? 0) > 0 && this.canMoveTenants
        ? this.applyMode
        : 'NewOnly';
      this.api.publish(v.id, mode, this.publishReason.trim()).pipe(
        timeout(25_000),
        finalize(() => this.saving.set(false)),
        takeUntilDestroyed(this.destroyRef)
      ).subscribe({
        next: message => {
          this.toast.success(typeof message === 'string' && message ? message : `${this.planName || v.planName} v${v.version} published.`);
          this.entitlements.notifyChanged();
          void this.router.navigate(['/platform/plans']);
        },
        error: err => {
          const msg = subscriptionErrorMessage(err, 'The version could not be published.');
          this.publishError.set(msg);
          this.toast.error(msg);
        }
      });
    });
  }

  deleteDraft(): void {
    const v = this.version();
    if (!v || this.saving() || !confirm(`Delete draft v${v.version} of ${v.planName}? The published version is not affected.`)) return;
    this.saving.set(true);
    this.api.deleteDraft(v.id).pipe(
      timeout(25_000),
      finalize(() => this.saving.set(false)),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: () => { this.toast.success('Draft deleted.'); void this.router.navigate(['/platform/plans']); },
      error: err => {
        const msg = subscriptionErrorMessage(err, 'The draft could not be deleted.');
        this.publishError.set(msg);
        this.toast.error(msg);
      }
    });
  }
}
