import { Component, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, FormControl, ValidationErrors, Validators } from '@angular/forms';
import { map } from 'rxjs/operators';
import { ActivatedRoute, Router } from '@angular/router';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { forkJoin, Observable, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { PlanCatalog, PlanCard, PlanVersion, SUBSCRIPTION_PERMISSIONS, TenantSubscription } from '../../../core/subscription/subscription.models';
import { formatMoney, formatDay, CYCLE_LABEL, statusToken } from '../../../core/subscription/subscription.util';
import { CompanySwitchConfirmService } from '../../../core/services/company-switch-confirm.service';
import { LookupService } from '../../../core/services/lookup.service';
import { UserService } from '../../../core/services/user.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import {
  COMPANY_BILLING_ADDRESS_MAX,
  COMPANY_BILLING_CONTACT_NAME_MAX,
  COMPANY_BILLING_EMAIL_MAX,
  COMPANY_TRN_MAX,
  COMPANY_INTERNAL_NOTES_MAX,
  COMPANY_LEGAL_NAME_MAX,
  COMPANY_TRADE_LICENSE_MAX,
  DEFAULT_COUNTRY,
  DEFAULT_CURRENCY,
  ALWAYS_ON_MODULE_CODES,
  DEFAULT_TENANT_MODULE_CODES,
  MODULE_ICONS,
  PREMIUM_ALERT_MODULE_CODES,
  TenantAdminInfo,
  TenantDetail,
  TenantModuleDefinition,
  UpdateTenantCompanyRecordPayload,
  CompanyFeature,
  CompanyLicense,
  RoleSummary,
  MenuCatalog,
  applyPlanDefaults,
  isAlertModule,
  isFleetIncluded,
  isValidCompanyPhone,
  tenantDisplayCode,
  tenantPlanMeta,
  withProductRules,
  AuditEventListItem,
  PLATFORM_TENANT_ID,
  TenantAdminPasswordResetMode,
  TenantAdminPasswordResetResult
} from '../../../core/models/platform.model';
import { CompanyUserSummary } from '../../../core/models/user.model';
import { DEFAULT_TIME_ZONE } from '../../../core/constants/time-zone.constants';
import { MatSlideToggleChange } from '@angular/material/slide-toggle';
import { ReasonDialogConfig, ReasonDialogResult } from '../../subscriptions/dialogs/reason-dialog.component';

const OPTIONAL_HTTP_URL = /^(https?:\/\/)?([\w-]+\.)+[\w-]{2,}(\/\S*)?$/i;

function optionalHttpUrlValidator() {
  return (control: { value: unknown }) => {
    const v = String(control.value ?? '').trim();
    if (!v) return null;
    return OPTIONAL_HTTP_URL.test(v) ? null : { url: true };
  };
}

function atLeastOneModuleValidator() {
  return (control: { value: unknown }) => {
    const codes = control.value;
    return Array.isArray(codes) && codes.length > 0 ? null : { required: true };
  };
}

@Component({
  standalone: false,
  selector: 'app-tenant-detail',
  templateUrl: './tenant-detail.component.html',
  styleUrls: ['./tenant-detail.component.scss']
})
export class TenantDetailComponent implements OnInit {
  loading = true;
  saving = false;
  resettingPassword = false;
  featuresLoading = false;
  activityError = false;
  tenantId?: number;
  tenant?: TenantDetail;
  modules: TenantModuleDefinition[] = [];
  features: CompanyFeature[] = [];
  license: CompanyLicense | null = null;
  userSummary: CompanyUserSummary | null = null;
  companyRoles: RoleSummary[] = [];
  permissionCatalogCount = 0;
  permissionCategories: string[] = [];
  menuModuleCount = 0;
  menuItemCount = 0;
  menuTopLabels: string[] = [];
  recentActivity: AuditEventListItem[] = [];
  adminInfo?: TenantAdminInfo | null;
  /** Configuration | Limits. */
  activeTab: 'configuration' | 'limits' = 'configuration';
  /** M3: per-part save result banner. */
  saveBanner: string | null = null;
  /** 1 when the company has a subscription (any status but Pending); else license presence drives KPI. */
  subscriptionCount = 0;
  /** The company's subscription, loaded from the subscription API. */
  subscription: TenantSubscription | null = null;
  /** The plan catalog (GET /platform/plans). */
  catalog: PlanCatalog | null = null;
  /** The plan version the company is on (from the catalog). */
  companyPlanVersion: PlanVersion | null = null;
  /** Module codes the form started with, for dirty-checking (H4). */
  private moduleBaseline = new Set<string>();

  readonly moduleIcons = MODULE_ICONS;
  countries: string[] = [];
  currencies: string[] = [];
  timezones: string[] = [];
  private countryCurrencies = new Map<string, string>();
  private countryTimeZones = new Map<string, string>();
  countrySearch = '';
  currencySearch = '';
  readonly tenantDisplayCode = tenantDisplayCode;
  readonly tenantPlanMeta = tenantPlanMeta;

  form;

