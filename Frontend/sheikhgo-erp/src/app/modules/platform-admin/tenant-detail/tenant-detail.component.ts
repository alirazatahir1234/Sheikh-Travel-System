import { Component, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, FormControl, ValidationErrors, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { UiConfirmService } from '../../../shared/components/ui/confirm-dialog/ui-confirm.service';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { LookupService } from '../../../core/services/lookup.service';
import { UserService } from '../../../core/services/user.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import {
  DEFAULT_CURRENCY,
  ALWAYS_ON_MODULE_CODES,
  DEFAULT_TENANT_MODULE_CODES,
  MODULE_ICONS,
  PREMIUM_ALERT_MODULE_CODES,
  PLAN_DEFINITIONS,
  TENANT_PLAN_TIERS,
  TENANT_TYPES,
  TenantAdminInfo,
  TenantDetail,
  TenantModuleDefinition,
  CompanyFeature,
  CompanyLicense,
  RoleSummary,
  MenuCatalog,
  applyPlanDefaults,
  formatCurrency,
  planYearlyAmount,
  tenantDisplayCode,
  tenantPlanMeta,
  AuditEventListItem,
  Branch,
  Department,
  TenantDomain,
  normalizeBranch,
  branchStatusLabel
} from '../../../core/models/platform.model';
import { CompanyUserSummary } from '../../../core/models/user.model';
import { DEFAULT_TIME_ZONE } from '../../../core/constants/time-zone.constants';

const OPTIONAL_HTTP_URL = /^(https?:\/\/)?([\w-]+\.)+[\w-]{2,}(\/\S*)?$/i;

function optionalHttpUrlValidator() {
  return (control: { value: unknown }) => {
    const v = String(control.value ?? '').trim();
    if (!v) return null;
    return OPTIONAL_HTTP_URL.test(v) ? null : { url: true };
  };
}

/** Value must be empty or one of the loaded lookup options (country / currency / timezone). */
function inListValidator(options: () => string[]) {
  return (control: AbstractControl): ValidationErrors | null => {
    const v = String(control.value ?? '').trim();
    const list = options();
    if (!v || !list.length) return null;
    const needle = v.toLowerCase();
    return list.some(o => typeof o === 'string' && o.toLowerCase() === needle) ? null : { notInList: true };
  };
}

function passwordsMatchValidator(group: AbstractControl): ValidationErrors | null {
  const a = group.get('password')?.value ?? '';
  const b = group.get('confirm')?.value ?? '';
  return a && b && a !== b ? { mismatch: true } : null;
}

