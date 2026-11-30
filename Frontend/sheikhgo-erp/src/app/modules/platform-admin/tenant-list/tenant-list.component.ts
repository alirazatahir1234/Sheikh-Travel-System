import { Component, OnInit, ViewChild } from '@angular/core';
import { UiConfirmService } from '../../../shared/components/ui/confirm-dialog/ui-confirm.service';
import { Router } from '@angular/router';
import { MatPaginator } from '@angular/material/paginator';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { MatTableDataSource } from '@angular/material/table';
import { forkJoin, of } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { SUBSCRIPTION_PERMISSIONS, SubscriptionListRow } from '../../../core/subscription/subscription.models';
import { formatDay } from '../../../core/subscription/subscription.util';
import {
  Tenant,
  TenantHealthStatus,
  TenantManagementStats,
  TenantModuleDefinition,
  TENANT_PLAN_TIERS,
  TENANT_TYPES,
  formatCurrency,
  formatModuleBadge,
  normalizeTenantManagementStats,
  tenantDisplayCode,
  tenantHealthStatus,
  tenantModuleList,
  tenantPlanMeta,
  tenantUsageLabel,
  tenantUsagePercent,
  TenantPlanMeta
} from '../../../core/models/platform.model';
import { apiErrorMessage } from '../../../core/utils/api-error.util';

type HealthTab = 'all' | 'Healthy' | 'Trial Ending' | 'Expired' | 'Suspended';
type ListView = 'table' | 'grid';
const VIEW_KEY = 'sg.companies.view';

interface TenantFilters {
  search: string;
  status: HealthTab;
  country: string;
  tenantType: string;
  module: string;
  plan: string;
}

@Component({
  standalone: false,
  selector: 'app-tenant-list',
  templateUrl: './tenant-list.component.html',
  styleUrls: ['./tenant-list.component.scss']
})
export class TenantListComponent implements OnInit {
  /**
   * The paginator lives inside an *ngIf, so it is created after data loads and
   * re-created when filters empty/refill the list. A setter re-attaches it every
   * time; the old setTimeout attach left the range label stuck on "0 of 0".
   */
  paginator?: MatPaginator;
  @ViewChild(MatPaginator) set paginatorRef(p: MatPaginator | undefined) {
    this.paginator = p;
    if (p && this.dataSource.paginator !== p) this.dataSource.paginator = p;
  }

  readonly healthTabs: { id: HealthTab; label: string }[] = [
    { id: 'all', label: 'All' },
    { id: 'Healthy', label: 'Healthy' },
    { id: 'Trial Ending', label: 'Renewal due' },
    { id: 'Expired', label: 'Expired' },
    { id: 'Suspended', label: 'Suspended' }
  ];
  view: ListView = this.loadView();
  quickView: Tenant | null = null;
  quickViewOpen = false;

  loading = true;
  tenants: Tenant[] = [];
  modules: TenantModuleDefinition[] = [];
  selectedIds = new Set<number>();
  selectedRow: Tenant | null = null;
  stats: TenantManagementStats = {
    activeTenants: 0,
    activeUsers: 0,
    activeVehicles: 0,
    expiringPlans: 0,
    monthlyRevenue: 0,
    tenantsAddedThisMonth: 0
  };

  filters: TenantFilters = {
    search: '',
    status: 'all' as HealthTab,
    country: 'all',
    tenantType: 'all',
    module: 'all',
    plan: 'all'
  };

  dataSource = new MatTableDataSource<Tenant>([]);
  readonly pageSize = 10;
  /** The Subscription column (status, units, next key date) is shown to whoever may view subscriptions. */
  readonly canViewSubscriptions: boolean;
  readonly displayedColumns: string[];
  private subscriptionByTenant = new Map<number, SubscriptionListRow>();
  readonly planOptions = TENANT_PLAN_TIERS;
  readonly tenantTypeOptions = TENANT_TYPES;
  readonly tenantDisplayCode = tenantDisplayCode;
  readonly tenantPlanMeta = tenantPlanMeta;
  readonly tenantModuleList = tenantModuleList;
  readonly formatModuleBadge = formatModuleBadge;
  readonly tenantUsageLabel = tenantUsageLabel;
  readonly tenantUsagePercent = tenantUsagePercent;
  readonly tenantHealthStatus = tenantHealthStatus;
  readonly Math = Math;