  constructor(
    private fb: FormBuilder,
    private route: ActivatedRoute,
    private router: Router,
    private platform: PlatformService,
    private users: UserService,
    private lookup: LookupService,
    private toast: UiToastService,
    private auth: AuthService,
    private companySwitchConfirm: CompanySwitchConfirmService,
    private subscriptions: SubscriptionApiService
  ) {
    this.form = this.fb.group({
      name: ['', [Validators.required, Validators.maxLength(200)]],
      moduleCodes: new FormControl<string[]>([...DEFAULT_TENANT_MODULE_CODES], atLeastOneModuleValidator()),
      // Limits are shown read-only: they belong to the subscription and are changed on Subscriptions.
      maxUsers: [null as number | null],
      maxVehicles: [null as number | null],
      maxDrivers: [null as number | null],
      maxBranches: [null as number | null],
      maxGpsDevices: [1 as number | null],
      website: ['', optionalHttpUrlValidator()],
      supportEmail: ['', Validators.email],
      country: [DEFAULT_COUNTRY],
      currencyCode: [DEFAULT_CURRENCY],
      timeZone: [DEFAULT_TIME_ZONE],
      // The company record. Only platform staff are sent these values.
      legalName: ['', Validators.maxLength(COMPANY_LEGAL_NAME_MAX)],
      tradeLicenseNumber: ['', Validators.maxLength(COMPANY_TRADE_LICENSE_MAX)],
      companyPhone: ['', (control: AbstractControl): ValidationErrors | null => this.companyPhoneError(control.value)],
      internalNotes: ['', Validators.maxLength(COMPANY_INTERNAL_NOTES_MAX)],
      // Billing details (TenantBilling). Sent only when one of these four changes.
      billingContactName: ['', Validators.maxLength(COMPANY_BILLING_CONTACT_NAME_MAX)],
      billingEmail: ['', [Validators.maxLength(COMPANY_BILLING_EMAIL_MAX),
        (control: AbstractControl): ValidationErrors | null => this.billingEmailError(control.value)]],
      billingAddress: ['', Validators.maxLength(COMPANY_BILLING_ADDRESS_MAX)],
      companyTRN: ['', Validators.maxLength(COMPANY_TRN_MAX)]
    });
  }

  readonly internalNotesMax = COMPANY_INTERNAL_NOTES_MAX;
  readonly billingContactNameMax = COMPANY_BILLING_CONTACT_NAME_MAX;
  readonly billingEmailMax = COMPANY_BILLING_EMAIL_MAX;
  readonly billingAddressMax = COMPANY_BILLING_ADDRESS_MAX;
  readonly companyTrnMax = COMPANY_TRN_MAX;

  /**
   * Digits only, as the company's own Settings page requires. A number that was already saved in
   * another shape is left alone until someone changes it, so it never blocks saving other fields.
   */
  private companyPhoneError(value: unknown): ValidationErrors | null {
    if (isValidCompanyPhone(value)) return null;
    return String(value ?? '').trim() === (this.tenant?.companyPhone ?? '').trim() ? null : { pattern: true };
  }

