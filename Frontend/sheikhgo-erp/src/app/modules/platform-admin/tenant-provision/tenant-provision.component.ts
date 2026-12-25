import { Component, ElementRef, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, FormControl, FormGroup, ValidationErrors, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, forkJoin, of } from 'rxjs';
import { catchError, debounceTime, distinctUntilChanged, map, skip, startWith, switchMap } from 'rxjs/operators';
import { PlatformService } from '../../../core/services/platform.service';
import { LookupService } from '../../../core/services/lookup.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { PlanCatalog, PlanVersion } from '../../../core/subscription/subscription.models';
import { PlanQuote, formatMoney, formatReportingMoney, quotePlanVersion } from '../../../core/subscription/subscription.util';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import {
  ALERTS_MODULE_CODE,
  BRANCH_CURRENCIES,
  COMPANY_INTERNAL_NOTES_MAX,
  COMPANY_LEGAL_NAME_MAX,
  COMPANY_TRADE_LICENSE_MAX,
  BillingCycle,
  DEFAULT_BILLING_CYCLE,
  DEFAULT_COUNTRY,
  DEFAULT_CURRENCY,
  DEFAULT_TENANT_MODULE_CODES,
  GPS_PROVIDERS,
  INDUSTRY_TYPES,
  MODULE_ICONS,
  PLAN_DEFINITIONS,
  PREMIUM_ALERT_MODULE_CODES,
  ProvisionTenantRequest,
  STORAGE_MODELS,
  TENANT_PLAN_TIERS,
  TENANT_TYPES,
  TenantModuleDefinition,
  applyPlanDefaults,
  isAlertTypeModule,
  isValidCompanyPhone,
  subscriptionPeriodEnd,
  tenantPlanMeta,
  toIsoDate
} from '../../../core/models/platform.model';
import { blockNonOrgNameKey, orgNameListValidator, orgNameValidator } from './org-name.validator';
import { parseOptionalPositiveInt } from '../../../core/utils/integer-input.util';
import { UiSelectOption } from '../../../shared/components/ui/types/ui.types';
import { DEFAULT_TIME_ZONE } from '../../../core/constants/time-zone.constants';

type SectionKey = 'profile' | 'plan' | 'admin' | 'branding' | 'security' | 'organization' | 'billing';

/** How the first administrator gets in: a link by email to set their own password, or a password typed here. */
type AdminAccess = 'invitation' | 'password';

/**
 * What is known about the typed slug. `unknown` means the check could not be made: the form is not
 * held up for it, because creating the company checks the slug again.
 */
type SlugState = 'idle' | 'checking' | 'available' | 'taken' | 'unknown';

const SLUG_PATTERN = /^[a-z0-9-]+$/;
const SLUG_CHECK_DELAY_MS = 400;

/** Country → default currency, used until the country list has loaded and when it cannot be loaded. */
const FALLBACK_COUNTRY_CURRENCIES: Record<string, string> = {
  'United Arab Emirates': 'AED',
  'Saudi Arabia': 'SAR',
  'Pakistan': 'PKR',
  'Qatar': 'QAR',
  'Oman': 'OMR',
  'Bahrain': 'BHD',
  'Kuwait': 'KWD',
  'United States': 'USD',
  'United Kingdom': 'GBP'
};

const FALLBACK_COUNTRIES = Object.keys(FALLBACK_COUNTRY_CURRENCIES);

/** Country → default time zone, for the same countries and the same two cases. */
const FALLBACK_COUNTRY_TIMEZONES: Record<string, string> = {
  'United Arab Emirates': 'Asia/Dubai',
  'Saudi Arabia': 'Asia/Riyadh',
  'Pakistan': 'Asia/Karachi',
  'Qatar': 'Asia/Qatar',
  'Oman': 'Asia/Muscat',
  'Bahrain': 'Asia/Bahrain',
  'Kuwait': 'Asia/Kuwait',
  'United States': 'America/New_York',
  'United Kingdom': 'Europe/London'
};

const FALLBACK_TIMEZONES = [
  'Asia/Dubai',
  'Asia/Riyadh',
  'Asia/Karachi',
  'Asia/Qatar',
  'Asia/Muscat',
  'Asia/Bahrain',
  'Asia/Kuwait',
  'UTC',
  'Europe/London',
  'America/New_York'
];

