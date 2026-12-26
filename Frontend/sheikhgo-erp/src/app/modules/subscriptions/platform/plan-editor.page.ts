import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { switchMap } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import {
  PlanLimit, PlanModuleOption, PlanVersion, PlanVersionDraft, PlanVersionEditor, PublishApplyMode,
  SUBSCRIPTION_PERMISSIONS
} from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { formatMoney, formatNumber, subscriptionErrorMessage } from '../../../core/subscription/subscription.util';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { CurrencyTextPipe } from '../../../shared/pipes/money.pipes';
import { TenantDatePipe } from '../../../shared/pipes/tenant-date.pipe';

type ModuleState = 'Included' | 'AddOn' | 'None';

/** What an add-on module costs next to this plan, as typed; an empty price per month = not for sale. */
interface AddOnPriceForm { monthly: number | null; yearly: number | null; dummy: boolean; }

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

/** An amount was typed: 0 is a price (free next to this plan), an empty box is not. */
function isPrice(value: number | null | undefined): boolean {
  return value !== null && value !== undefined && (value as unknown) !== '' && Number(value) >= 0;
}

/** S3 — one long form for a plan version. A published version is read-only; changes go into a draft. */
@Component({
  selector: 'app-plan-editor-page',
  standalone: true,
  imports: [FormsModule, RouterLink, CurrencyTextPipe, TenantDatePipe],
  templateUrl: './plan-editor.page.html',
  styles: [`
    .layout { display: grid; grid-template-columns: 168px minmax(0, 1fr) 280px; gap: 16px; align-items: start; }
    .rail, .side { position: sticky; top: 8px; }
    .rail a { display: block; padding: 6px 10px; border-radius: 6px; color: #64748b; text-decoration: none; font-weight: 500; cursor: pointer; }
    .rail a:hover { background: #f1f5f9; color: #0f172a; }
    .form > section { margin-bottom: 12px; scroll-margin-top: 12px; }
    .num { width: 96px; }
    .rules { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
    .chip-x { background: none; border: 0; cursor: pointer; color: inherit; padding: 0 0 0 4px; font: inherit; }
    .modgrid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 6px 16px; }
    .modrow { display: flex; align-items: center; justify-content: space-between; gap: 8px; min-width: 0; }
    .modrow span { min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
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
  private readonly toast = inject(UiToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly sections = SECTIONS;
  readonly cycles = CYCLES;

  readonly editor = signal<PlanVersionEditor | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly dirty = signal(false);

  /** The editable copy; `editor().version` stays as loaded. */
  form!: PlanVersionDraft;
  limits: PlanLimit[] = [];
  moduleState: Record<string, ModuleState> = {};
  addOnPrice: Record<string, AddOnPriceForm> = {};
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

  ngOnInit(): void {
    this.route.paramMap.pipe(
      switchMap(params => {
        this.loading.set(true);
        this.error.set(null);
        return this.api.getPlanVersion(Number(params.get('id')));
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

  private apply(editor: PlanVersionEditor): void {
    const v = editor.version;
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
      priceIsPlaceholder: v.priceIsPlaceholder ?? false,
      limits: []
    };
    this.limits = LIMIT_ROWS.map(row => {
      const saved = v.limits.find(l => l.key === row.key);
      return { key: row.key, label: row.label, value: saved?.value ?? null, isHard: saved?.isHard ?? row.isHard, note: saved?.note ?? row.note };
    });
    this.moduleState = {};
    this.addOnPrice = {};
    for (const option of editor.moduleOptions) {
      const price = v.addOnPrices?.find(p => p.moduleCode === option.code);
      this.addOnPrice[option.code] = {
        monthly: price?.priceMonthly ?? null, yearly: price?.priceYearly ?? null, dummy: price?.priceIsPlaceholder ?? false
      };
      this.moduleState[option.code] = v.modules.includes(option.code) ? 'Included' : v.addOnModules.includes(option.code) ? 'AddOn' : 'None';
    }
    this.editor.set(editor);
    this.loading.set(false);
    this.dirty.set(false);
  }

  touch(): void {
    this.dirty.set(true);
    this.publishError.set(null);
  }

  scrollTo(id: string): void {
    document.getElementById(`sgs-plan-${id}`)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  /** The modules set to "Add-on", whose price per company is asked for. */
  get addOnOptions(): PlanModuleOption[] {
    return (this.editor()?.moduleOptions ?? []).filter(o => this.moduleState[o.code] === 'AddOn');
  }

  /** The plan licenses GPS: its vehicles and devices are the units of the subscription. */
  get includesGps(): boolean {
    return this.moduleState['GPS'] === 'Included';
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

  private draft(): PlanVersionDraft {
    const modules = Object.entries(this.moduleState).filter(([, s]) => s === 'Included').map(([code]) => code);
    const addOns = Object.entries(this.moduleState).filter(([, s]) => s === 'AddOn').map(([code]) => code);
    return {
      ...this.form,
      currencyCode: this.form.currencyCode.trim().toUpperCase(),
      priceYearly: this.hasYearlyPrice ? Number(this.form.priceYearly) : null,
      changeNotes: this.form.changeNotes?.trim() || null,
      modules,
      addOnModules: addOns,
      addOnPrices: addOns.filter(code => isPrice(this.addOnPrice[code]?.monthly)).map(code => {
        const price = this.addOnPrice[code];
        return {
          moduleCode: code,
          priceMonthly: Number(price.monthly),
          priceYearly: Number(price.yearly) > 0 ? Number(price.yearly) : null,
          priceIsPlaceholder: price.dummy
        };
      }),
      limits: this.limits.map(l => ({
        key: l.key, label: l.label,
        value: l.value === null || l.value === undefined || (l.value as unknown) === '' ? null : Number(l.value),
        isHard: l.isHard, note: l.note?.trim() || null
      }))
    };
  }

  save(then?: () => void): void {
    const v = this.version();
    if (!v || !this.editable()) return;
    this.saving.set(true);
    this.publishError.set(null);
    this.api.saveDraft(v.id, this.draft()).pipe(
      switchMap(() => this.api.getPlanVersion(v.id)),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: editor => {
        this.apply(editor);
        if (then) { then(); return; }
        this.saving.set(false);
        this.toast.success('Draft saved.');
      },
      error: err => {
        this.saving.set(false);
        this.publishError.set(subscriptionErrorMessage(err, 'The draft could not be saved.'));
      }
    });
  }

  publish(): void {
    const v = this.version();
    if (!v) return;
    if (!this.publishReason.trim()) { this.publishError.set('Say why this version is being published.'); return; }
    // Publish what is on screen: save first, then publish the saved draft.
    this.save(() => {
      this.api.publish(v.id, this.applyMode, this.publishReason.trim()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: message => {
          this.saving.set(false);
          this.toast.success(typeof message === 'string' && message ? message : `${v.planName} v${v.version} published.`);
          void this.router.navigate(['/platform/plans']);
        },
        error: err => {
          this.saving.set(false);
          this.publishError.set(subscriptionErrorMessage(err, 'The version could not be published.'));
        }
      });
    });
  }

  deleteDraft(): void {
    const v = this.version();
    if (!v || !confirm(`Delete draft v${v.version} of ${v.planName}? The published version is not affected.`)) return;
    this.saving.set(true);
    this.api.deleteDraft(v.id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => { this.toast.success('Draft deleted.'); void this.router.navigate(['/platform/plans']); },
      error: err => { this.saving.set(false); this.publishError.set(subscriptionErrorMessage(err, 'The draft could not be deleted.')); }
    });
  }
}