  constructor(
    private platform: PlatformService,
    private auth: AuthService,
    private router: Router,
    private toast: UiToastService,
    private subscriptionApi: SubscriptionApiService,
    private confirm: UiConfirmService
  ) {
    this.dataSource.filterPredicate = (tenant, raw) => this.matchesFilters(tenant, raw);
    this.canViewSubscriptions = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.view);
    this.displayedColumns = this.canViewSubscriptions
      ? ['select', 'tenant', 'plan', 'subscription', 'fleet', 'usage', 'modules', 'country', 'health', 'actions']
      : ['select', 'tenant', 'plan', 'fleet', 'usage', 'modules', 'country', 'health', 'actions'];
  }

  subscriptionOf(tenant: Tenant): SubscriptionListRow | null {
    return this.subscriptionByTenant.get(tenant.id) ?? null;
  }

  /** "Suspends 2 Dec", "Next invoice 13 Dec": the date the Subscriptions page shows for this company. */
  subscriptionKeyDate(row: SubscriptionListRow): string {
    return row.keyDate ? `${row.keyDateLabel} ${formatDay(row.keyDate)}` : row.keyDateLabel;
  }

  /** List route allows View; mutations require Manage. */
  get canManage(): boolean {
    return this.auth.hasPermission('Platform.Tenants.Manage');
  }

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading = true;
    forkJoin({
      tenants: this.platform.getTenants(),
      stats: this.platform.getTenantManagementStats().pipe(
        catchError(() => of(null as TenantManagementStats | null))
      ),
      modules: this.platform.getModules().pipe(
        catchError(() => of([] as TenantModuleDefinition[]))
      ),
      subscriptions: this.canViewSubscriptions
        ? this.subscriptionApi.getPage().pipe(map(page => page.rows), catchError(() => of([] as SubscriptionListRow[])))
        : of([] as SubscriptionListRow[])
    }).subscribe({
      next: ({ tenants, stats, modules, subscriptions }) => {
        this.subscriptionByTenant = new Map(subscriptions.map(row => [row.tenantId, row]));
        this.tenants = tenants;
        this.stats = normalizeTenantManagementStats(
          (stats ?? undefined) as unknown as Record<string, unknown> | undefined
        );
        this.modules = modules;
        this.dataSource.data = tenants;
        this.applyFilters();
        this.loading = false;
      },
      error: (err) => {
        this.loading = false;
        this.toast.error(apiErrorMessage(err, 'Failed to load companies.'));
      }
    });
  }

  applyFilters(): void {
    this.dataSource.filter = JSON.stringify(this.filters);
    this.selectedIds.clear();
  }

  private matchesFilters(tenant: Tenant, raw: string): boolean {
    let f: TenantFilters;
    try { f = JSON.parse(raw) as TenantFilters; }
    catch { return true; }

    const q = f.search.trim().toLowerCase();
    if (q) {
      const haystack = [
        tenant.name,
        tenantDisplayCode(tenant),
        tenant.slug,
        tenant.country ?? '',
        tenant.tenantType ?? '',
        tenant.location ?? ''
      ].join(' ').toLowerCase();
      if (!haystack.includes(q)) return false;
    }

    if (f.status !== 'all' && tenantHealthStatus(tenant) !== f.status) return false;

    if (f.country !== 'all' && (tenant.country ?? '') !== f.country) return false;

    if (f.tenantType !== 'all' && (tenant.tenantType ?? '') !== f.tenantType) return false;

    if (f.plan !== 'all') {
      const plan = (tenant.subscriptionPlan ?? '').toLowerCase();
      if (!plan.includes(f.plan.toLowerCase())) return false;
    }

    if (f.module !== 'all') {
      const codes = tenantModuleList(tenant).map(c => c.toUpperCase());
      if (!codes.includes(f.module.toUpperCase())) return false;
    }

    return true;
  }

  countryOptions(): string[] {
    return [...new Set(this.tenants.map(t => t.country).filter((c): c is string => !!c?.trim()))].sort();
  }

  tenantGrowthPercent(): string {
    if (!this.stats.tenantsAddedThisMonth) return 'No new this month';
    if (!this.stats.activeTenants) return `${this.stats.tenantsAddedThisMonth} added this month`;
    const pct = Math.round((this.stats.tenantsAddedThisMonth / this.stats.activeTenants) * 100);
    return `+${pct}% this month`;
  }

  initials(name: string): string {
    return name.split(/\s+/).slice(0, 2).map(w => w[0]?.toUpperCase() ?? '').join('') || '?';
  }

  avatarColor(name: string): string {
    const palette = ['#166534', '#1d4ed8', '#7c3aed', '#b45309', '#be123c', '#0f766e'];
    let hash = 0;
    for (let i = 0; i < name.length; i++) hash = name.charCodeAt(i) + ((hash << 5) - hash);
    return palette[Math.abs(hash) % palette.length];
  }

  healthClass(health: TenantHealthStatus): string {
    switch (health) {
      case 'Healthy': return 'health-healthy';
      case 'Trial Ending': return 'health-trial';
      case 'Expired': return 'health-expired';
      default: return 'health-suspended';
    }
  }

  openAddTenant(): void {
    if (!this.canManage) {
      this.toast.error('You do not have permission to add companies.');
      return;
    }
    void this.router.navigate(['/platform/tenants/new']);
  }

  openTenant(tenant: Tenant): void {
    void this.router.navigate(['/platform/tenants', tenant.id]);
  }

  setActionRow(tenant: Tenant): void {
    this.selectedRow = tenant;
  }

  async toggleActive(tenant: Tenant): Promise<void> {
    if (!this.canManage) {
      this.toast.error('You do not have permission to update companies.');
      return;
    }
    if (tenant.isActive) {
      const ok = await this.confirm.open({
        variant: 'warning',
        title: `Suspend ${tenant.name}?`,
        message: 'All users of this company will be signed out and blocked from signing in. GPS data keeps recording. You can re-activate at any time.',
        confirmText: 'Suspend company'
      });
      if (!ok) return;
    }
    this.platform.updateTenant(tenant.id, {
      name: tenant.name,
      subscriptionPlan: tenant.subscriptionPlan ?? undefined,
      isActive: !tenant.isActive
    }).subscribe({
      next: () => {
        tenant.isActive = !tenant.isActive;
        this.dataSource.data = [...this.tenants];
        this.applyFilters();
        this.toast.success(tenant.isActive ? 'Company activated.' : 'Company suspended.');
      },
      error: (err) => this.toast.error(apiErrorMessage(err, 'Update failed.'))
    });
  }

  manageUsers(tenant?: Tenant | null): void {
    const id = tenant?.id ?? this.selectedRow?.id;
    void this.router.navigate(
      ['/users'],
      id != null ? { queryParams: { tenantId: id } } : undefined
    );
  }

  openBilling(tenant: Tenant): void {
    void this.router.navigate(['/platform/subscriptions', tenant.id, 'billing']);
  }

  openAuditLogs(tenant?: Tenant | null): void {
    const id = tenant?.id ?? this.selectedRow?.id;
    void this.router.navigate(
      ['/platform/audit-center'],
      id != null ? { queryParams: { tenantId: id } } : undefined
    );
  }

  isSelected(tenant: Tenant): boolean {
    return this.selectedIds.has(tenant.id);
  }

  isAllSelected(): boolean {
    const rows = this.dataSource.filteredData;
    return rows.length > 0 && rows.every(t => this.selectedIds.has(t.id));
  }

  isSomeSelected(): boolean {
    return this.selectedIds.size > 0 && !this.isAllSelected();
  }

  toggleRow(tenant: Tenant, checked: boolean): void {
    if (checked) this.selectedIds.add(tenant.id);
    else this.selectedIds.delete(tenant.id);
  }

  toggleAll(checked: boolean): void {
    this.selectedIds.clear();
    if (checked) this.dataSource.filteredData.forEach(t => this.selectedIds.add(t.id));
  }

  bulkActivate(): void {
    this.bulkSetActive(true);
  }

  bulkSuspend(): void {
    this.bulkSetActive(false);
  }

  private async bulkSetActive(active: boolean): Promise<void> {
    if (!this.canManage) {
      this.toast.error('You do not have permission to update companies.');
      return;
    }
    const targets = this.tenants.filter(t => this.selectedIds.has(t.id) && t.isActive !== active);
    if (!targets.length) {
      this.toast.warning(active ? 'Selected companies are already active.' : 'Selected companies are already suspended.');
      return;
    }
    if (!active) {
      const ok = await this.confirm.open({
        variant: 'warning',
        title: `Suspend ${targets.length} compan${targets.length === 1 ? 'y' : 'ies'}?`,
        message: targets.map(t => t.name).join(', ') + ' — their users will be blocked from signing in.',
        confirmText: 'Suspend'
      });
      if (!ok) return;
    }

    let done = 0;
    let failed = 0;
    targets.forEach(tenant => {
      this.platform.updateTenant(tenant.id, {
        name: tenant.name,
        subscriptionPlan: tenant.subscriptionPlan ?? undefined,
        isActive: active
      }).subscribe({
        next: () => {
          tenant.isActive = active;
          done++;
          if (done + failed === targets.length) this.finishBulk(done, failed, active);
        },
        error: () => {
          failed++;
          if (done + failed === targets.length) this.finishBulk(done, failed, active);
        }
      });
    });
  }

  private finishBulk(done: number, failed: number, active: boolean): void {
    this.dataSource.data = [...this.tenants];
    this.applyFilters();
    const action = active ? 'activated' : 'suspended';
    if (failed) {
      this.toast.error(`${done} company(ies) ${action}, ${failed} failed.`);
    } else {
      this.toast.success(`${done} company(ies) ${action}.`);
    }
  }

  exportCsv(): void {
    const rows = this.dataSource.filteredData;
    if (!rows.length) {
      this.toast.warning('No companies to export.');
      return;
    }
    const header = ['Code', 'Name', 'Type', 'Country', 'Modules', 'Plan', 'Usage', 'Health'];
    const lines = rows.map(t => [
      tenantDisplayCode(t),
      t.name,
      t.tenantType ?? '',
      t.country ?? '',
      tenantModuleList(t).join('; '),
      t.subscriptionPlan ?? '',
      tenantUsageLabel(t),
      tenantHealthStatus(t)
    ].map(v => `"${String(v).replace(/"/g, '""')}"`).join(','));
    const csv = [header.join(','), ...lines].join('\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'tenants.csv';
    a.click();
    URL.revokeObjectURL(url);
  }

  openOrganizationDesigner(tenant?: Tenant): void {
    if (tenant) {
      void this.router.navigate(['/platform/organization-designer'], { queryParams: { tenantId: tenant.id } });
    } else {
      void this.router.navigate(['/platform/organization-designer']);
    }
  }

  openAccessControl(tenant?: Tenant): void {
    if (tenant) {
      void this.router.navigate(['/platform/access-control'], { queryParams: { tenantId: tenant.id } });
    } else {
      void this.router.navigate(['/platform/access-control']);
    }
  }

  openModuleManagement(tenant?: Tenant): void {
    if (tenant) {
      void this.router.navigate(['/platform/module-management'], { queryParams: { tenantId: tenant.id } });
    } else {
      void this.router.navigate(['/platform/module-management']);
    }
  }

  openSubscriptionManagement(tenant?: Tenant): void {
    if (tenant) {
      void this.router.navigate(['/platform/subscriptions', tenant.id]);
    } else {
      void this.router.navigate(['/platform/subscriptions']);
    }
  }

  // ---------- Redesign helpers ----------

  setTab(tab: HealthTab): void {
    this.filters.status = tab;
    this.applyFilters();
  }

  readonly healthColors: Record<Exclude<HealthTab, 'all'>, string> = {
    'Healthy': '#0f766e',
    'Trial Ending': '#f59e0b',
    'Expired': '#e11d48',
    'Suspended': '#94a3b8'
  };

  /** Segments of the health roster bar — one per health state that has companies. */
  get rosterSegments(): { id: Exclude<HealthTab, 'all'>; label: string; count: number; color: string; pct: number }[] {
    const total = this.tenants.length || 1;
    return this.healthTabs
      .filter((t): t is { id: Exclude<HealthTab, 'all'>; label: string } => t.id !== 'all')
      .map(t => {
        const count = this.tabCount(t.id);
        return { id: t.id, label: t.label, count, color: this.healthColors[t.id], pct: (count / total) * 100 };
      });
  }

  toggleTab(tab: HealthTab): void {
    this.setTab(this.filters.status === tab ? 'all' : tab);
  }

  tabCount(tab: HealthTab): number {
    if (tab === 'all') return this.tenants.length;
    return this.tenants.filter(t => tenantHealthStatus(t) === tab).length;
  }

  get hasActiveFilters(): boolean {
    const f = this.filters;
    return !!f.search.trim() || f.country !== 'all' || f.tenantType !== 'all' || f.module !== 'all' || f.plan !== 'all';
  }

  clearFilters(): void {
    this.filters = { ...this.filters, search: '', country: 'all', tenantType: 'all', module: 'all', plan: 'all' };
    this.applyFilters();
  }

  setView(view: ListView): void {
    this.view = view;
    try { localStorage.setItem(VIEW_KEY, view); } catch { /* storage unavailable */ }
  }

  private loadView(): ListView {
    try { return localStorage.getItem(VIEW_KEY) === 'grid' ? 'grid' : 'table'; } catch { return 'table'; }
  }

  openQuickView(tenant: Tenant): void {
    this.quickView = tenant;
    this.quickViewOpen = true;
  }

  /** Row click opens the quick view, but not when the click came from a control inside the row. */
  onRowClick(tenant: Tenant, event: MouseEvent): void {
    const target = event.target as HTMLElement | null;
    if (target?.closest('button, a, input, mat-checkbox, .mat-mdc-checkbox')) return;
    this.openQuickView(tenant);
  }

  /** True for alert/event toggles that are stored alongside real modules (ALERT_*). */
  isAlertCode(code: string): boolean {
    const def = this.moduleDef(code);
    return code.toUpperCase().startsWith('ALERT_') || (def?.category ?? '').toLowerCase().includes('alert');
  }

  moduleName(code: string): string {
    const def = this.moduleDef(code);
    if (def) return def.displayName?.trim() || def.name;
    const known = formatModuleBadge(code);
    if (known !== code) return known;
    return code.replace(/^ALERT_/i, '').toLowerCase().split('_')
      .map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(' ');
  }

  productModules(tenant: Tenant): string[] {
    return tenantModuleList(tenant).filter(c => !this.isAlertCode(c));
  }

  alertModules(tenant: Tenant): string[] {
    return tenantModuleList(tenant).filter(c => this.isAlertCode(c));
  }

  moduleTooltip(tenant: Tenant): string {
    return this.productModules(tenant).map(c => this.moduleName(c)).join(', ');
  }

  fleetUsage(tenant: Tenant): { used: number; max: number | null; pct: number } {
    const used = tenant.activeVehicleCount ?? 0;
    const max = tenant.maxVehicles && tenant.maxVehicles > 0 ? tenant.maxVehicles : null;
    return { used, max, pct: max ? Math.min(100, Math.round((used / max) * 100)) : 0 };
  }

  meterClass(pct: number): string {
    if (pct >= 95) return 'oc-meter__fill--danger';
    if (pct >= 80) return 'oc-meter__fill--warn';
    return '';
  }

  healthPill(health: TenantHealthStatus): string {
    switch (health) {
      case 'Healthy': return 'oc-pill--ok';
      case 'Trial Ending': return 'oc-pill--warn';
      case 'Expired': return 'oc-pill--danger';
      default: return 'oc-pill--muted';
    }
  }

  healthLabel(health: TenantHealthStatus): string {
    return health === 'Trial Ending' ? 'Renewal due' : health;
  }

  openHierarchy(tenant: Tenant): void {
    void this.router.navigate(['/platform/organization-designer'], { queryParams: { tenantId: tenant.id } });
  }

  openBranches(tenant: Tenant): void {
    void this.router.navigate(['/platform/branches'], { queryParams: { tenantId: tenant.id } });
  }

  private moduleDef(code: string): TenantModuleDefinition | undefined {
    const c = code.toUpperCase();
    return this.modules.find(m => m.code.toUpperCase() === c || (m.legacyKeys ?? []).some(k => k.toUpperCase() === c));
  }

  planFor(tenant: Tenant): TenantPlanMeta {
    return tenantPlanMeta(tenant.subscriptionPlan);
  }

  formatRevenue(value?: number | null): string {
    return formatCurrency(value);
  }
}