@Component({
  standalone: false,
  selector: 'app-tenant-provision',
  templateUrl: './tenant-provision.component.html',
  styleUrls: ['./tenant-provision.component.scss']
})
export class TenantProvisionComponent implements OnInit {
  saving = false;
  loadingModules = true;
  lookupLoading = true;
  modules: TenantModuleDefinition[] = [];
  /** The alert types sit folded under Fleet Alerts until the operator wants to pick them one by one. */
  alertTypesOpen = false;
  hideAdminPassword = true;
  slugState: SlugState = 'idle';
  readonly internalNotesMax = COMPANY_INTERNAL_NOTES_MAX;
  /** The last slug the API reported as in use; the slug field is invalid while it still holds it. */
  private takenSlug: string | null = null;
  private readonly slugChecks = new Subject<string>();

  /** Live plan names from the catalog; `TENANT_PLAN_TIERS` is used only until the catalog loads or when it fails. */
  planTiers: string[] = [...TENANT_PLAN_TIERS];
  readonly planDefinitions = PLAN_DEFINITIONS;
  readonly tenantTypes = TENANT_TYPES;
  readonly industryTypes = INDUSTRY_TYPES;
  readonly storageModels = STORAGE_MODELS;
  readonly gpsProviders = GPS_PROVIDERS;
  readonly moduleIcons = MODULE_ICONS;
  readonly tenantPlanMeta = tenantPlanMeta;
  readonly tenantTypeOptions: UiSelectOption[] = TENANT_TYPES.map(value => ({ value, label: value }));
  readonly industryTypeOptions: UiSelectOption[] = INDUSTRY_TYPES.map(value => ({ value, label: value }));
  readonly storageModelOptions: UiSelectOption[] = STORAGE_MODELS.map(m => ({ value: m.value, label: m.label }));
  readonly gpsProviderOptions: UiSelectOption[] = [
    { value: '', label: 'None' },
    ...GPS_PROVIDERS.map(value => ({ value, label: value }))
  ];
  countries: string[] = [...FALLBACK_COUNTRIES];
  currencies: string[] = [...BRANCH_CURRENCIES];
  timezones: string[] = [...FALLBACK_TIMEZONES];
  countryOptions: UiSelectOption[] = FALLBACK_COUNTRIES.map(value => ({ value, label: value }));
  currencyOptions: UiSelectOption[] = BRANCH_CURRENCIES.map(value => ({ value, label: value }));
  timezoneOptions: UiSelectOption[] = FALLBACK_TIMEZONES.map(value => ({ value, label: value }));
  private countryCurrencies = new Map<string, string>(Object.entries(FALLBACK_COUNTRY_CURRENCIES));
  private countryTimeZones = new Map<string, string>(Object.entries(FALLBACK_COUNTRY_TIMEZONES));
  /** The published version of each plan, which the API bills from. Empty when the plan catalog cannot be read. */
  private planVersions: PlanVersion[] = [];

  form: FormGroup;

  private readonly sectionOrder: { key: SectionKey; id: string }[] = [
    { key: 'profile', id: 'section-profile' },
    { key: 'plan', id: 'section-plan' },
    { key: 'admin', id: 'section-admin' },
    { key: 'branding', id: 'section-branding' },
    { key: 'security', id: 'section-security' },
    { key: 'organization', id: 'section-organization' },
    { key: 'billing', id: 'section-billing' }
  ];