  /**
   * A billing email that was already saved is left alone (the server never validated it at Add Company).
   * A newly typed value must be a valid address, or blank.
   */
  private billingEmailError(value: unknown): ValidationErrors | null {
    const v = String(value ?? '').trim();
    if (!v) return null; // blank is fine
    // Simple email pattern — matches the server's FluentValidation EmailAddress rule.
    if (/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v)) return null;
    // If it's exactly the saved value, let it through (bad email already in DB).
    return v === (this.tenant?.billingEmail ?? '').trim() ? null : { email: true };
  }

  private companyRecord(source: {
    legalName?: string | null;
    tradeLicenseNumber?: string | null;
    companyPhone?: string | null;
    internalNotes?: string | null;
    billingContactName?: string | null;
    billingEmail?: string | null;
    billingAddress?: string | null;
    companyTRN?: string | null;
  }): UpdateTenantCompanyRecordPayload {
    const clean = (value: string | null | undefined) => value?.trim() || null;
    const payload: UpdateTenantCompanyRecordPayload = {
      legalName: clean(source.legalName),
      tradeLicenseNumber: clean(source.tradeLicenseNumber),
      companyPhone: clean(source.companyPhone),
      internalNotes: clean(source.internalNotes)
    };
    // Add billing only when one of the four billing values changed (flat comparison, not nested object).
    if (this.billingChanged(source)) {
      payload.billing = {
        billingContactName: clean(source.billingContactName),
        billingEmail: clean(source.billingEmail),
        billingAddress: clean(source.billingAddress),
        companyTRN: clean(source.companyTRN)
      };
    }
    return payload;
  }

  /** Compare the four billing values one by one against what was loaded. */
  private billingChanged(source: {
    billingContactName?: string | null;
    billingEmail?: string | null;
    billingAddress?: string | null;
    companyTRN?: string | null;
  }): boolean {
    const clean = (v: string | null | undefined) => v?.trim() || null;
    const t = this.tenant;
    return clean(source.billingContactName) !== clean(t?.billingContactName)
      || clean(source.billingEmail) !== clean(t?.billingEmail)
      || clean(source.billingAddress) !== clean(t?.billingAddress)
      || clean(source.companyTRN) !== clean(t?.companyTRN);
  }

  private companyRecordChanged(record: UpdateTenantCompanyRecordPayload): boolean {
    const saved = this.companyRecord(this.tenant ?? {});
    // Compare the four base fields.
    if (record.legalName !== saved.legalName
      || record.tradeLicenseNumber !== saved.tradeLicenseNumber
      || record.companyPhone !== saved.companyPhone
      || record.internalNotes !== saved.internalNotes) return true;
    // Billing changed is detected by its presence in the payload.
    return !!record.billing;
  }

  /** Route opens with View; mutations require Manage. */
  get canManage(): boolean {
    return this.auth.hasPermission('Platform.Tenants.Manage');
  }

  // Shortcut links on this page are hidden when the user cannot open the target.
  // Each mirrors the permission the target needs (its API, not only its route data).
  // Module Management uses canManage (its API needs Platform.Tenants.Manage); Feature Management needs only Tenants.View.

  /** Users screen: UsersController needs Platform.Users.View. */
  get canOpenUsers(): boolean {
    return this.auth.hasPermission('Platform.Users.View');
  }

  /** Departments screen: route and API need Platform.Departments.Manage. */
  get canOpenDepartments(): boolean {
    return this.auth.hasPermission('Platform.Departments.Manage');
  }

  /** Drivers screen: Driver.View. */
  get canOpenDrivers(): boolean {
    return this.auth.hasPermission('Driver.View');
  }

  /** Vehicles screen: Vehicle.View. */
  get canOpenVehicles(): boolean {
    return this.auth.hasPermission('Vehicle.View');
  }

  /** Audit Center: every PlatformAuditController endpoint needs Platform.Audit.View. */
  get canOpenAudit(): boolean {
    return this.auth.hasPermission('Platform.Audit.View');
  }

  /** Subscriptions screens: Platform.Subscriptions.View. */
  get canOpenSubscriptions(): boolean {
    return this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.view);
  }

  /** True opt-in TenantFeatures only (GPS add-ons etc.) — never module-legacy duplicates. */
  private static readonly GPS_ADDON_KEYS = new Set([
    'geofencing',
    'speed-alerts',
    'route-playback'
  ]);

  private isRealAddOn(f: CompanyFeature): boolean {
    const key = (f.featureKey || '').toLowerCase();
    if (TenantDetailComponent.GPS_ADDON_KEYS.has(key)) return true;
    if (f.isAddOn === true) return true;
    return false;
  }

  get addonFeatures(): CompanyFeature[] {
    return this.features
      .filter(f => this.isRealAddOn(f))
      .sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0)
        || (a.displayName || a.name || '').localeCompare(b.displayName || b.name || ''));
  }

  get enabledFeatureCount(): number {
    return this.addonFeatures.filter(f => f.isEnabled).length;
  }

  get kpiDepartments(): number | null {
    if (!this.tenant && !this.userSummary) return null;
    return this.tenant?.departmentCount ?? this.userSummary?.departmentCount ?? 0;
  }

  get kpiDrivers(): number | null {
    if (!this.tenant && !this.userSummary) return null;
    return this.tenant?.activeDriverCount ?? this.userSummary?.drivers ?? 0;
  }

  get kpiVehicles(): number | null {
    if (!this.tenant) return null;
    return this.tenant.activeVehicleCount ?? 0;
  }

  get kpiModules(): number | null {
    if (!this.tenant) return null;
    const selected = new Set(
      (this.form.controls.moduleCodes.value ?? this.tenant.moduleCodes ?? []).map(c => c.toUpperCase())
    );
    return this.visibleModules.filter(m => this.isCoreModule(m.code) || selected.has(m.code.toUpperCase())).length;
  }

  /** Enableable, visible, released modules — excludes legacy / feature-governed / ComingSoon codes. */
  get visibleModules(): TenantModuleDefinition[] {
    return this.modules.filter(m =>
      m.visible !== false
      && m.isEnableable !== false
      && (m.status ?? 'Active').toLowerCase() === 'active');
  }

  moduleIcon(m: TenantModuleDefinition): string {
    return m.icon || this.moduleIcons[m.code] || 'extension';
  }

  isAlertChild(code: string): boolean {
    return (code || '').toUpperCase().startsWith('ALERT_');
  }

  isPremiumModule(code: string): boolean {
    return (PREMIUM_ALERT_MODULE_CODES as readonly string[]).includes((code || '').toUpperCase());
  }

  isModuleLocked(code: string): boolean {
    if (this.isCoreModule(code)) return true;
    const upper = (code || '').toUpperCase();
    // Fleet comes with GPS and with Rental; alerts mean nothing without GPS.
    if (upper === 'FLEET' && isFleetIncluded(this.form.controls.moduleCodes.value ?? [])) return true;
    if (isAlertModule(code) && !this.isModuleSelected('GPS')) return true;
    if (this.isAlertChild(code) && !this.isModuleSelected('ALERTS')) return true;
    if (this.isModulePlanLocked(code)) return true;
    // ALERTS is locked when an alert add-on child is on (unticking would cascade-remove it, server refuses).
    if (upper === 'ALERTS' && this.isAlertsLockedByAddOn()) return true;
    return false;
  }

  /** Why a module cannot be ticked or unticked here; null when it can. */
  moduleLockReason(code: string): string | null {
    if (!this.isModuleLocked(code)) return null;
    const upper = (code || '').toUpperCase();
    if (this.isCoreModule(code)) return 'Core module — always on';
    if (upper === 'FLEET' && isFleetIncluded(this.form.controls.moduleCodes.value ?? [])) return 'Included with GPS and Rental';
    if (isAlertModule(code) && !this.isModuleSelected('GPS')) return 'Alerts need GPS';
    if (this.isModulePlanLocked(code)) return `${this.modulePlanBadge(code)} — manage on Subscriptions > Entitlements`;
    if (upper === 'ALERTS') return 'An alert add-on is on. End it on Subscriptions first.';
    return 'Enable Fleet Alerts first';
  }

  get kpiFeatures(): number | null {
    if (this.loading) return null;
    return this.enabledFeatureCount;
  }

  get kpiSubscriptions(): number | null {
    if (this.loading) return null;
    if (this.subscriptionCount > 0) return this.subscriptionCount;
    return this.license ? 1 : 0;
  }

  setTab(tab: 'configuration' | 'limits'): void {
    this.activeTab = tab;
  }

  isActivityFailed(e: AuditEventListItem): boolean {
    return e.success === false
      || /fail|error|denied/i.test(e.eventKey || '')
      || /fail|error/i.test(e.severity || '');
  }

  copyLicenseKey(): void {
    const key = this.license?.subscriptionCode?.trim();
    if (!key) {
      this.toast.warning('No license key available for this company.');
      return;
    }
    void navigator.clipboard.writeText(key).then(
      () => this.toast.success('License key copied.'),
      () => this.toast.error('Could not copy license key.')
    );
  }

  ngOnInit(): void {
    const idParam = this.route.snapshot.paramMap.get('id');
    if (!idParam) {
      void this.router.navigate(['/platform/tenants']);
      return;
    }

    this.tenantId = Number(idParam);
    if (!Number.isFinite(this.tenantId) || this.tenantId <= 0) {
      this.toast.error('Invalid company id.');
      void this.router.navigate(['/platform/tenants']);
      return;
    }

    forkJoin({
      tenant: this.platform.getTenantById(this.tenantId),
      modules: this.platform.getModules(),
      features: this.platform.getCompanyFeatures(this.tenantId).pipe(
        catchError(() => of([] as CompanyFeature[]))
      ),
      license: this.platform.getCompanyLicense(this.tenantId).pipe(
        catchError(() => of(null as CompanyLicense | null))
      ),
      userSummary: this.users.getCompanySummary(this.tenantId).pipe(
        catchError(() => of(null as CompanyUserSummary | null))
      ),
      roles: this.platform.getRolesForTenant(this.tenantId).pipe(
        catchError(() => of([] as RoleSummary[]))
      ),
      permissions: this.platform.getPermissions().pipe(
        catchError(() => of([]))
      ),
      menuCatalog: this.platform.getMenuCatalog().pipe(
        catchError(() => of(null as MenuCatalog | null))
      ),
      recentActivity: this.platform.getRecentAuditEvents(this.tenantId, null, 20).pipe(
        catchError(() => {
          this.activityError = true;
          return of([] as AuditEventListItem[]);
        })
      ),
      subscription: this.subscriptions.getTenant(this.tenantId).pipe(
        catchError(() => of(null as TenantSubscription | null))
      ),
      catalog: this.subscriptions.getCatalog().pipe(
        catchError(() => of(null as PlanCatalog | null))
      ),
      countries: this.lookup.getCountryNames(),
      countryCurrencies: this.lookup.getCountryCurrencies(),
      countryTimeZones: this.lookup.getCountryTimeZones(),
      currencies: this.lookup.getCurrencyCodes(),
      timezones: this.lookup.getTimezoneIds()
    }).subscribe({
      next: ({ tenant, modules, features, license, userSummary, roles, permissions, menuCatalog, recentActivity, subscription, catalog, countries, countryCurrencies, countryTimeZones, currencies, timezones }) => {
        this.countries = countries;
        this.countryCurrencies = countryCurrencies;
        this.countryTimeZones = countryTimeZones;
        this.currencies = currencies;
        this.timezones = timezones;
        this.features = features ?? [];
        this.license = license;
        this.userSummary = userSummary;
        this.companyRoles = roles ?? [];
        this.recentActivity = recentActivity ?? [];
        this.subscription = subscription;
        this.catalog = catalog;
        this.subscriptionCount = subscription && subscription.status !== 'Pending' ? 1 : 0;
        this.resolvePlanVersion();
        this.permissionCatalogCount = permissions?.length ?? 0;
        this.permissionCategories = [...new Set(
          (permissions ?? [])
            .map(p => p.category)
            .filter((c): c is string => !!c && c.trim().length > 0)
        )].sort((a, b) => a.localeCompare(b));
        const menuModules = menuCatalog?.modules ?? [];
        this.menuModuleCount = menuModules.length;
        this.menuItemCount = menuModules.reduce((sum, m) => sum + (m.items?.length ?? 0), 0);
        this.menuTopLabels = menuModules
          .slice(0, 4)
          .map(m => m.displayName || m.name)
          .filter(Boolean);
        this.initForm(tenant, modules);
      },
      error: () => {
        this.loading = false;
        this.toast.error('Failed to load company.');
        void this.router.navigate(['/platform/tenants']);
      }
    });
  }

  private initForm(tenant: TenantDetail, modules: TenantModuleDefinition[]): void {
    this.tenant = tenant;
    this.modules = modules;
    this.adminInfo = tenant.adminInfo;
    // A company saved without a country or currency opens on a matching pair, never a mixed one.
    const country = tenant.country ?? DEFAULT_COUNTRY;
    this.form.patchValue({
      name: tenant.name,
      moduleCodes: (() => {
        if (tenant.moduleCodes?.length) return this.withAlwaysOn([...tenant.moduleCodes]);
        // A company with no module rows starts from the plan version modules, not the hardcoded defaults.
        if (this.companyPlanVersion) return this.withAlwaysOn([...this.companyPlanVersion.modules]);
        return this.withAlwaysOn([...DEFAULT_TENANT_MODULE_CODES]);
      })(),
      maxUsers: tenant.maxUsers ?? null,
      maxVehicles: tenant.maxVehicles ?? null,
      maxDrivers: tenant.maxDrivers ?? null,
      maxBranches: tenant.maxBranches ?? null,
      maxGpsDevices: tenant.maxGpsDevices ?? null,
      website: tenant.website ?? '',
      supportEmail: tenant.supportEmail ?? '',
      country,
      currencyCode: tenant.currencyCode ?? this.countryCurrencies.get(country) ?? DEFAULT_CURRENCY,
      timeZone: tenant.timeZone ?? DEFAULT_TIME_ZONE,
      legalName: tenant.legalName ?? '',
      tradeLicenseNumber: tenant.tradeLicenseNumber ?? '',
      companyPhone: tenant.companyPhone ?? '',
      internalNotes: tenant.internalNotes ?? '',
      billingContactName: tenant.billingContactName ?? '',
      billingEmail: tenant.billingEmail ?? '',
      billingAddress: tenant.billingAddress ?? '',
      companyTRN: tenant.companyTRN ?? ''
    });
    if (this.canManage) {
      this.form.enable({ emitEvent: false });
    } else {
      this.form.disable({ emitEvent: false });
    }
    this.form.markAsPristine();
    this.takeModuleBaseline();
    this.loading = false;
  }

  reset(): void {
    if (!this.tenantId) return;
    this.loading = true;
    this.platform.getTenantById(this.tenantId).subscribe({
      next: tenant => {
        this.initForm(tenant, this.modules);
        this.loading = false;
      },
      error: () => { this.loading = false; }
    });
  }

  isCoreModule(code: string): boolean {
    return (ALWAYS_ON_MODULE_CODES as readonly string[]).includes((code || '').toUpperCase());
  }

  private withAlwaysOn(codes: string[]): string[] {
    return withProductRules(codes);
  }

  toggleModule(code: string): void {
    if (!this.canManage || this.isModuleLocked(code)) return;
    const control = this.form.controls.moduleCodes;
    const current = control.value ?? [];
    let next = current.includes(code)
      ? current.filter(c => c !== code)
      : [...current, code];
    // Children depend on ALERTS; the backend re-adds the parent if any child stays selected.
    if (code.toUpperCase() === 'ALERTS' && current.includes(code)) {
      next = next.filter(c => !this.isAlertChild(c));
    }
    control.setValue(this.withAlwaysOn(next));
    control.markAsDirty();
  }

  isModuleSelected(code: string): boolean {
    if (this.isCoreModule(code)) return true;
    return (this.form.controls.moduleCodes.value ?? []).includes(code);
  }

  get featureGroups(): { category: string; features: CompanyFeature[] }[] {
    const map = new Map<string, CompanyFeature[]>();
    for (const f of this.addonFeatures) {
      const category = f.category || f.moduleKey || 'General';
      const list = map.get(category) ?? [];
      list.push(f);
      map.set(category, list);
    }
    return [...map.entries()]
      .map(([category, features]) => ({
        category,
        features: [...features].sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0))
      }))
      .sort((a, b) => a.category.localeCompare(b.category));
  }

  /** Category row is Enabled when at least one real feature in the group is on. */
  isFeatureCategoryEnabled(group: { features: CompanyFeature[] }): boolean {
    return group.features.some(f => f.isEnabled);
  }

  isAddonEnabled(f: CompanyFeature): boolean {
    return !!f.isEnabled;
  }

  featureCategoryIcon(category: string): string {
    const key = (category || '').trim().toLowerCase();
    const map: Record<string, string> = {
      administration: 'admin_panel_settings',
      admin: 'admin_panel_settings',
      'gps add-ons': 'extension',
      addons: 'extension',
      'add-ons': 'extension',
      bookings: 'event_note',
      booking: 'event_note',
      crm: 'handshake',
      customers: 'people',
      customer: 'people',
      drivers: 'badge',
      driver: 'badge',
      financial: 'payments',
      finance: 'payments',
      fleet: 'local_shipping',
      gps: 'my_location',
      tracking: 'my_location',
      maintenance: 'build',
      reports: 'assessment',
      analytics: 'insights',
      travel: 'flight_takeoff',
      trips: 'map',
      trip: 'map',
      vehicles: 'directions_car',
      vehicle: 'directions_car',
      fuel: 'local_gas_station',
      ai: 'smart_toy',
      whatsapp: 'chat',
      website: 'language',
      security: 'security',
      platform: 'settings_applications',
      general: 'extension'
    };
    return map[key] || 'extension';
  }

  /** Whether any of the five branding fields changed from what was loaded. */
  private brandingChanged(): boolean {
    const v = this.form.getRawValue();
    const t = this.tenant;
    if (!t) return true;
    return (v.website?.trim() || null) !== (t.website?.trim() || null)
      || (v.supportEmail?.trim() || null) !== (t.supportEmail?.trim() || null)
      || (v.country || null) !== (t.country || null)
      || (v.currencyCode?.trim()?.toUpperCase() || null) !== (t.currencyCode?.trim()?.toUpperCase() || null)
      || (v.timeZone || null) !== (t.timeZone || null);
  }

  /** Whether the tenant name changed from what was loaded. */
  private nameChanged(): boolean {
    const v = this.form.getRawValue();
    return (v.name?.trim() ?? '') !== (this.tenant?.name ?? '');
  }

  submit(): void {
    if (!this.canManage) {
      this.toast.error('You do not have permission to update companies.');
      return;
    }
    if (this.form.invalid || !this.tenantId) {
      this.form.markAllAsTouched();
      this.toast.error('Please fix validation errors before saving.');
      return;
    }
    if (this.saving) return;
    this.saveBanner = null;

    const v = this.form.getRawValue();
    const record = this.companyRecord(v);
    const recordChanged = this.companyRecordChanged(record);
    const nameOrModulesChanged = this.nameChanged() || this.moduleCodesChanged;
    const brandingDirty = this.brandingChanged();

    if (!recordChanged && !nameOrModulesChanged && !brandingDirty) {
      this.toast.warning('No changes to save.');
      return;
    }

    this.saving = true;
    const id = this.tenantId;

    const calls: Record<string, Observable<{ part: string; ok: boolean; message?: string }>> = {};

    if (recordChanged) {
      calls['record'] = this.platform.updateTenantCompanyRecord(id, record).pipe(
        map(() => ({ part: 'Company record', ok: true as boolean })),
        catchError((err: unknown) => of({ part: 'Company record', ok: false as boolean, message: apiErrorMessage(err, 'Not saved.') }))
      );
    }

    if (nameOrModulesChanged) {
      const payload: { name: string; moduleCodes?: string[] } = { name: v.name!.trim() };
      if (this.moduleCodesChanged) payload.moduleCodes = v.moduleCodes ?? [];
      calls['tenant'] = this.platform.updateTenant(id, payload).pipe(
        map(() => ({ part: 'Name and modules', ok: true as boolean })),
        catchError((err: unknown) => of({ part: 'Name and modules', ok: false as boolean, message: apiErrorMessage(err, 'Not saved.') }))
      );
    }

    if (brandingDirty) {
      calls['branding'] = this.platform.updateTenantBranding(id, {
        website: v.website?.trim() || null,
        supportEmail: v.supportEmail?.trim() || null,
        country: v.country || null,
        currencyCode: v.currencyCode?.trim()?.toUpperCase() || null,
        timeZone: v.timeZone || null
      }).pipe(
        map(() => ({ part: 'Contact & locale', ok: true as boolean })),
        catchError((err: unknown) => of({ part: 'Contact & locale', ok: false as boolean, message: apiErrorMessage(err, 'Not saved.') }))
      );
    }

    forkJoin(calls).subscribe({
      next: (results) => {
        this.saving = false;
        const parts = Object.values(results);
        const saved = parts.filter(p => p.ok);
        const failed = parts.filter(p => !p.ok);

        if (failed.length === 0) {
          this.toast.success('Company updated.');
          this.saveBanner = null;
          this.reset();
        } else {
          const lines: string[] = [];
          if (saved.length) lines.push(`Saved: ${saved.map(p => p.part).join(', ')}.`);
          lines.push(`Not saved: ${failed.map(p => `${p.part} — ${p.message}`).join('; ')}`);
          this.saveBanner = lines.join(' ');
          if (saved.length) {
            // Reload, then put the failed parts' typed values back.
            const failedValues = this.captureFailedValues(failed, v);
            this.reloadAndRestore(failedValues);
          }
        }
      }
    });
  }

  /** Capture the typed values for the parts that failed so we can restore them after reload. */
  private captureFailedValues(
    failed: { part: string }[],
    v: ReturnType<typeof this.form.getRawValue>
  ): Partial<ReturnType<typeof this.form.getRawValue>> {
    const result: Record<string, unknown> = {};
    const failedParts = new Set(failed.map(f => f.part));
    if (failedParts.has('Company record')) {
      result['legalName'] = v.legalName;
      result['tradeLicenseNumber'] = v.tradeLicenseNumber;
      result['companyPhone'] = v.companyPhone;
      result['internalNotes'] = v.internalNotes;
      result['billingContactName'] = v.billingContactName;
      result['billingEmail'] = v.billingEmail;
      result['billingAddress'] = v.billingAddress;
      result['companyTRN'] = v.companyTRN;
    }
    if (failedParts.has('Name and modules')) {
      result['name'] = v.name;
      result['moduleCodes'] = v.moduleCodes;
    }
    if (failedParts.has('Contact & locale')) {
      result['website'] = v.website;
      result['supportEmail'] = v.supportEmail;
      result['country'] = v.country;
      result['currencyCode'] = v.currencyCode;
      result['timeZone'] = v.timeZone;
    }
    return result as Partial<ReturnType<typeof this.form.getRawValue>>;
  }

  /** Reload the tenant, then patch back the failed values and mark them dirty. */
  private reloadAndRestore(failedValues: Record<string, unknown>): void {
    if (!this.tenantId) return;
    this.loading = true;
    this.platform.getTenantById(this.tenantId).subscribe({
      next: tenant => {
        this.initForm(tenant, this.modules);
        // Put the typed values back into the failed controls and mark them dirty.
        const keys = Object.keys(failedValues) as (keyof typeof failedValues)[];
        for (const key of keys) {
          const control = (this.form.controls as Record<string, AbstractControl>)[key];
          if (control) {
            control.setValue(failedValues[key]);
            control.markAsDirty();
          }
        }
        this.loading = false;
      },
      error: () => { this.loading = false; }
    });
  }

  get filteredCountries(): string[] {
    const query = this.countrySearch.trim().toLowerCase();
    if (!query) return this.countries;
    return this.countries.filter(c => c.toLowerCase().includes(query));
  }

  get filteredCurrencies(): string[] {
    const query = this.currencySearch.trim().toLowerCase();
    if (!query) return this.currencies;
    return this.currencies.filter(c => c.toLowerCase().includes(query));
  }

  clearCountrySearch(): void {
    this.countrySearch = '';
  }

  clearCurrencySearch(): void {
    this.currencySearch = '';
  }

  /** The user picked another country: bring in its default currency and time zone (both can still be changed afterwards). */
  onCountryChange(): void {
    const country = this.form.controls.country.value;
    const code = country ? this.countryCurrencies.get(country) : undefined;
    if (code) {
      if (!this.currencies.includes(code)) this.currencies = [...this.currencies, code];
      // A leftover currency filter would hide the newly selected option.
      this.currencySearch = '';
      this.form.controls.currencyCode.setValue(code);
      this.form.controls.currencyCode.markAsDirty();
    }

    const timeZone = country ? this.countryTimeZones.get(country) : undefined;
    if (timeZone) {
      if (!this.timezones.includes(timeZone)) this.timezones = [...this.timezones, timeZone];
      this.form.controls.timeZone.setValue(timeZone);
      this.form.controls.timeZone.markAsDirty();
    }
  }

  /** Real subscription price from the loaded TenantSubscription, using shared helpers. */
  get priceLine(): string | null {
    const sub = this.subscription;
    if (!sub?.plan) return null;
    const p = sub.plan;
    const d = sub.dates;
    const parts: string[] = [];
    // Amount and cycle
    parts.push(formatMoney(p.recurringAmount, p.currencyCode) + ' / ' + (CYCLE_LABEL[p.billingCycle] ?? p.billingCycle));
    // Vehicles or flat
    if (p.pricingModel === 'PerUnit' && p.licensedUnits) {
      parts.push(`for ${p.licensedUnits} vehicles`);
    } else if (p.pricingModel === 'Flat') {
      parts.push('flat price');
    }
    // Plan name + version
    parts.push(`${p.planName ?? ''} v${p.planVersion ?? ''}`.trim());
    // Date / status
    const st = (sub.status ?? '').trim();
    const terminal = ['Pending', 'Cancelled', 'Expired', 'Terminated'];
    if (terminal.includes(st)) {
      parts.push(statusToken(st).label);
    } else if (st === 'Trial' && d?.trialEndsOn) {
      parts.push(`after the trial (trial ends ${formatDay(d.trialEndsOn, true)})`);
    } else if (d?.renewsOn) {
      parts.push(`renews ${formatDay(d.renewsOn, true)}`);
    } else if (d?.expiresOn) {
      parts.push(`ends ${formatDay(d.expiresOn, true)}, does not renew`);
    }
    return parts.join(' · ');
  }

  applyPlan(planName: string): void {
    if (!this.canManage) return;
    if (this.companyPlanVersion) {
      // Use the real plan version modules. Keep locked modules the company already has.
      const versionModules = [...this.companyPlanVersion.modules];
      const locked = (this.form.controls.moduleCodes.value ?? []).filter(c => this.isModulePlanLocked(c));
      this.form.patchValue({
        moduleCodes: this.withAlwaysOn([...new Set([...versionModules, ...locked])])
      });
    } else {
      // Fallback to hardcoded definitions.
      const def = applyPlanDefaults(planName);
      const premiumOptIns = (this.form.controls.moduleCodes.value ?? []).filter(c => this.isPremiumModule(c));
      this.form.patchValue({
        moduleCodes: this.withAlwaysOn([...new Set([...def.moduleCodes, ...premiumOptIns])])
      });
    }
    this.form.controls.moduleCodes.markAsDirty();
    this.toast.success(`Plan module defaults applied.`);
  }

  // ── Switch the company off / on ─────────────────────────────────────────────────────────

  /** Open dialog: true = switch on, false = switch off. Null when closed. */
  statusAsk: boolean | null = null;
  statusBusy = false;
  statusError: string | null = null;

  get isPlatformCompany(): boolean {
    return this.tenantId === PLATFORM_TENANT_ID;
  }

  /** The toggle never changes anything by itself: it opens the dialog and waits for a reason. */
  askStatus(event: MatSlideToggleChange): void {
    event.source.checked = !!this.tenant?.isActive;
    if (!this.canManage || !this.tenant) return;
    if (this.tenant.isActive && this.isPlatformCompany) return;
    this.statusError = null;
    this.statusAsk = !this.tenant.isActive;
  }

  get statusDialogConfig(): ReasonDialogConfig {
    const activate = !!this.statusAsk;
    return {
      title: activate ? `Switch on ${this.tenant?.name ?? 'company'}` : `Switch off ${this.tenant?.name ?? 'company'}`,
      context: this.tenant ? tenantDisplayCode(this.tenant) : null,
      confirmLabel: activate ? 'Switch on' : 'Switch off',
      danger: !activate,
      reasonPlaceholder: 'Why? Stored with your name in Audit Center',
      consequences: activate
        ? ['Its users can sign in again. Billing and the subscription are not changed.']
        : [
            'Its users can\'t sign in, and every request from them is refused, until it is switched on again.',
            'Billing and the subscription are not changed; GPS data keeps arriving.'
          ]
    };
  }

  closeStatusDialog(): void {
    if (!this.statusBusy) this.statusAsk = null;
  }

  confirmStatus(result: ReasonDialogResult): void {
    if (this.statusAsk === null || !this.tenantId || this.statusBusy) return;
    const activate = this.statusAsk;
    this.statusBusy = true;
    this.statusError = null;
    this.platform.setTenantStatus(this.tenantId, activate, result.reason).subscribe({
      next: () => {
        this.statusBusy = false;
        this.statusAsk = null;
        if (this.tenant) this.tenant = { ...this.tenant, isActive: activate };
        this.toast.success(activate ? 'Company switched on.' : 'Company switched off.');
      },
      error: (err: unknown) => {
        this.statusBusy = false;
        this.statusError = apiErrorMessage(err, 'The company could not be updated.');
      }
    });
  }

  // ── Reset the administrator's password ──────────────────────────────────────────────────

  resetAsk = false;
  resetError: string | null = null;
  /** The temporary password, shown once on this page until closed. Never stored anywhere else. */
  resetResult: TenantAdminPasswordResetResult | null = null;

  resetAdminPassword(): void {
    if (!this.canManage) {
      this.toast.error('You do not have permission to reset admin passwords.');
      return;
    }
    this.resetResult = null;
    this.resetError = null;
    this.resetAsk = true;
  }

  get resetDialogConfig(): ReasonDialogConfig {
    return {
      title: 'Reset administrator password',
      context: this.adminInfo ? `${this.adminInfo.fullName} · ${this.adminInfo.email}` : null,
      confirmLabel: 'Reset password',
      danger: true,
      hideReason: true,
      fields: [{
        key: 'mode',
        label: 'How',
        type: 'radio',
        required: true,
        value: 'Link',
        options: [
          { value: 'Link', label: 'Email a link to set a new password (72 hours)' },
          { value: 'TemporaryPassword', label: 'Create a temporary password and show it to me once' }
        ]
      }],
      consequences: [
        'Only this administrator is affected. Their current password stops working and they are signed out everywhere.',
        'The reset is recorded in Audit Center. No password is ever stored or logged.'
      ]
    };
  }

  closeResetDialog(): void {
    if (!this.resettingPassword) this.resetAsk = false;
  }

  confirmReset(result: ReasonDialogResult): void {
    if (!this.tenantId || this.resettingPassword) return;
    const mode = (result.values['mode'] === 'TemporaryPassword' ? 'TemporaryPassword' : 'Link') as TenantAdminPasswordResetMode;
    this.resettingPassword = true;
    this.resetError = null;
    this.platform.resetTenantAdminPassword(this.tenantId, mode).subscribe({
      next: reset => {
        this.resettingPassword = false;
        this.resetAsk = false;
        if (reset.temporaryPassword) {
          this.resetResult = reset;
        } else {
          this.toast.success(`A link to set a new password was emailed to ${reset.adminEmail}.`);
        }
      },
      error: (err: unknown) => {
        this.resettingPassword = false;
        this.resetError = apiErrorMessage(err, 'Password reset failed.');
      }
    });
  }

  copyTemporaryPassword(): void {
    const password = this.resetResult?.temporaryPassword;
    if (!password) return;
    void navigator.clipboard.writeText(password).then(
      () => this.toast.success('Temporary password copied.'),
      () => this.toast.error('Could not copy. Select it and copy by hand.')
    );
  }

  closeTemporaryPassword(): void {
    this.resetResult = null;
  }

  cancel(): void {
    void this.router.navigate(['/platform/tenants']);
  }

  // ── L3: Plan cards from real catalog ────────────────────────────────────────────────────────

  /** The plan name shown for this company (from subscription or stored field). */
  get activePlanName(): string {
    return this.subscription?.plan?.planName ?? this.tenant?.subscriptionPlan ?? '';
  }

  /** The planCode of the company's active subscription, if any. */
  private get activePlanCode(): string | null {
    return this.subscription?.plan?.planCode ?? null;
  }

  /** Published plan cards from the catalog, plus a fallback card for an archived/missing plan. */
  get planCards(): { name: string; description: string; active: boolean; archived: boolean }[] {
    const cards: { name: string; description: string; active: boolean; archived: boolean }[] = [];
    const activeName = this.activePlanName;
    const activeCode = this.activePlanCode;
    let activeFound = false;

    if (this.catalog) {
      for (const plan of this.catalog.plans) {
        if (!plan.current) continue; // only published plans
        const isActive = activeCode ? plan.planCode === activeCode : plan.planName === activeName;
        if (isActive) activeFound = true;
        cards.push({
          name: plan.planName ?? plan.planCode,
          description: plan.description ?? '',
          active: isActive,
          archived: false
        });
      }
    }

    // If the company's plan is not among published cards, add a read-only card for it.
    if (!activeFound && activeName) {
      cards.push({
        name: activeName,
        description: 'This plan is no longer published',
        active: true,
        archived: true
      });
    }

    return cards;
  }

  // ── H4: Module plan lock + real plan defaults ──────────────────────────────────────────────

  /** Find the plan version the company is on from the catalog. */
  private resolvePlanVersion(): void {
    this.companyPlanVersion = null;
    if (!this.catalog || !this.subscription) return;
    const planCode = this.subscription.plan?.planCode;
    const versionId = this.subscription.plan?.planVersionId;
    if (!planCode) return;
    const card = this.catalog.plans.find(p => p.planCode === planCode);
    if (!card) return;
    const all = [card.current, ...card.olderVersions].filter((v): v is PlanVersion => !!v);
    this.companyPlanVersion = all.find(v => v.id === versionId)
      ?? all.find(v => v.version === this.subscription!.plan?.planVersion)
      ?? card.current
      ?? null;
  }

  /** Module codes that the catalog says are assignable by the server. */
  private get catalogModuleOptions(): Set<string> {
    if (!this.catalog) return new Set();
    return new Set(this.catalog.moduleOptions.map(m => m.code.toUpperCase()));
  }

  /** Whether a module is outside the plan and should be locked on Edit. */
  isModulePlanLocked(code: string): boolean {
    const upper = (code || '').toUpperCase();
    if (!this.companyPlanVersion) return false; // no version → server guard only
    const options = this.catalogModuleOptions;
    if (!options.has(upper)) return false; // not in assignable list → keep today's behaviour
    const planModules = new Set(this.companyPlanVersion.modules.map(m => m.toUpperCase()));
    return !planModules.has(upper);
  }

  /** Badge text for a plan-locked module. */
  modulePlanBadge(code: string): string | null {
    if (!this.isModulePlanLocked(code)) return null;
    if (!this.companyPlanVersion) return null;
    const addOns = new Set(this.companyPlanVersion.addOnModules.map(m => m.toUpperCase()));
    return addOns.has((code || '').toUpperCase()) ? 'Add-on' : 'Not in plan';
  }

  /** Whether ALERTS is locked because an alert add-on child is on. */
  isAlertsLockedByAddOn(): boolean {
    if (!this.companyPlanVersion) return false;
    const addOns = new Set(this.companyPlanVersion.addOnModules.map(m => m.toUpperCase()));
    const selected = new Set((this.form.controls.moduleCodes.value ?? []).map(c => c.toUpperCase()));
    return [...addOns].some(c => c.startsWith('ALERT_') && selected.has(c));
  }

  /** Whether the module codes have changed from what was loaded. */
  get moduleCodesChanged(): boolean {
    const current = new Set((this.form.controls.moduleCodes.value ?? []).map(c => c.toUpperCase()));
    if (current.size !== this.moduleBaseline.size) return true;
    for (const c of current) {
      if (!this.moduleBaseline.has(c)) return true;
    }
    return false;
  }

  private takeModuleBaseline(): void {
    this.moduleBaseline = new Set(
      (this.form.controls.moduleCodes.value ?? []).map(c => c.toUpperCase())
    );
  }

  // --- M4: shortcut links ask before switching the global company ---

  /** Build an absolute URL for an anchor's href so Ctrl/Cmd/middle-click still opens a new tab. */
  shortcutHref(commands: any[], extras?: Record<string, string | number>): string {
    const tree = this.router.createUrlTree(commands, {
      queryParams: { tenantId: this.tenantId, ...extras }
    });
    return this.router.serializeUrl(tree);
  }

  /**
   * Handle a plain left-click on a shortcut link: ask the user before switching the header company.
   * Ctrl, Cmd and middle-click fall through to the browser's normal new-tab behaviour.
   */
  navigateShortcut(event: MouseEvent, commands: any[], extras?: Record<string, string | number>): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
    event.preventDefault();
    if (!this.tenantId || !this.tenant) return;
    void this.companySwitchConfirm.openIn(
      { id: this.tenantId, name: this.tenant.name },
      commands,
      extras
    );
  }
}
