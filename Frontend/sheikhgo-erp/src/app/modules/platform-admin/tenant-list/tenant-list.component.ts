import { Component, OnInit, ViewChild } from '@angular/core';
import { Router } from '@angular/router';
import { MatDialog } from '@angular/material/dialog';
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
import { DeleteCompanyDialogComponent, DeleteCompanyDialogData } from './delete-company-dialog.component';
import { PurgeCompanyDialogComponent, PurgeCompanyDialogData } from './purge-company-dialog.component';

/** Permanent delete of an archived company (SUPER_ADMIN, platform token only). */
const TENANTS_DELETE_PERMISSION = 'Platform.Tenants.Delete';

/** The SheikhGo operator company. The server refuses to archive or delete it. */
const PLATFORM_TENANT_ID = 1;

interface TenantFilters {
  search: string;
  status: string;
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
  @ViewChild(MatPaginator) paginator?: MatPaginator;

  loading = true;
  tenants: Tenant[] = [];
  modules: TenantModuleDefinition[] = [];
  selectedIds = new Set<number>();
  selectedRow: Tenant | null = null;
  /** True while the "Archived" status filter is showing the archived companies. */
  showingDeleted = false;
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
    status: 'all',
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
    private dialog: MatDialog
  ) {
    this.dataSource.filterPredicate = (tenant, raw) => this.matchesFilters(tenant, raw);
    this.canViewSubscriptions = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.view);
    this.displayedColumns = this.canViewSubscriptions
      ? ['select', 'tenant', 'type', 'country', 'modules', 'plan', 'subscription', 'usage', 'health', 'actions']
      : ['select', 'tenant', 'type', 'country', 'modules', 'plan', 'usage', 'health', 'actions'];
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
    this.showingDeleted = this.filters.status === 'deleted';
    forkJoin({
      tenants: this.platform.getTenants(this.showingDeleted),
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
        setTimeout(() => { if (this.paginator) this.dataSource.paginator = this.paginator; });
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

  /** Archived companies are a separate list on the server, so switching to or from them reloads. */
  onStatusChange(): void {
    if ((this.filters.status === 'deleted') !== this.showingDeleted) this.load();
    else this.applyFilters();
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

    if (f.status === 'active' && !tenant.isActive) return false;
    if (f.status === 'inactive' && tenant.isActive) return false;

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
    if (this.showingDeleted) {
      this.toast.warning('Restore this company to open it.');
      return;
    }
    void this.router.navigate(['/platform/tenants', tenant.id]);
  }

  setActionRow(tenant: Tenant): void {
    this.selectedRow = tenant;
  }

  toggleActive(tenant: Tenant): void {
    if (!this.canManage) {
      this.toast.error('You do not have permission to update companies.');
      return;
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

  canDelete(tenant: Tenant | null): boolean {
    return this.canManage && !!tenant && tenant.id !== PLATFORM_TENANT_ID;
  }

  deleteCompany(tenant: Tenant): void {
    if (!this.canDelete(tenant)) return;
    this.dialog
      .open<DeleteCompanyDialogComponent, DeleteCompanyDialogData, string>(DeleteCompanyDialogComponent, {
        width: '440px',
        data: { name: tenant.name }
      })
      .afterClosed()
      .subscribe(confirmName => {
        if (!confirmName) return;
        this.platform.deleteTenant(tenant.id, confirmName).subscribe({
          next: () => {
            this.toast.success('Company archived.');
            this.load();
          },
          error: (err) => this.toast.error(apiErrorMessage(err, 'Archive failed.'))
        });
      });
  }

  /** Status shown on the archived list. */
  deletionLabel(tenant: Tenant): string {
    switch (tenant.deletionState) {
      case 'Deleting': return 'Deleting…';
      case 'Failed': return 'Delete failed';
      case 'Deleted': return 'Deleted';
      default: return 'Archived';
    }
  }

  /** Only while nothing has been removed yet. */
  canRestore(tenant: Tenant | null): boolean {
    return this.canManage && !!tenant && (tenant.deletionState ?? 'Archived') === 'Archived';
  }

  canPurge(tenant: Tenant | null): boolean {
    return !!tenant && tenant.id !== PLATFORM_TENANT_ID
      && this.auth.hasPermission(TENANTS_DELETE_PERMISSION)
      && (tenant.deletionState === 'Archived' || tenant.deletionState === 'Failed');
  }

  purgeCompany(tenant: Tenant): void {
    if (!this.canPurge(tenant)) return;
    this.dialog
      .open<PurgeCompanyDialogComponent, PurgeCompanyDialogData, string>(PurgeCompanyDialogComponent, {
        width: '560px',
        data: { id: tenant.id, name: tenant.name }
      })
      .afterClosed()
      .subscribe(confirmName => {
        if (!confirmName) return;
        this.platform.purgeTenant(tenant.id, confirmName).subscribe({
          next: () => {
            this.toast.success('Permanent delete started. It runs in the background; refresh to see when it is done.');
            this.load();
          },
          error: (err) => this.toast.error(apiErrorMessage(err, 'Permanent delete failed to start.'))
        });
      });
  }

  restoreCompany(tenant: Tenant): void {
    if (!this.canRestore(tenant)) return;
    this.platform.restoreTenant(tenant.id).subscribe({
      next: () => {
        this.toast.success('Company restored. It stays suspended until you activate it.');
        this.load();
      },
      error: (err) => this.toast.error(apiErrorMessage(err, 'Restore failed.'))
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

  private bulkSetActive(active: boolean): void {
    if (!this.canManage) {
      this.toast.error('You do not have permission to update companies.');
      return;
    }
    const targets = this.tenants.filter(t => this.selectedIds.has(t.id) && t.isActive !== active);
    if (!targets.length) {
      this.toast.warning('No companies selected for this action.');
      return;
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

  planFor(tenant: Tenant): TenantPlanMeta {
    return tenantPlanMeta(tenant.subscriptionPlan);
  }

  formatRevenue(value?: number | null): string {
    return formatCurrency(value);
  }
}