  constructor(
    private fb: FormBuilder,
    private platform: PlatformService,
    private lookup: LookupService,
    private subscriptions: SubscriptionApiService,
    private toast: UiToastService,
    private router: Router,
    private el: ElementRef<HTMLElement>
  ) {
    this.form = this.fb.group({
      profile: this.fb.group({
        name: ['', [Validators.required, Validators.maxLength(200)]],
        code: [''],
        legalName: ['', Validators.maxLength(COMPANY_LEGAL_NAME_MAX)],
        tradeLicenseNumber: ['', Validators.maxLength(COMPANY_TRADE_LICENSE_MAX)],
        tenantType: ['Travel Agency'],
        industryType: ['Logistics & Transport'],
        slug: ['', [
          Validators.required,
          Validators.pattern(SLUG_PATTERN),
          (control: AbstractControl): ValidationErrors | null =>
            this.takenSlug !== null && control.value === this.takenSlug ? { taken: true } : null
        ]],
        storageModel: ['SharedDatabase'],
        internalNotes: ['', Validators.maxLength(COMPANY_INTERNAL_NOTES_MAX)]
      }),
      plan: this.fb.group({
        planName: ['Enterprise', Validators.required],
        billingCycle: [DEFAULT_BILLING_CYCLE, Validators.required],
        subscriptionStartDate: [toIsoDate(new Date()), Validators.required],
        moduleCodes: new FormControl<string[]>([...DEFAULT_TENANT_MODULE_CODES], Validators.required),
        maxUsers: [null as number | null, [Validators.min(0)]],
        maxVehicles: [null as number | null, [Validators.min(0)]],
        maxDrivers: [null as number | null, [Validators.min(0)]],
        maxBranches: [null as number | null, [Validators.min(0)]],
        // Licensed devices: each one is a billed vehicle (the plan's minimum applies).
        maxGpsDevices: [1 as number | null, [Validators.required, Validators.min(1)]]
      }),
      admin: this.fb.group({
        adminFullName: ['', Validators.required],
        adminEmail: ['', [Validators.required, Validators.email]],
        adminMobile: [''],
        adminAccess: ['invitation' as AdminAccess],
        // Only asked for when the operator sets a temporary password; switched on by adminAccess below.
        adminPassword: [{ value: '', disabled: true }, [Validators.required, Validators.minLength(8)]]
      }),
      branding: this.fb.group({
        country: [DEFAULT_COUNTRY],
        currencyCode: [FALLBACK_COUNTRY_CURRENCIES[DEFAULT_COUNTRY]],
        timeZone: [DEFAULT_TIME_ZONE],
        website: [''],
        supportEmail: ['', Validators.email],
        // Becomes the company's own "Phone" setting, which accepts digits only.
        companyPhone: ['', (control: AbstractControl): ValidationErrors | null =>
          isValidCompanyPhone(control.value) ? null : { pattern: true }]
      }),
      security: this.fb.group({
        // MFA sign-in is not built yet, so the switch is shown but cannot be turned on.
        isMfaRequired: [{ value: false, disabled: true }],
        enforcePasswordExpiry: [true],
        passwordExpiryDays: [90, [Validators.min(1)]],
        enforceSessionTimeout: [true],
        sessionTimeoutMinutes: [30, [Validators.min(1)]],
        isGdprEnabled: [true],
        isVatEnabled: [false]
      }),
      organization: this.fb.group({
        headOfficeName: ['Head Office', orgNameValidator()],
        defaultBranchName: ['Main Operations Center', orgNameValidator()],
        defaultDepartments: ['Operations,Finance,Fleet,HR', orgNameListValidator()],
        generateOrganizationStructure: [true]
      }),
      billing: this.fb.group({
        billingContactName: [''],
        companyTRN: [''],
        billingEmail: ['', Validators.email],
        billingAddress: [''],
        gpsProviderName: ['']
      })
    });

    this.applyPlan(this.planGroup.get('planName')?.value ?? 'Enterprise');

    this.planGroup.get('planName')?.valueChanges.subscribe(plan => {
      if (plan) this.applyPlan(String(plan));
    });

    this.profileGroup.get('name')?.valueChanges.subscribe(name => {
      const slugCtrl = this.profileGroup.get('slug');
      if (!slugCtrl || slugCtrl.dirty) return;
      const slug = (name ?? '')
        .trim()
        .toLowerCase()
        .replace(/[^a-z0-9]+/g, '-')
        .replace(/^-+|-+$/g, '');
      slugCtrl.setValue(slug, { emitEvent: false });
      this.queueSlugCheck(slug);
    });

    this.profileGroup.get('slug')?.valueChanges.subscribe(slug => this.queueSlugCheck(slug));

    this.slugChecks.pipe(
      debounceTime(SLUG_CHECK_DELAY_MS),
      switchMap(slug => SLUG_PATTERN.test(slug)
        ? this.platform.checkTenantSlugAvailability(slug).pipe(
            map(result => ({ slug, state: (result?.available ? 'available' : 'taken') as SlugState })),
            catchError(() => of({ slug, state: 'unknown' as SlugState })))
        : of({ slug, state: 'idle' as SlugState })),
      takeUntilDestroyed()
    ).subscribe(({ slug, state }) => this.applySlugCheck(slug, state));

    this.adminGroup.get('adminAccess')?.valueChanges.subscribe((access: AdminAccess) => {
      const password = this.adminGroup.get('adminPassword');
      if (access === 'password') {
        password?.enable();
      } else {
        password?.reset('');
        password?.disable();
      }
    });

    const countryCtrl = this.brandingGroup.get('country');
    countryCtrl?.valueChanges
      .pipe(startWith(countryCtrl.value), distinctUntilChanged(), skip(1))
      .subscribe(country => this.applyCountryDefaults(country));
  }