export type CompanyTab = 'overview' | 'profile' | 'plan' | 'limits' | 'addons' | 'domains';
const COMPANY_TABS: readonly CompanyTab[] = ['overview', 'profile', 'plan', 'limits', 'addons', 'domains'];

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
  /** Tab is mirrored in ?tab= so links like /platform/tenants/5?tab=limits deep-link. */
  activeTab: CompanyTab = 'overview';
  readonly tabs: { id: CompanyTab; label: string; icon: string }[] = [
    { id: 'overview', label: 'Overview', icon: 'space_dashboard' },
    { id: 'profile', label: 'Profile & locale', icon: 'badge' },
    { id: 'plan', label: 'Plan & modules', icon: 'layers' },
    { id: 'limits', label: 'Limits & devices', icon: 'straighten' },
    { id: 'addons', label: 'Add-ons', icon: 'extension' },
    { id: 'domains', label: 'Domains', icon: 'language' }
  ];
  branches: Branch[] = [];
  departments: Department[] = [];
  readonly branchStatusLabel = branchStatusLabel;
  /** Hide the platform's own read-audit rows (every visit to this page writes one). */
  hideSystemReads = true;
  passwordDrawerOpen = false;
  readonly passwordForm;
  /** 1 when the company has a subscription (any status but Pending); else license presence drives KPI. */
  subscriptionCount = 0;

  readonly planTiers = TENANT_PLAN_TIERS;
  readonly tenantTypes = TENANT_TYPES;
  suspendOpen = false;
  actAsOpen = false;
  statusBusy = false;

  // ---------- Custom domains ----------
  domains: TenantDomain[] = [];
  domainsLoading = false;
  domainsUnavailable = false;
  newDomain = '';
  addingDomain = false;
  domainBusyId: number | null = null;
  /** Where companies point their CNAME: the host this ERP is served from. */
  readonly cnameTarget = typeof window !== 'undefined' ? window.location.hostname : '';
  readonly planDefinitions = PLAN_DEFINITIONS;
  readonly moduleIcons = MODULE_ICONS;
  countries: string[] = [];
  currencies: string[] = [];
  timezones: string[] = [];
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
    private tenantContext: TenantContextService,
    private subscriptions: SubscriptionApiService,
    private confirm: UiConfirmService
  ) {
    this.passwordForm = this.fb.group({
      password: ['', [Validators.required, Validators.minLength(8)]],
      confirm: ['', Validators.required]
    }, { validators: passwordsMatchValidator });
    this.form = this.fb.group({
      name: ['', [Validators.required, Validators.maxLength(200)]],
      subscriptionPlan: ['Enterprise', Validators.required],
      isActive: [true],
      moduleCodes: new FormControl<string[]>([...DEFAULT_TENANT_MODULE_CODES], atLeastOneModuleValidator()),
      maxUsers: [null as number | null, Validators.min(0)],
      maxVehicles: [null as number | null, Validators.min(0)],
      maxDrivers: [null as number | null, Validators.min(0)],
      maxBranches: [null as number | null, Validators.min(0)],
      // Licensed devices: drives the yearly price (per device) and caps tracker registration.
      maxGpsDevices: [1 as number | null, Validators.min(1)],
      website: ['', optionalHttpUrlValidator()],
      supportEmail: ['', Validators.email],
      tenantType: [''],
      industryType: ['', Validators.maxLength(100)],
      country: ['United Arab Emirates', inListValidator(() => this.countries)],
      currencyCode: [DEFAULT_CURRENCY, inListValidator(() => this.currencies)],
      timeZone: [DEFAULT_TIME_ZONE, inListValidator(() => this.timezones)]
    });
  }

  /** Read-only support view of one of this company's users; never SheikhGo's own company (id 1). */
  get canActAs(): boolean {
    return !!this.tenantId && this.tenantId !== 1 && this.auth.hasPermission('Platform.Tenants.Impersonate');
  }

  /** Route opens with View; mutations require Manage. */
  get canManage(): boolean {
    return this.auth.hasPermission('Platform.Tenants.Manage');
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

  get kpiEmployees(): number | null {
    if (!this.userSummary && !this.tenant) return null;
    return this.userSummary?.totalUsers ?? this.tenant?.activeUserCount ?? 0;
  }

  get kpiDepartments(): number | null {
    if (!this.tenant && !this.userSummary) return null;
    return this.tenant?.departmentCount ?? this.userSummary?.departmentCount ?? 0;
  }

  get kpiUsers(): number | null {
    if (!this.userSummary && !this.tenant) return null;
    return this.userSummary?.totalUsers ?? this.tenant?.activeUserCount ?? 0;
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
    return this.isCoreModule(code) || (this.isAlertChild(code) && !this.isModuleSelected('ALERTS'));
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

  /** No dedicated integrations API — show 0 until one exists (never invent). */
  get kpiIntegrations(): number | null {
    if (this.loading) return null;
    return 0;
  }

  /** UI label: Starter plan shown as Basic to match configuration mock. */
  planUiLabel(planName: string): string {
    return planName === 'Starter' ? 'Basic' : planName;
  }

  setTab(tab: CompanyTab): void {
    this.activeTab = tab;
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { tab: tab === 'overview' ? null : tab },
      queryParamsHandling: 'merge',
      replaceUrl: true
    });
  }

  /** Which tab owns a form control — used to badge tabs that hold validation errors. */
  tabHasErrors(tab: CompanyTab): boolean {
    const byTab: Partial<Record<CompanyTab, string[]>> = {
      profile: ['name', 'tenantType', 'industryType', 'website', 'supportEmail', 'country', 'currencyCode', 'timeZone'],
      plan: ['subscriptionPlan', 'moduleCodes'],
      limits: ['maxUsers', 'maxVehicles', 'maxDrivers', 'maxBranches', 'maxGpsDevices']
    };
    return (byTab[tab] ?? []).some(k => this.form.get(k)?.invalid);
  }

  get visibleActivity(): AuditEventListItem[] {
    const rows = this.hideSystemReads
      ? this.recentActivity.filter(e => !/^platform\.cross_tenant\.read$/i.test(e.eventKey || ''))
      : this.recentActivity;
    return rows.slice(0, 8);
  }

  get hiddenReadCount(): number {
    return this.recentActivity.filter(e => /^platform\.cross_tenant\.read$/i.test(e.eventKey || '')).length;
  }

  activityLabel(e: AuditEventListItem): string {
    if (e.displayName?.trim()) return e.displayName;
    const key = e.eventKey || e.action || 'event';
    return key.split('.').map(p => p.replace(/_/g, ' ')).join(' › ');
  }

  /** Product modules only — ALERT_* children render in their own group. */
  get productModules(): TenantModuleDefinition[] {
    return this.visibleModules.filter(m => !this.isAlertChild(m.code));
  }

  get alertModules(): TenantModuleDefinition[] {
    return this.visibleModules.filter(m => this.isAlertChild(m.code));
  }

  get selectedAlertCount(): number {
    return this.alertModules.filter(m => this.isModuleSelected(m.code)).length;
  }

  usagePct(used: number | null | undefined, max: number | null | undefined): number {
    if (!max || max <= 0) return 0;
    return Math.min(100, Math.round(((used ?? 0) / max) * 100));
  }

  meterClass(pct: number): string {
    if (pct >= 95) return 'oc-meter__fill--danger';
    if (pct >= 80) return 'oc-meter__fill--warn';
    return '';
  }

  get capacityRows(): { label: string; used: number | null | undefined; max: number | null | undefined }[] {
    const t = this.tenant;
    return [
      { label: 'Users', used: this.kpiUsers, max: t?.maxUsers },
      { label: 'Drivers', used: this.kpiDrivers, max: t?.maxDrivers },
      { label: 'Vehicles', used: this.kpiVehicles, max: t?.maxVehicles },
      { label: 'Branches', used: this.branches.length, max: t?.maxBranches },
      { label: 'GPS devices', used: this.license?.usedGpsDevices, max: t?.maxGpsDevices }
    ];
  }

  trackByLabel(_: number, row: { label: string }): string {
    return row.label;
  }

  get activeBranchCount(): number {
    return this.branches.filter(b => b.isActive).length;
  }

  departmentsOf(branchId: number): number {
    return this.departments.filter(d => d.branchId === branchId).length;
  }

  get unassignedDepartmentCount(): number {
    return this.departments.filter(d => d.branchId == null).length;
  }

  get initials(): string {
    const name = this.tenant?.name ?? '';
    return name.split(/\s+/).slice(0, 2).map(w => w[0]?.toUpperCase() ?? '').join('') || '?';
  }

  get licenseDaysLeft(): number | null {
    const end = this.license?.endDate;
    if (!end) return null;
    return Math.ceil((new Date(end).getTime() - Date.now()) / 86_400_000);
  }

  /** Suspend opens the reason drawer; activate asks once. Both go through the audited status endpoint. */
  async toggleStatus(): Promise<void> {
    if (!this.canManage || !this.tenant) return;
    if (this.form.dirty) {
      const ok = await this.confirm.open({
        variant: 'warning',
        title: 'Unsaved changes',
        message: 'Save or discard your edits first — changing the status reloads the company.',
        confirmText: 'Discard edits and continue'
      });
      if (!ok) return;
    }
    if (this.tenant.isActive) {
      this.suspendOpen = true;
      return;
    }
    const ok = await this.confirm.open({
      variant: 'info',
      title: `Re-activate ${this.tenant.name}?`,
      message: 'Users can sign in again straight away.',
      confirmText: 'Re-activate'
    });
    if (ok) this.applyStatus(true, null);
  }

  onSuspendConfirmed(reason: string): void {
    this.applyStatus(false, reason);
  }

  private applyStatus(activate: boolean, reason: string | null): void {
    if (!this.tenantId || this.statusBusy) return;
    this.statusBusy = true;
    this.platform.setTenantStatus(this.tenantId, activate, reason).subscribe({
      next: () => {
        this.statusBusy = false;
        this.suspendOpen = false;
        this.toast.success(activate ? 'Company re-activated.' : 'Company suspended.');
        this.reset();
      },
      error: (err: unknown) => {
        this.statusBusy = false;
        this.toast.error(apiErrorMessage(err, 'Status change failed.'));
      }
    });
  }

  async discard(): Promise<void> {
    if (!this.form.dirty) return;
    const ok = await this.confirm.open({
      variant: 'warning',
      title: 'Discard changes?',
      message: 'All unsaved edits on this company will be lost.',
      confirmText: 'Discard'
    });
    if (ok) this.reset();
  }

  openPasswordDrawer(): void {
    this.passwordForm.reset();
    this.passwordDrawerOpen = true;
  }

  isActivityFailed(e: AuditEventListItem): boolean {
    return e.success === false
      || /fail|error|denied/i.test(e.eventKey || '')
      || /fail|error/i.test(e.severity || '');
  }

  loadDomains(): void {
    if (!this.tenantId) return;
    this.domainsLoading = true;
    this.platform.getTenantDomains(this.tenantId).subscribe({
      next: rows => {
        this.domains = rows ?? [];
        this.domainsUnavailable = false;
        this.domainsLoading = false;
      },
      error: () => {
        // Older API without the domains endpoints: say so instead of an empty list.
        this.domains = [];
        this.domainsUnavailable = true;
        this.domainsLoading = false;
      }
    });
  }

  addDomain(event?: Event): void {
    event?.preventDefault();
    const host = this.newDomain.trim();
    if (!this.tenantId || !host || this.addingDomain) return;
    this.addingDomain = true;
    this.platform.addTenantDomain(this.tenantId, host).subscribe({
      next: row => {
        this.addingDomain = false;
        this.newDomain = '';
        this.domains = [...this.domains, row];
        this.toast.success('Domain added. Publish the TXT record below, then press Verify.');
      },
      error: (err: unknown) => {
        this.addingDomain = false;
        this.toast.error(apiErrorMessage(err, 'Could not add the domain.'));
      }
    });
  }

  verifyDomain(d: TenantDomain): void {
    if (!this.tenantId || this.domainBusyId != null) return;
    this.domainBusyId = d.id;
    this.platform.verifyTenantDomain(this.tenantId, d.id).subscribe({
      next: row => {
        this.domainBusyId = null;
        this.domains = this.domains.map(x => (x.id === row.id ? row : x));
        if (row.status === 'Verified') this.toast.success(`${row.hostname} verified.`);
        else this.toast.warning(row.lastCheckError || 'Not verified yet — DNS changes can take a few minutes.');
      },
      error: (err: unknown) => {
        this.domainBusyId = null;
        this.toast.error(apiErrorMessage(err, 'Verification failed.'));
      }
    });
  }

  makePrimary(d: TenantDomain): void {
    if (!this.tenantId || this.domainBusyId != null) return;
    this.domainBusyId = d.id;
    this.platform.setPrimaryTenantDomain(this.tenantId, d.id).subscribe({
      next: () => {
        this.domainBusyId = null;
        this.domains = this.domains.map(x => ({ ...x, isPrimary: x.id === d.id }));
        this.toast.success(`${d.hostname} is now the primary domain.`);
      },
      error: (err: unknown) => {
        this.domainBusyId = null;
        this.toast.error(apiErrorMessage(err, 'Could not change the primary domain.'));
      }
    });
  }

  async removeDomain(d: TenantDomain): Promise<void> {
    if (!this.tenantId || this.domainBusyId != null) return;
    const ok = await this.confirm.confirmDelete(
      d.status === 'Verified'
        ? `Remove ${d.hostname}? Users signing in through it will land on the default SheikhGo address instead.`
        : `Remove ${d.hostname}?`,
      'Remove domain'
    );
    if (!ok) return;
    this.domainBusyId = d.id;
    this.platform.removeTenantDomain(this.tenantId, d.id).subscribe({
      next: () => {
        this.domainBusyId = null;
        this.domains = this.domains.filter(x => x.id !== d.id);
        this.toast.success('Domain removed.');
      },
      error: (err: unknown) => {
        this.domainBusyId = null;
        this.toast.error(apiErrorMessage(err, 'Could not remove the domain.'));
      }
    });
  }

  copyText(text: string, what: string): void {
    void navigator.clipboard.writeText(text).then(
      () => this.toast.success(`${what} copied.`),
      () => this.toast.error('Could not copy to the clipboard.')
    );
  }

  domainPill(d: TenantDomain): string {
    return d.status === 'Verified' ? 'oc-pill--ok' : d.status === 'Failed' ? 'oc-pill--danger' : 'oc-pill--warn';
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

    const tabParam = this.route.snapshot.queryParamMap.get('tab') as CompanyTab | null;
    if (tabParam && COMPANY_TABS.includes(tabParam)) this.activeTab = tabParam;

    this.tenantContext.selectTenantById(this.tenantId);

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
        catchError(() => of(null))
      ),
      branches: this.platform.getBranchesForTenant(this.tenantId).pipe(
        catchError(() => of([] as Branch[]))
      ),
      departments: this.platform.getDepartmentsForTenant(this.tenantId).pipe(
        catchError(() => of([] as Department[]))
      ),
      countries: this.lookup.getCountryNames(),
      currencies: this.lookup.getCurrencyCodes(),
      timezones: this.lookup.getTimezoneIds()
    }).subscribe({
      next: ({ tenant, modules, features, license, userSummary, roles, permissions, menuCatalog, recentActivity, subscription, branches, departments, countries, currencies, timezones }) => {
        this.loadDomains();
        this.branches = (branches ?? []).map(normalizeBranch);
        this.departments = departments ?? [];
        this.countries = countries;
        this.currencies = currencies;
        this.timezones = timezones;
        this.features = features ?? [];
        this.license = license;
        this.userSummary = userSummary;
        this.companyRoles = roles ?? [];
        this.recentActivity = recentActivity ?? [];
        this.subscriptionCount = subscription && subscription.status !== 'Pending' ? 1 : 0;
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
    this.form.patchValue({
      name: tenant.name,
      subscriptionPlan: tenant.subscriptionPlan ?? 'Enterprise',
      isActive: tenant.isActive,
      moduleCodes: (() => {
        const codes = tenant.moduleCodes?.length ? [...tenant.moduleCodes] : [...DEFAULT_TENANT_MODULE_CODES];
        return this.withAlwaysOn(codes);
      })(),
      maxUsers: tenant.maxUsers ?? null,
      maxVehicles: tenant.maxVehicles ?? null,
      maxDrivers: tenant.maxDrivers ?? null,
      maxBranches: tenant.maxBranches ?? null,
      maxGpsDevices: tenant.maxGpsDevices ?? null,
      website: tenant.website ?? '',
      supportEmail: tenant.supportEmail ?? '',
      tenantType: tenant.tenantType ?? '',
      industryType: tenant.industryType ?? '',
      country: tenant.country ?? 'United Arab Emirates',
      currencyCode: tenant.currencyCode ?? DEFAULT_CURRENCY,
      timeZone: tenant.timeZone ?? DEFAULT_TIME_ZONE
    });
    if (this.canManage) {
      this.form.enable({ emitEvent: false });
    } else {
      this.form.disable({ emitEvent: false });
    }
    this.form.markAsPristine();
    this.form.markAsUntouched();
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
    const next = [...codes];
    for (const c of ALWAYS_ON_MODULE_CODES) {
      if (!next.some(x => x.toUpperCase() === c)) next.push(c);
    }
    return next;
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

  submit(): void {
    if (!this.canManage) {
      this.toast.error('You do not have permission to update companies.');
      return;
    }
    if (this.form.invalid || !this.tenantId) {
      this.form.markAllAsTouched();
      const bad = this.tabs.find(t => this.tabHasErrors(t.id));
      if (bad && bad.id !== this.activeTab) this.setTab(bad.id);
      this.toast.error('Please fix validation errors before saving.');
      return;
    }
    if (this.saving) return;

    const v = this.form.getRawValue();
    this.saving = true;

    forkJoin({
      tenant: this.platform.updateTenant(this.tenantId, {
        name: v.name!.trim(),
        subscriptionPlan: v.subscriptionPlan,
        isActive: !!v.isActive,
        moduleCodes: v.moduleCodes ?? [],
        maxUsers: v.maxUsers,
        maxVehicles: v.maxVehicles,
        maxDrivers: v.maxDrivers,
        maxBranches: v.maxBranches,
        maxGpsDevices: v.maxGpsDevices
      }),
      branding: this.platform.updateTenantBranding(this.tenantId, {
        website: v.website?.trim() || null,
        supportEmail: v.supportEmail?.trim() || null,
        country: v.country || null,
        currencyCode: v.currencyCode?.trim()?.toUpperCase() || null,
        timeZone: v.timeZone || null,
        // '' clears on the server; the controls always hold a string here.
        tenantType: (v.tenantType ?? '').trim(),
        industryType: (v.industryType ?? '').trim()
      })
    }).subscribe({
      next: () => {
        this.saving = false;
        this.toast.success('Company updated.');
        this.reset();
      },
      error: (err: unknown) => {
        this.saving = false;
        this.toast.error(apiErrorMessage(err, 'Save failed.'));
      }
    });
  }

  planDef(planName: string) {
    return this.planDefinitions[planName] ?? this.planDefinitions['Enterprise'];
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

  selectPlan(planName: string): void {
    if (!this.canManage) return;
    this.form.controls.subscriptionPlan.setValue(planName);
    this.form.markAsDirty();
  }

  /** Live monthly price for the plan + licensed vehicles currently in the form. */
  get yearlyPriceLabel(): string {
    const plan = this.form.controls.subscriptionPlan.value;
    const devices = this.form.controls.maxGpsDevices.value;
    const def = applyPlanDefaults(plan ?? 'Enterprise');
    const count = Math.max(1, Math.floor(devices ?? 1));
    const monthly = def.monthlyPricePerVehicleUsd * count + def.platformFeeMonthlyUsd;
    const yearly = planYearlyAmount(plan, count);
    return `${formatCurrency(def.monthlyPricePerVehicleUsd, 'USD')}/veh × ${count}`
      + (def.platformFeeMonthlyUsd ? ` + ${formatCurrency(def.platformFeeMonthlyUsd, 'USD')} fee` : '')
      + ` = ${formatCurrency(monthly, 'USD')}/mo`
      + ` · annual ${formatCurrency(yearly, 'USD')} (15% off)`;
  }

  applyPlan(planName: string): void {
    if (!this.canManage) return;
    const def = applyPlanDefaults(planName);
    const premiumOptIns = (this.form.controls.moduleCodes.value ?? []).filter(c => this.isPremiumModule(c));
    this.form.patchValue({
      maxUsers: def.quotas.maxUsers,
      maxVehicles: def.quotas.maxVehicles,
      maxDrivers: def.quotas.maxDrivers,
      maxBranches: def.quotas.maxBranches,
      // Keep licensed devices — they are what the company pays for; the plan only changes the per-device price.
      maxGpsDevices: this.form.controls.maxGpsDevices.value ?? def.quotas.maxGpsDevices,
      moduleCodes: this.withAlwaysOn([...new Set([...def.moduleCodes, ...premiumOptIns])])
    });
    this.form.markAsDirty();
    this.toast.success(`${planName} plan defaults applied.`);
  }

  /** Masked drawer form (password + confirm) — replaces the old window.prompt(), which echoed the password in clear text. */
  resetAdminPassword(): void {
    if (!this.canManage) {
      this.toast.error('You do not have permission to reset admin passwords.');
      return;
    }
    if (this.passwordForm.invalid || !this.tenantId) {
      this.passwordForm.markAllAsTouched();
      return;
    }
    const password = this.passwordForm.controls.password.value ?? '';
    this.resettingPassword = true;
    this.platform.resetTenantAdminPassword(this.tenantId, password).subscribe({
      next: () => {
        this.resettingPassword = false;
        this.passwordDrawerOpen = false;
        this.passwordForm.reset();
        this.toast.success('Admin password reset. Share it with the admin through a secure channel.');
      },
      error: (err: unknown) => {
        this.resettingPassword = false;
        this.toast.error(apiErrorMessage(err, 'Password reset failed.'));
      }
    });
  }

  cancel(): void {
    void this.router.navigate(['/platform/tenants']);
  }
}
