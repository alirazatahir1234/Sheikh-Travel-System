import { Component, ElementRef, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, FormControl, FormGroup, ValidationErrors, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, forkJoin, of } from 'rxjs';
import { catchError, debounceTime, distinctUntilChanged, map, skip, startWith, switchMap } from 'rxjs/operators';
import { PlatformService } from '../../../core/services/platform.service';
import { LookupService } from '../../../core/services/lookup.service';
import { PlanQuote, formatMoney, formatReportingMoney } from '../../../core/subscription/subscription.util';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import {
  ALERTS_MODULE_CODE,
  ALWAYS_ON_MODULE_CODES,
  AddOnPrice,
  BRANCH_CURRENCIES,
  COMPANY_PRODUCTS,
  COMPANY_INTERNAL_NOTES_MAX,
  COMPANY_LEGAL_NAME_MAX,
  COMPANY_TRADE_LICENSE_MAX,
  BillingCycle,
  CompanyProduct,
  CompanyProductCode,
  DEFAULT_BILLING_CYCLE,
  DEFAULT_COUNTRY,
  DEFAULT_CURRENCY,
  DEFAULT_TENANT_MODULE_CODES,
  GPS_PROVIDERS,
  INDUSTRY_TYPES,
  MODULE_ICONS,
  PREMIUM_ALERT_MODULE_CODES,
  ProvisionTenantRequest,
  PublishedPlan,
  STORAGE_MODELS,
  TENANT_TYPES,
  TenantModuleDefinition,
  isAlertTypeModule,
  isValidCompanyPhone,
  subscriptionPeriodEnd,
  tenantPlanMeta,
  toIsoDate,
  withProductRules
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

/** The company's whole price: the plan plus the products bought next to it. */
interface CompanyQuote extends PlanQuote {
  /** The plan alone; `monthly` and `yearly` are the totals. */
  planMonthly: number;
  planYearly: number;
  addOns: { code: string; name: string; monthly: number; yearly: number }[];
  /** The plan's price, or that of a product next to it, is a dummy one. */
  priceIsPlaceholder: boolean;
}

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
  /** B6: live-link billing email to admin email while this is on. Off by default. */
  billingEmailSameAsAdmin = false;
  readonly internalNotesMax = COMPANY_INTERNAL_NOTES_MAX;
  /** The last slug the API reported as in use; the slug field is invalid while it still holds it. */
  private takenSlug: string | null = null;
  /** The last email the API reported as already in use (cross-company). */
  private takenEmail: string | null = null;
  private readonly slugChecks = new Subject<string>();

  /** Plans loaded from the API; empty until loaded. */
  publishedPlans: PublishedPlan[] = [];
  /** True when the plan list could not be loaded; Save is disabled until a successful Retry. */
  plansLoadFailed = false;
  readonly tenantTypes = TENANT_TYPES;
  readonly industryTypes = INDUSTRY_TYPES;
  readonly storageModels = STORAGE_MODELS;
  readonly gpsProviders = GPS_PROVIDERS;
  readonly moduleIcons = MODULE_ICONS;
  readonly products = COMPANY_PRODUCTS;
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
        // INT-04: Company Type has to be set so the list never shows a blank "Type" column.
        tenantType: ['Travel Agency', [Validators.required]],
        industryType: ['Logistics & Transport', [Validators.required]],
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
        // What the company is buying: at least one of GPS & Fleet, TravelNexus and Cargo.
        products: new FormControl<CompanyProductCode[]>(['GPS'], Validators.required),
        planName: ['', Validators.required],
        billingCycle: [DEFAULT_BILLING_CYCLE, Validators.required],
        // Empty by default so the admin explicitly picks a billing start date.
        subscriptionStartDate: [null as string | null, Validators.required],
        moduleCodes: new FormControl<string[]>([...DEFAULT_TENANT_MODULE_CODES], Validators.required),
        maxUsers: [null as number | null, [Validators.min(0)]],
        maxVehicles: [null as number | null, [Validators.min(0)]],
        maxDrivers: [null as number | null, [Validators.min(0)]],
        maxBranches: [null as number | null, [Validators.min(0)]],
        // Licensed devices: each one is a billed vehicle (the plan's minimum applies). Off without GPS.
        maxGpsDevices: [1 as number | null, [Validators.required, Validators.min(1)]]
      }),
      admin: this.fb.group({
        adminFullName: ['', Validators.required],
        adminEmail: ['', [
          Validators.required, Validators.email,
          (control: AbstractControl): ValidationErrors | null =>
            this.takenEmail !== null && control.value === this.takenEmail ? { takenEmail: true } : null
        ]],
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
        // B4: Default Branch is derived from Head Office in buildPayload() when this is empty.
        defaultBranchName: ['', orgNameValidator()],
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

    // Plan defaults are applied in applyLoadedPlans() after the plan list arrives.
    this.planGroup.get('planName')?.valueChanges.subscribe(planCode => {
      if (planCode) this.applyPlan(String(planCode));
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

    // B6: when the "Same as admin email" checkbox is on, admin email changes flow into billing email.
    this.adminGroup.get('adminEmail')?.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(email => {
        if (this.billingEmailSameAsAdmin) {
          this.billingGroup.get('billingEmail')?.setValue(email ?? '', { emitEvent: false });
        }
      });
  }

  ngOnInit(): void {
    this.loadInitialData();
  }

  /** Reloads the plan list (called on first load and by the Retry button). */
  retryLoadPlans(): void {
    this.plansLoadFailed = false;
    this.platform.getPublishedPlans().pipe(
      catchError(() => of(null as PublishedPlan[] | null))
    ).subscribe(plans => this.applyLoadedPlans(plans));
  }

  private loadInitialData(): void {
    forkJoin({
      modules: this.platform.getModules().pipe(catchError(() => of([] as TenantModuleDefinition[]))),
      countries: this.lookup.getCountryNames().pipe(catchError(() => of([...FALLBACK_COUNTRIES]))),
      countryCurrencies: this.lookup.getCountryCurrencies().pipe(catchError(() => of(new Map<string, string>()))),
      countryTimeZones: this.lookup.getCountryTimeZones().pipe(catchError(() => of(new Map<string, string>()))),
      currencies: this.lookup.getCurrencyCodes().pipe(catchError(() => of([...BRANCH_CURRENCIES]))),
      timezones: this.lookup.getTimezoneIds().pipe(catchError(() => of([...FALLBACK_TIMEZONES]))),
      plans: this.platform.getPublishedPlans().pipe(catchError(() => of(null as PublishedPlan[] | null)))
    }).subscribe({
      next: ({ modules, countries, countryCurrencies, countryTimeZones, currencies, timezones, plans }) => {
        this.modules = modules;
        this.applyLoadedPlans(plans);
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
        this.plansLoadFailed = true;
        this.refreshBrandingOptions();
        this.toast.error('Failed to load catalog. Using default country/currency/timezone lists.');
        this.syncBrandingSelectValues();
      }
    });
  }

  /** Applies the loaded plan list; selects the first plan if none is selected yet. */
  private applyLoadedPlans(plans: PublishedPlan[] | null): void {
    if (!plans || !plans.length) {
      this.plansLoadFailed = true;
      return;
    }
    this.publishedPlans = plans;
    this.plansLoadFailed = false;
    this.keepOfferedPlan();
  }

  /** Auto-selects the first plan that sells the chosen products when none is selected, or the selected one does not. */
  private keepOfferedPlan(): void {
    const control = this.planGroup.get('planName');
    const offered = this.offeredPlans;
    const current = offered.find(p => p.planCode === control?.value) ?? offered[0];
    control?.setValue(current?.planCode ?? '', { emitEvent: false });
    if (current) this.applyPlan(current.planCode);
  }

  get selectedProducts(): CompanyProductCode[] {
    return (this.planGroup.get('products')?.value as CompanyProductCode[] | null) ?? [];
  }

  /** GPS & Fleet is bought: only then are there devices, vehicles, drivers and alerts to set up. */
  get hasGps(): boolean {
    return this.selectedProducts.includes('GPS');
  }

  isProductSelected(code: CompanyProductCode): boolean {
    return this.selectedProducts.includes(code);
  }

  toggleProduct(code: CompanyProductCode): void {
    const control = this.planGroup.get('products');
    const next = this.products.map(p => p.code)
      .filter(c => (c === code ? !this.isProductSelected(c) : this.isProductSelected(c)));
    control?.setValue(next);
    control?.markAsTouched();

    const devices = this.planGroup.get('maxGpsDevices');
    if (this.hasGps) devices?.enable({ emitEvent: false });
    else devices?.disable({ emitEvent: false });

    this.keepOfferedPlan();
  }

  /**
   * The plans that sell exactly the chosen products: a plan never brings a product that was not chosen, and a
   * chosen product the plan does not include must have its own price next to it.
   */
  get offeredPlans(): PublishedPlan[] {
    const chosen = this.selectedProducts;
    if (!chosen.length) return [];
    return this.publishedPlans.filter(plan => {
      const included = this.productsIn(plan);
      return included.length > 0
        && included.every(p => chosen.includes(p.code))
        && chosen.every(code => included.some(p => p.code === code) || !!this.addOnPrice(plan, code));
    });
  }

  private productsIn(plan: PublishedPlan): CompanyProduct[] {
    const modules = plan.defaultModuleCodes.map(c => c.toUpperCase());
    return this.products.filter(p => modules.includes(p.code));
  }

  private addOnPrice(plan: PublishedPlan, code: string): AddOnPrice | undefined {
    return plan.addOnPrices?.find(a => a.moduleCode.toUpperCase() === code);
  }

  /** The chosen products the plan does not include; each is bought next to it. */
  private addOnProducts(plan: PublishedPlan): CompanyProduct[] {
    const included = this.productsIn(plan);
    return this.products.filter(p => this.isProductSelected(p.code) && !included.includes(p));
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

  /**
   * The modules picked one by one. Not in here: the foundation every company has, what the products above
   * bring, and Fleet Alerts with its alert types, which are shown as one group.
   */
  get generalModules(): TenantModuleDefinition[] {
    const chosenElsewhere: string[] = [
      ...ALWAYS_ON_MODULE_CODES, 'FLEET', ALERTS_MODULE_CODE, ...this.products.map(p => p.code)
    ];
    return this.modules.filter(m => !isAlertTypeModule(m.code) && !chosenElsewhere.includes((m.code || '').toUpperCase()));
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
    return this.planGroup.get('planName')?.value ?? '';
  }

  /** The published plan whose planCode matches the currently selected plan control. */
  get selectedPlan(): PublishedPlan | null {
    const code = this.summaryPlanName;
    return this.publishedPlans.find(p => p.planCode === code) ?? null;
  }

  /** Display name for the sidebar and header: the plan's name, or the code when the plan isn't loaded. */
  get summaryPlanLabel(): string {
    return this.selectedPlan?.planName ?? (this.summaryPlanName || '—');
  }

  formatQuota(value: number | null | undefined): string {
    return value == null ? 'Unlimited' : String(value);
  }

  onPlanChange(planCode: string): void {
    const next = (planCode || '').trim();
    if (!next) return;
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

  /** Earliest allowed start date: 31 days ago. */
  get minStartDate(): string {
    return toIsoDate(new Date(Date.now() - 31 * 86_400_000));
  }

  /** Latest allowed start date: today. */
  get maxStartDate(): string {
    return toIsoDate(new Date());
  }

  /** Auto-calculated: start date + one billing cycle (same rule the backend applies). */
  get subscriptionEndDate(): string | null {
    return subscriptionPeriodEnd(this.planGroup.get('subscriptionStartDate')?.value, this.billingCycle);
  }

  get licensedDevices(): number {
    const raw = Number(this.planGroup.get('maxGpsDevices')?.value);
    return Number.isFinite(raw) && raw >= 1 ? Math.floor(raw) : 1;
  }

  /** What the company will be billed; null when no plan is selected or plans haven't loaded. */
  get quote(): CompanyQuote | null {
    const plan = this.selectedPlan;
    if (!plan) return null;
    // A flat plan costs the same whatever the number of vehicles.
    const flat = plan.pricingModel === 'Flat';
    const billedUnits = flat ? 1 : Math.max(1, plan.minUnits || 0, this.licensedDevices);
    const yearlyExact = (plan.priceYearly ?? 0) > 0;
    const factor = plan.currencyCode.trim().toUpperCase() === 'JPY' ? 1 : 100;
    const round = (a: number) => Math.round(a * factor) / factor;
    // The API's rule (SubscriptionPricing.PeriodAmount): an exact yearly price as it is, else twelve months less the discount.
    const year = (monthly: number, exact: number | null | undefined) =>
      (exact ?? 0) > 0 ? (exact as number) : monthly * 12 * (1 - plan.yearlyDiscountPct / 100);
    const planMonthly = round(plan.unitPriceMonthly * billedUnits);
    const planYearly = round(year(plan.unitPriceMonthly, plan.priceYearly) * billedUnits);
    const addOnPrices = this.addOnProducts(plan).map(product => ({ product, price: this.addOnPrice(plan, product.code) }));
    const addOns = addOnPrices.map(({ product, price }) => ({
      code: product.code,
      name: product.name,
      monthly: round(price?.priceMonthly ?? 0),
      yearly: round(year(price?.priceMonthly ?? 0, price?.priceYearly))
    }));
    return {
      currencyCode: plan.currencyCode,
      unitPriceMonthly: plan.unitPriceMonthly,
      minUnits: plan.minUnits || 0,
      billedUnits,
      flat,
      planMonthly,
      planYearly,
      addOns,
      priceIsPlaceholder: !!plan.priceIsPlaceholder || addOnPrices.some(a => a.price?.priceIsPlaceholder),
      monthly: addOns.reduce((sum, a) => sum + a.monthly, planMonthly),
      yearly: addOns.reduce((sum, a) => sum + a.yearly, planYearly),
      yearlyDiscountPct: yearlyExact ? 0 : plan.yearlyDiscountPct,
      yearlyExact,
      trialDays: plan.trialDays || 0,
      offerMonthly: plan.offerMonthly,
      offerYearly: plan.offerYearly
    };
  }

  /**
   * The yearly list price before the plan's percentage discount is applied — so the Summary can
   * show "list − discount = final" rather than only the net yearly amount. Null when no plan is
   * loaded or the plan prices the year exactly (no percentage to show).
   */
  get summaryYearlyList(): number | null {
    const q = this.quote;
    if (!q || q.yearlyExact || q.yearlyDiscountPct <= 0) return null;
    // Twelve months of the monthly total (plan + add-ons) rounded in the quote's currency.
    const factor = q.currencyCode.trim().toUpperCase() === 'JPY' ? 1 : 100;
    return Math.round(q.monthly * 12 * factor) / factor;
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
    return value === null || value === undefined ? this.blankLimitLabel : value;
  }

  /** What an empty limit means: the TravelNexus and Cargo plans bring their own users and branches. */
  get blankLimitLabel(): string {
    return this.hasGps ? 'Unlimited' : 'Plan limit';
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

  /**
   * B9: GDPR hint under the compliance toggle. Country alone never forces the toggle off — a GCC
   * fleet may still process an EU resident's data — but the hint tells the admin when it is the
   * more-common expectation vs when it is usually not required.
   */
  private readonly euCountries = new Set<string>([
    'Austria', 'Belgium', 'Bulgaria', 'Croatia', 'Cyprus', 'Czech Republic', 'Denmark', 'Estonia',
    'Finland', 'France', 'Germany', 'Greece', 'Hungary', 'Ireland', 'Italy', 'Latvia', 'Lithuania',
    'Luxembourg', 'Malta', 'Netherlands', 'Poland', 'Portugal', 'Romania', 'Slovakia', 'Slovenia',
    'Spain', 'Sweden', 'United Kingdom'
  ]);

  get gdprHint(): string {
    const country = (this.brandingGroup.get('country')?.value as string | null | undefined)?.trim();
    if (country && this.euCountries.has(country)) {
      return 'Required for this country.';
    }
    return 'Not usually required — enable if you process EU residents\u2019 data.';
  }

  /** B6: toggle the "Same as admin email" link. Turning it on snaps billing email to admin email. */
  setBillingEmailSameAsAdmin(checked: boolean): void {
    this.billingEmailSameAsAdmin = checked;
    if (checked) {
      const adminEmail = this.adminGroup.get('adminEmail')?.value ?? '';
      this.billingGroup.get('billingEmail')?.setValue(adminEmail);
    }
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
    // "Tenant profile defined" is driven by the two fields the admin actually types here —
    // name and slug — so the item ticks as soon as those are valid, even if the slug
    // availability check is still in flight. The submit still blocks on a taken slug.
    const nameCtrl = this.profileGroup.get('name');
    const slugCtrl = this.profileGroup.get('slug');
    const nameOk = !!nameCtrl && !nameCtrl.errors;
    const slugOk = !!slugCtrl && !slugCtrl.hasError('required') && !slugCtrl.hasError('pattern');
    return [
      { label: 'Tenant profile defined', done: nameOk && slugOk },
      { label: 'Plan & modules selected', done: this.planGroup.valid && this.activeModuleCount > 0 },
      { label: 'Initial administrator setup', done: this.adminGroup.valid },
      { label: 'Contact & localization', done: this.brandingGroup.valid },
      { label: 'Security policies configured', done: this.securityGroup.valid },
      { label: 'Organization structure ready', done: this.organizationGroup.valid },
      { label: this.hasGps ? 'Billing & GPS (optional)' : 'Billing (optional)', done: this.billingGroup.valid }
    ];
  }

  get checklistCompleteCount(): number {
    return this.checklistItems.filter(i => i.done).length;
  }

  applyPlan(planCode: string): void {
    const plan = this.publishedPlans.find(p => p.planCode === planCode);
    if (!plan) return; // plan not found in loaded list — no-op
    // Keep the licensed device count the admin already entered; plan change only reprices it.
    const currentDevices = parseOptionalPositiveInt(this.planGroup.get('maxGpsDevices')?.value);
    const planCtrl = this.planGroup.get('planName');
    if (planCtrl && planCtrl.value !== planCode) {
      planCtrl.setValue(planCode, { emitEvent: false });
    }
    this.planGroup.patchValue({
      maxUsers: null,
      maxVehicles: null,
      maxDrivers: null,
      maxBranches: null,
      maxGpsDevices: currentDevices ?? Math.max(plan.minUnits, 1),
      moduleCodes: withProductRules([...plan.defaultModuleCodes, ...this.addOnProducts(plan).map(p => p.code)])
    }, { emitEvent: false });
    this.keepOfferedCycle();
    this.planGroup.markAsDirty();
  }

  moduleIcon(code: string): string {
    return this.moduleIcons[code] ?? 'extension';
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
      const selectedPlan = this.selectedPlan;
      const planAlertTypes = selectedPlan
        ? selectedPlan.defaultModuleCodes.filter(isAlertTypeModule)
        : [];
      next = next.filter(c => !isAlertTypeModule(c));
      if (!current.includes(code)) next = [...next, ...planAlertTypes];
    }
    ctrl?.setValue(withProductRules(next));
    ctrl?.markAsTouched();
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
    if (this.plansLoadFailed || !this.publishedPlans.length) {
      this.toast.error('The plan list could not be loaded. Click Retry above.');
      return;
    }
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
      error: (err: any) => {
        this.saving = false;
        const code = err?.error?.code;
        if (code === 'tenant_slug_taken') {
          this.takenSlug = this.form.get('profile.slug')?.value;
          this.form.get('profile.slug')?.updateValueAndValidity();
          this.scrollToFirstInvalid();
          return;
        }
        if (code === 'admin_email_taken') {
          this.takenEmail = this.form.get('admin.adminEmail')?.value;
          this.form.get('admin.adminEmail')?.updateValueAndValidity();
          this.scrollToFirstInvalid();
          return;
        }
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
      planCode: pl.planName || undefined,
      planName: this.selectedPlan?.planName ?? pl.planName ?? 'Enterprise',
      billingCycle: pl.billingCycle ?? DEFAULT_BILLING_CYCLE,
      subscriptionStartDate: pl.subscriptionStartDate || undefined,
      // End date is computed by the server from the billing cycle; not sent.
      maxUsers: pl.maxUsers ?? undefined,
      // Vehicles, drivers and devices belong to GPS & Fleet: nothing is sent about them without it.
      maxVehicles: this.hasGps ? pl.maxVehicles ?? undefined : undefined,
      maxDrivers: this.hasGps ? pl.maxDrivers ?? undefined : undefined,
      maxBranches: pl.maxBranches ?? undefined,
      maxGpsDevices: this.hasGps ? pl.maxGpsDevices ?? undefined : undefined,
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
      // B4: Default Branch is derived from Head Office when the admin didn't type one explicitly.
      // The FormControl still exists for backfill of older forms, but the input is no longer rendered.
      defaultBranchName: o.defaultBranchName?.trim() || o.headOfficeName?.trim() || undefined,
      headOfficeName: o.headOfficeName?.trim() || undefined,
      defaultDepartments: o.defaultDepartments?.trim() || undefined,
      billingContactName: bill.billingContactName?.trim() || undefined,
      billingEmail: bill.billingEmail?.trim() || undefined,
      billingAddress: bill.billingAddress?.trim() || undefined,
      companyTRN: bill.companyTRN?.trim() || undefined,
      gpsProviderName: this.hasGps ? bill.gpsProviderName?.trim() || undefined : undefined
    };
  }
}