  ngOnInit(): void {
    forkJoin({
      modules: this.platform.getModules().pipe(catchError(() => of([] as TenantModuleDefinition[]))),
      countries: this.lookup.getCountryNames().pipe(catchError(() => of([...FALLBACK_COUNTRIES]))),
      countryCurrencies: this.lookup.getCountryCurrencies().pipe(catchError(() => of(new Map<string, string>()))),
      countryTimeZones: this.lookup.getCountryTimeZones().pipe(catchError(() => of(new Map<string, string>()))),
      currencies: this.lookup.getCurrencyCodes().pipe(catchError(() => of([...BRANCH_CURRENCIES]))),
      timezones: this.lookup.getTimezoneIds().pipe(catchError(() => of([...FALLBACK_TIMEZONES]))),
      catalog: this.subscriptions.getCatalog().pipe(catchError(() => of(null as PlanCatalog | null)))
    }).subscribe({
      next: ({ modules, countries, countryCurrencies, countryTimeZones, currencies, timezones, catalog }) => {
        this.modules = modules;
        this.planVersions = (catalog?.plans ?? [])
          .map(plan => plan.current)
          .filter((version): version is PlanVersion => !!version);
        // Every plan in the catalog is a dropdown option; the hard-coded `TENANT_PLAN_TIERS`
        // fallback stays only when the catalog could not be read at all.
        if (this.planVersions.length) {
          const seen = new Set<string>();
          const names: string[] = [];
          for (const v of this.planVersions) {
            const name = (v.planName ?? '').trim();
            if (name && !seen.has(name)) { seen.add(name); names.push(name); }
          }
          this.planTiers = names;
          // The initial constructor pass ticked modules from PLAN_DEFINITIONS; re-apply so a live
          // plan's own `modules` list wins. Also switches to the first live plan if the default
          // name does not exist in the catalog (e.g. after a Super Admin renamed it).
          const currentPlan = this.planGroup.get('planName')?.value as string | null;
          const stillValid = currentPlan && this.findLivePlan(currentPlan);
          const nextPlan = stillValid ? currentPlan! : this.planVersions[0].planName;
          this.applyPlan(nextPlan);
        }
        if (countryCurrencies.size) this.countryCurrencies = countryCurrencies;
        if (countryTimeZones.size) this.countryTimeZones = countryTimeZones;
        this.countries = countries?.length ? countries : [...FALLBACK_COUNTRIES];
        this.currencies = currencies?.length ? currencies : [...BRANCH_CURRENCIES];
        this.timezones = timezones?.length ? timezones : [...FALLBACK_TIMEZONES];
        this.refreshBrandingOptions();
        this.loadingModules = false;
        this.lookupLoading = false;
        this.syncBrandingSelectValues();
      },
      error: () => {
        this.loadingModules = false;
        this.lookupLoading = false;
        this.refreshBrandingOptions();
        this.toast.error('Failed to load catalog. Using default country/currency/timezone lists.');
        this.syncBrandingSelectValues();
      }
    });
  }

  get profileGroup(): FormGroup { return this.form.get('profile') as FormGroup; }
  get planGroup(): FormGroup { return this.form.get('plan') as FormGroup; }
  get adminGroup(): FormGroup { return this.form.get('admin') as FormGroup; }
  get brandingGroup(): FormGroup { return this.form.get('branding') as FormGroup; }
  get securityGroup(): FormGroup { return this.form.get('security') as FormGroup; }
  get organizationGroup(): FormGroup { return this.form.get('organization') as FormGroup; }
  get billingGroup(): FormGroup { return this.form.get('billing') as FormGroup; }

  blockOrgNameKey(event: KeyboardEvent): void {
    blockNonOrgNameKey(event);
  }

  /** Modules as the operator counts them: Fleet Alerts is one, however many alert types are on under it. */
  get activeModuleCount(): number {
    return this.selectedModuleCodes.filter(code => !isAlertTypeModule(code)).length;
  }

  private get selectedModuleCodes(): string[] {
    return (this.planGroup.get('moduleCodes')?.value as string[] | null) ?? [];
  }

  /** Every module except Fleet Alerts and its alert types, which are shown as one group. */
  get generalModules(): TenantModuleDefinition[] {
    return this.modules.filter(m => !isAlertTypeModule(m.code) && (m.code || '').toUpperCase() !== ALERTS_MODULE_CODE);
  }

  get alertTypeModules(): TenantModuleDefinition[] {
    return this.modules.filter(m => isAlertTypeModule(m.code));
  }

  get hasAlertModules(): boolean {
    return this.modules.some(m => isAlertTypeModule(m.code) || (m.code || '').toUpperCase() === ALERTS_MODULE_CODE);
  }

  get alertsModuleName(): string {
    const parent = this.modules.find(m => (m.code || '').toUpperCase() === ALERTS_MODULE_CODE);
    return parent?.displayName || parent?.name || 'Fleet Alerts';
  }

  get alertsEnabled(): boolean {
    return this.selectedModuleCodes.some(code => code.toUpperCase() === ALERTS_MODULE_CODE);
  }

  get selectedAlertTypeCount(): number {
    return this.alertTypeModules.filter(m => this.isModuleSelected(m.code)).length;
  }

  isPremiumAlert(code: string): boolean {
    return (PREMIUM_ALERT_MODULE_CODES as readonly string[]).includes((code || '').toUpperCase());
  }

  /** An alert type cannot be picked while Fleet Alerts is off. */
  isModuleLocked(code: string): boolean {
    return isAlertTypeModule(code) && !this.alertsEnabled;
  }

  get adminAccess(): AdminAccess {
    return this.adminGroup.get('adminAccess')?.value === 'password' ? 'password' : 'invitation';
  }

  /**
   * Asks, a moment after the typing stops, whether another company already has this slug.
   * A slug the field itself rejects (capitals, spaces) is not asked about.
   */
  private queueSlugCheck(value: unknown): void {
    const slug = String(value ?? '');
    this.slugState = SLUG_PATTERN.test(slug) ? 'checking' : 'idle';
    this.slugChecks.next(slug);
  }

  private applySlugCheck(slug: string, state: SlugState): void {
    const control = this.profileGroup.get('slug');
    // An answer about a slug that has since been changed says nothing about the one in the field.
    if (!control || control.value !== slug) return;
    this.slugState = state;
    this.takenSlug = state === 'taken' ? slug : null;
    control.updateValueAndValidity({ emitEvent: false });
    if (state === 'taken') control.markAsTouched();
  }

  get summaryPlanName(): string {
    return this.planGroup.get('planName')?.value ?? 'Enterprise';
  }

  /**
   * Hint line below the plan dropdown: description + top limits. Works for both live catalog plans
   * (e.g. a Super Admin's new "Vehicle Rental") and the legacy four in `PLAN_DEFINITIONS`.
   */
  get planHint(): { description: string; maxUsers: number | null; maxVehicles: number | null;
                    maxDrivers: number | null; maxBranches: number | null } | null {
    const live = this.findLivePlan(this.summaryPlanName);
    if (live) {
      const limits = live.limits ?? [];
      const n = (key: string) => {
        const hit = limits.find(l => l.key === key);
        return hit && hit.value != null ? Number(hit.value) : null;
      };
      return {
        description: live.planDescription?.trim() || live.planName,
        maxUsers: n('USERS'),
        maxVehicles: n('VEHICLES'),
        maxDrivers: n('DRIVERS'),
        maxBranches: n('BRANCHES')
      };
    }
    const def = PLAN_DEFINITIONS[this.summaryPlanName];
    if (!def) return null;
    return {
      description: def.description,
      maxUsers: def.quotas.maxUsers ?? null,
      maxVehicles: def.quotas.maxVehicles ?? null,
      maxDrivers: def.quotas.maxDrivers ?? null,
      maxBranches: def.quotas.maxBranches ?? null
    };
  }

  formatQuota(value: number | null | undefined): string {
    return value == null ? 'Unlimited' : String(value);
  }

  onPlanChange(planName: string): void {
    const next = (planName || 'Enterprise').trim();
    const ctrl = this.planGroup.get('planName');
    if (ctrl && ctrl.value !== next) {
      ctrl.setValue(next);
    } else {
      this.applyPlan(next);
    }
  }

  get billingCycle(): string {
    return this.planGroup.get('billingCycle')?.value ?? DEFAULT_BILLING_CYCLE;
  }

  /** Auto-calculated: start date + one billing cycle (same rule the backend applies). */
  get subscriptionEndDate(): string | null {
    return subscriptionPeriodEnd(this.planGroup.get('subscriptionStartDate')?.value, this.billingCycle);
  }

  get licensedDevices(): number {
    const raw = Number(this.planGroup.get('maxGpsDevices')?.value);
    return Number.isFinite(raw) && raw >= 1 ? Math.floor(raw) : 1;
  }

  /** The published version of the chosen plan: a company created now is placed on it and billed in its currency. */
  get planVersion(): PlanVersion | null {
    const plan = this.summaryPlanName.trim().toUpperCase();
    return this.planVersions.find(v =>
      (v.planCode || '').toUpperCase() === plan || (v.planName || '').toUpperCase() === plan) ?? null;
  }

  /** What the company will be billed; null when the published plan could not be loaded. */
  get quote(): PlanQuote | null {
    const version = this.planVersion;
    return version ? quotePlanVersion(version, this.licensedDevices) : null;
  }

  /** The cycles the chosen plan offers, Yearly first (SG-47); both when the plan could not be loaded. */
  get billingCycleOptions(): BillingCycle[] {
    const quote = this.quote;
    const options: BillingCycle[] = [];
    if (!quote || quote.offerYearly) options.push('Yearly');
    if (!quote || quote.offerMonthly) options.push('Monthly');
    return options.length ? options : ['Yearly', 'Monthly'];
  }

  get isYearly(): boolean {
    return this.billingCycle === 'Yearly';
  }

  /** Keeps the chosen cycle one the plan offers (a plan change can take it away). */
  private keepOfferedCycle(): void {
    const control = this.planGroup.get('billingCycle');
    const options = this.billingCycleOptions;
    if (control && !options.includes(control.value)) control.setValue(options[0], { emitEvent: false });
  }

  money(amount: number, currencyCode: string): string {
    return formatMoney(amount, currencyCode);
  }

  /** A monthly equivalent for reporting keeps its paise: 17,000 a year is Rs. 1,416.67 a month. */
  reportingMoney(amount: number, currencyCode: string): string {
    return formatReportingMoney(amount, currencyCode);
  }

  get summaryUserQuota(): string | number {
    const value = this.planGroup.get('maxUsers')?.value;
    return value === null || value === undefined ? 'Unlimited' : value;
  }

  private refreshBrandingOptions(): void {
    this.countryOptions = this.toSelectOptions(this.countries);
    this.currencyOptions = this.toSelectOptions(this.currencies);
    this.timezoneOptions = this.toSelectOptions(this.timezones);
  }

  private toSelectOptions(values: string[]): UiSelectOption[] {
    return values.map(value => ({ value, label: value }));
  }

  private syncBrandingSelectValues(): void {
    const country = this.pickExistingOrDefault(
      this.brandingGroup.get('country')?.value,
      this.countries,
      DEFAULT_COUNTRY
    );
    const currencyCode = this.pickExistingOrDefault(
      this.brandingGroup.get('currencyCode')?.value,
      this.currencies,
      DEFAULT_CURRENCY
    );
    const timeZone = this.pickExistingOrDefault(
      this.brandingGroup.get('timeZone')?.value,
      this.timezones,
      DEFAULT_TIME_ZONE
    );

    this.brandingGroup.patchValue({ country, currencyCode, timeZone }, { emitEvent: false });
  }

  /** A newly picked country brings its default currency and time zone; both can still be changed afterwards. */
  private applyCountryDefaults(country: string | null | undefined): void {
    const code = country ? this.countryCurrencies.get(country) : undefined;
    if (code) {
      if (!this.currencies.includes(code)) {
        this.currencies = [...this.currencies, code];
        this.currencyOptions = this.toSelectOptions(this.currencies);
      }
      this.brandingGroup.get('currencyCode')?.setValue(code);
    }

    const timeZone = country ? this.countryTimeZones.get(country) : undefined;
    if (timeZone) {
      if (!this.timezones.includes(timeZone)) {
        this.timezones = [...this.timezones, timeZone];
        this.timezoneOptions = this.toSelectOptions(this.timezones);
      }
      this.brandingGroup.get('timeZone')?.setValue(timeZone);
    }
  }

  private pickExistingOrDefault(current: string | null | undefined, options: string[], fallback: string): string {
    if (current && options.includes(current)) return current;
    if (options.includes(fallback)) return fallback;
    return options[0] ?? fallback;
  }

  generatePassword(): void {
    const chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%';
    // Bytes at or above the limit are thrown away so every character stays equally likely.
    const limit = 256 - (256 % chars.length);
    let value = '';
    while (value.length < 12) {
      for (const byte of crypto.getRandomValues(new Uint8Array(16))) {
        if (byte < limit && value.length < 12) value += chars.charAt(byte % chars.length);
      }
    }
    this.adminGroup.get('adminPassword')?.setValue(value);
    this.adminGroup.get('adminPassword')?.markAsDirty();
    this.hideAdminPassword = false;
  }

  get checklistItems(): { label: string; done: boolean }[] {
    return [
      { label: 'Tenant profile defined', done: this.profileGroup.valid },
      { label: 'Plan & modules selected', done: this.planGroup.valid && this.activeModuleCount > 0 },
      { label: 'Initial administrator setup', done: this.adminGroup.valid },
      { label: 'Contact & localization', done: this.brandingGroup.valid },
      { label: 'Security policies configured', done: this.securityGroup.valid },
      { label: 'Organization structure ready', done: this.organizationGroup.valid },
      { label: 'Billing & GPS (optional)', done: this.billingGroup.valid }
    ];
  }

  get checklistCompleteCount(): number {
    return this.checklistItems.filter(i => i.done).length;
  }

  applyPlan(planName: string): void {
    const live = this.findLivePlan(planName);
    const resolvedName = live?.planName ?? (PLAN_DEFINITIONS[planName] ? planName : 'Enterprise');
    const planCtrl = this.planGroup.get('planName');
    if (planCtrl && planCtrl.value !== resolvedName) {
      planCtrl.setValue(resolvedName, { emitEvent: false });
    }
    // Keep the licensed device count the admin already entered; plan change only reprices it.
    const currentDevices = parseOptionalPositiveInt(this.planGroup.get('maxGpsDevices')?.value);

    const liveLimits = live?.limits ?? [];
    const liveModules = live?.modules ?? [];
    const liveLimit = (key: string): number | null => {
      const hit = liveLimits.find(l => l.key === key);
      return hit && hit.value != null ? parseOptionalPositiveInt(hit.value) : null;
    };
    // The legacy defaults fill any gap (a stub, or a draft without modules yet, must not clear the form).
    const def = applyPlanDefaults(PLAN_DEFINITIONS[resolvedName] ? resolvedName : 'Enterprise');
    const q = def.quotas;
    const patch: Partial<Record<string, number | string[] | null>> = {
      maxUsers: liveLimit('USERS') ?? parseOptionalPositiveInt(q.maxUsers),
      maxVehicles: liveLimit('VEHICLES') ?? parseOptionalPositiveInt(q.maxVehicles),
      maxDrivers: liveLimit('DRIVERS') ?? parseOptionalPositiveInt(q.maxDrivers),
      maxBranches: liveLimit('BRANCHES') ?? parseOptionalPositiveInt(q.maxBranches),
      maxGpsDevices: currentDevices ?? liveLimit('GPS_DEVICES') ?? parseOptionalPositiveInt(q.maxGpsDevices) ?? 1,
      moduleCodes: liveModules.length ? [...liveModules] : [...def.moduleCodes]
    };
    this.planGroup.patchValue(patch, { emitEvent: false });
    this.keepOfferedCycle();
    this.planGroup.markAsDirty();
  }

  moduleIcon(code: string): string {
    return this.moduleIcons[code] ?? 'extension';
  }

  /**
   * No product module is mandatory on this screen — the plan's own module list is what ticks the boxes.
   * `Platform` band shell modules (DASHBOARD, ACCESS) are always on via the catalog itself and need no
   * UI lock here. Kept as a method so templates reading it keep rendering.
   */
  isCoreModule(_code: string): boolean {
    return false;
  }

  isModuleSelected(code: string): boolean {
    const selected = this.planGroup.get('moduleCodes')?.value as string[] | null;
    return selected?.includes(code) ?? false;
  }

  toggleModule(code: string): void {
    if (this.isModuleLocked(code)) return;
    const ctrl = this.planGroup.get('moduleCodes');
    const current = [...(ctrl?.value as string[] ?? [])];
    let next = current.includes(code)
      ? current.filter(c => c !== code)
      : [...new Set([...current, code])];
    if (code.toUpperCase() === ALERTS_MODULE_CODE) {
      // The alert types go with Fleet Alerts: off takes them all off, on brings back the plan's own.
      const planAlertTypes = this.planModuleCodes(this.summaryPlanName).filter(isAlertTypeModule);
      next = next.filter(c => !isAlertTypeModule(c));
      if (!current.includes(code)) next = [...next, ...planAlertTypes];
    }
    ctrl?.setValue(next);
    ctrl?.markAsTouched();
  }

  /** Modules the chosen plan ships with: live catalog first, legacy `PLAN_DEFINITIONS` as a fallback. */
  private planModuleCodes(planName: string): string[] {
    const version = this.findLivePlan(planName);
    if (version && version.modules?.length) return [...version.modules];
    return applyPlanDefaults(PLAN_DEFINITIONS[planName] ? planName : 'Enterprise').moduleCodes;
  }

  private findLivePlan(planName: string | null | undefined): PlanVersion | null {
    if (!planName) return null;
    const key = String(planName).trim().toUpperCase();
    return this.planVersions.find(v =>
      (v.planName || '').toUpperCase() === key || (v.planCode || '').toUpperCase() === key) ?? null;
  }

  validateConfiguration(announceValid = true): boolean {
    this.form.markAllAsTouched();
    if (this.form.valid) {
      if (announceValid) {
        this.toast.success('Configuration is valid and ready to provision.');
      }
      return true;
    }
    this.scrollToFirstInvalid();
    this.toast.warning('Please complete all required fields.');
    return false;
  }

  submit(): void {
    if (this.saving) return;
    if (!this.validateConfiguration(false)) return;

    const payload = this.buildPayload();
    if (!payload) return;

    this.saving = true;
    this.platform.provisionTenant(payload).subscribe({
      next: result => {
        this.saving = false;
        if (result?.adminInvitation === 'Failed') {
          // The administrator cannot sign in yet, so the operator lands where the password can be reset.
          this.toast.warning(
            `The company was created, but the invitation email to ${payload.adminEmail} could not be sent. ` +
            'Use Reset Password under Administrator Account.',
            'Invitation not sent', 12000);
          void this.router.navigate(['/platform/tenants', result.tenantId]);
          return;
        }
        this.toast.success(result?.adminInvitation === 'Sent'
          ? `Company created. ${payload.adminEmail} has been emailed a link to set their password.`
          : 'Company provisioned successfully.');
        void this.router.navigate(['/platform/tenants']);
      },
      error: (err: unknown) => {
        this.saving = false;
        this.toast.error(apiErrorMessage(err, 'Provisioning failed.'));
      }
    });
  }

  cancel(): void {
    void this.router.navigate(['/platform/tenants']);
  }

  private scrollToFirstInvalid(): void {
    for (const section of this.sectionOrder) {
      const group = this.form.get(section.key);
      if (group && group.invalid) {
        const el = this.el.nativeElement.querySelector(`#${section.id}`);
        el?.scrollIntoView({ behavior: 'smooth', block: 'start' });
        return;
      }
    }
  }

  private buildPayload(): ProvisionTenantRequest | null {
    if (this.form.invalid) return null;

    const p = this.profileGroup.getRawValue();
    const pl = this.planGroup.getRawValue();
    const a = this.adminGroup.getRawValue();
    const b = this.brandingGroup.getRawValue();
    const s = this.securityGroup.getRawValue();
    const o = this.organizationGroup.getRawValue();
    const bill = this.billingGroup.getRawValue();

    return {
      name: p.name!.trim(),
      slug: p.slug!.trim().toLowerCase(),
      code: p.code?.trim() || undefined,
      legalName: p.legalName?.trim() || undefined,
      tradeLicenseNumber: p.tradeLicenseNumber?.trim() || undefined,
      companyPhone: b.companyPhone?.trim() || undefined,
      internalNotes: p.internalNotes?.trim() || undefined,
      tenantType: p.tenantType?.trim() || undefined,
      industryType: p.industryType?.trim() || undefined,
      storageModel: p.storageModel || 'SharedDatabase',
      planName: pl.planName ?? 'Enterprise',
      billingCycle: pl.billingCycle ?? DEFAULT_BILLING_CYCLE,
      subscriptionStartDate: pl.subscriptionStartDate || undefined,
      subscriptionEndDate: this.subscriptionEndDate ?? undefined,
      maxUsers: pl.maxUsers ?? undefined,
      maxVehicles: pl.maxVehicles ?? undefined,
      maxDrivers: pl.maxDrivers ?? undefined,
      maxBranches: pl.maxBranches ?? undefined,
      maxGpsDevices: pl.maxGpsDevices ?? undefined,
      moduleCodes: pl.moduleCodes ?? undefined,
      adminFullName: a.adminFullName!.trim(),
      adminEmail: a.adminEmail!.trim(),
      adminPassword: this.adminAccess === 'password' ? a.adminPassword! : undefined,
      sendAdminInvitation: this.adminAccess === 'invitation',
      adminMobile: a.adminMobile?.trim() || undefined,
      country: b.country?.trim() || undefined,
      timeZone: b.timeZone?.trim() || undefined,
      currencyCode: b.currencyCode?.trim() || undefined,
      website: b.website?.trim() || undefined,
      supportEmail: b.supportEmail?.trim() || undefined,
      isMfaRequired: false,
      passwordExpiryDays: s.enforcePasswordExpiry ? (s.passwordExpiryDays ?? 90) : 0,
      sessionTimeoutMinutes: s.enforceSessionTimeout ? (s.sessionTimeoutMinutes ?? 30) : 0,
      isGdprEnabled: s.isGdprEnabled ?? true,
      // Audit is always on; the API does not take it as a choice at creation.
      isAuditLoggingEnabled: true,
      isVatEnabled: s.isVatEnabled ?? false,
      generateOrganizationStructure: o.generateOrganizationStructure ?? true,
      defaultBranchName: o.defaultBranchName?.trim() || undefined,
      headOfficeName: o.headOfficeName?.trim() || undefined,
      defaultDepartments: o.defaultDepartments?.trim() || undefined,
      billingContactName: bill.billingContactName?.trim() || undefined,
      billingEmail: bill.billingEmail?.trim() || undefined,
      billingAddress: bill.billingAddress?.trim() || undefined,
      companyTRN: bill.companyTRN?.trim() || undefined,
      gpsProviderName: bill.gpsProviderName?.trim() || undefined
    };
  }
}
