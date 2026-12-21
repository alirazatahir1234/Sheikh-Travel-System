import { Component, OnInit, ViewChild } from '@angular/core';
import { Router } from '@angular/router';
import { MatPaginator } from '@angular/material/paginator';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { MatTableDataSource } from '@angular/material/table';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { SUBSCRIPTION_PERMISSIONS, SubscriptionKpis, SubscriptionListRow } from '../../../core/subscription/subscription.models';
import { formatDay, formatReportingAmounts, STATUS_TOKENS, isSubscriptionStatus } from '../../../core/subscription/subscription.util';
import { toCsv, downloadText } from '../../subscriptions/shared/subscription-actions';
import { ReasonDialogConfig, ReasonDialogResult } from '../../subscriptions/dialogs/reason-dialog.component';
import {
  PLATFORM_TENANT_ID,
  Tenant,
  TenantManagementStats,
  TenantModuleDefinition,
  TENANT_PLAN_TIERS,
  TENANT_TYPES,
  TENANT_DELETION_TOKENS,
  TenantDeletionState,
  formatModuleBadge,
  normalizeTenantManagementStats,
  tenantDisplayCode,
  tenantHealth,
  tenantHealthStatus,
  tenantModuleList,
  tenantOverLimit,
  tenantPlanMeta,
  tenantUsageLabel,
  tenantUsagePercent,
  TenantPlanMeta
} from '../../../core/models/platform.model';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { CompanySwitchConfirmService } from '../../../core/services/company-switch-confirm.service';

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
  private currentPaginator?: MatPaginator;

  /**
   * The pager lives inside *ngIf blocks, so it is created, destroyed and re-created as the list loads
   * or the filters empty it. Attaching it in a setter keeps the data source and the pager connected
   * every time, instead of once from a timeout after the first load.
   */
  @ViewChild(MatPaginator)
  set paginator(value: MatPaginator | undefined) {
    this.currentPaginator = value;
    if (value) this.dataSource.paginator = value;
  }
  get paginator(): MatPaginator | undefined { return this.currentPaginator; }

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
  /** Row menu "Manage Users": mirrors the API permission, not only the route data (UsersController needs Platform.Users.View). */
  readonly canOpenUsers: boolean;
  /** Row menu "Audit Logs": mirrors the API permission, not only the route data (every PlatformAuditController endpoint needs Platform.Audit.View). */
  readonly canOpenAudit: boolean;
  readonly displayedColumns: string[];
  private subscriptionByTenant = new Map<number, SubscriptionListRow>();
  /** The Subscriptions summary (one source for revenue, SG-47); null without the permission or when it failed. */
  subscriptionKpis: SubscriptionKpis | null = null;
  readonly planOptions = TENANT_PLAN_TIERS;
  readonly tenantTypeOptions = TENANT_TYPES;
  readonly tenantDisplayCode = tenantDisplayCode;
  readonly tenantPlanMeta = tenantPlanMeta;
  readonly tenantModuleList = tenantModuleList;
  readonly formatModuleBadge = formatModuleBadge;
  readonly tenantUsageLabel = tenantUsageLabel;
  readonly tenantUsagePercent = tenantUsagePercent;
  readonly tenantOverLimit = tenantOverLimit;
  readonly tenantHealth = tenantHealth;
  readonly Math = Math;

  /** The switch off / on dialog: which companies and which way. Null when closed. */
  statusAsk: { targets: Tenant[]; activate: boolean } | null = null;
  statusBusy = false;
  statusError: string | null = null;

  /** X1: showing archived companies instead of the live list. */
  showingArchived = false;
  /** X1: archive dialog target. */
  archiveTarget: Tenant | null = null;
  archiveBusy = false;
  archiveError: string | null = null;
  /** X1: restore dialog target. */
  restoreTarget: Tenant | null = null;
  restoreBusy = false;
  restoreError: string | null = null;
  /** X1: purge dialog target. */
  purgeTarget: Tenant | null = null;
  purgeBusy = false;
  purgeError: string | null = null;

  readonly TENANT_DELETION_TOKENS = TENANT_DELETION_TOKENS;

  deletionToken(state: TenantDeletionState | null | undefined): { label: string; icon: string; color: string } | null {
    return state ? TENANT_DELETION_TOKENS[state] ?? null : null;
  }

  constructor(
    private platform: PlatformService,
    private auth: AuthService,
    private router: Router,
    private toast: UiToastService,
    private subscriptionApi: SubscriptionApiService,
    private companySwitchConfirm: CompanySwitchConfirmService
  ) {
    this.dataSource.filterPredicate = (tenant, raw) => this.matchesFilters(tenant, raw);
    this.canViewSubscriptions = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.view);
    this.canOpenUsers = this.auth.hasPermission('Platform.Users.View');
    this.canOpenAudit = this.auth.hasPermission('Platform.Audit.View');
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
    forkJoin({
      tenants: this.showingArchived ? this.platform.getDeletedTenants() : this.platform.getTenants(),
      stats: this.platform.getTenantManagementStats().pipe(
        catchError(() => of(null as TenantManagementStats | null))
      ),
      modules: this.platform.getModules().pipe(
        catchError(() => of([] as TenantModuleDefinition[]))
      ),
      subscriptions: this.canViewSubscriptions
        ? this.subscriptionApi.getPage().pipe(catchError(() => of(null)))
        : of(null)
    }).subscribe({
      next: ({ tenants, stats, modules, subscriptions }) => {
        this.subscriptionByTenant = new Map((subscriptions?.rows ?? []).map(row => [row.tenantId, row]));
        this.subscriptionKpis = subscriptions?.kpis ?? null;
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

  /** SheikhGo's own company: never switched off, never in a bulk selection. */
  isPlatformCompany(tenant: Tenant | null | undefined): boolean {
    return tenant?.id === PLATFORM_TENANT_ID;
  }

  toggleActive(tenant: Tenant): void {
    if (!this.canManage) {
      this.toast.error('You do not have permission to update companies.');
      return;
    }
    if (tenant.isActive && this.isPlatformCompany(tenant)) return;
    this.openStatusDialog([tenant], !tenant.isActive);
  }

  manageUsers(tenant?: Tenant | null): void {
    const t = tenant ?? this.selectedRow;
    if (t) {
      void this.companySwitchConfirm.openIn({ id: t.id, name: t.name }, ['/users']);
    } else {
      void this.router.navigate(['/users']);
    }
  }

  openBilling(tenant: Tenant): void {
    void this.router.navigate(['/platform/subscriptions', tenant.id, 'billing']);
  }

  openAuditLogs(tenant?: Tenant | null): void {
    const t = tenant ?? this.selectedRow;
    if (t) {
      void this.companySwitchConfirm.openIn({ id: t.id, name: t.name }, ['/platform/audit-center']);
    } else {
      void this.router.navigate(['/platform/audit-center']);
    }
  }

  isSelected(tenant: Tenant): boolean {
    return this.selectedIds.has(tenant.id);
  }

  /** The rows on the current page: what the header checkbox selects. */
  private pageRows(): Tenant[] {
    return this.dataSource.connect().value.filter(t => !this.isPlatformCompany(t));
  }

  isAllSelected(): boolean {
    const rows = this.pageRows();
    return rows.length > 0 && rows.every(t => this.selectedIds.has(t.id));
  }

  isSomeSelected(): boolean {
    return this.selectedIds.size > 0 && !this.isAllSelected();
  }

  toggleRow(tenant: Tenant, checked: boolean): void {
    if (checked) this.selectedIds.add(tenant.id);
    else this.selectedIds.delete(tenant.id);
  }

  /** Selects the companies on this page only (SheikhGo's own company never), never rows the user can't see. */
  toggleAll(checked: boolean): void {
    this.selectedIds.clear();
    if (checked) this.pageRows().forEach(t => this.selectedIds.add(t.id));
  }

  /** A new page starts with nothing selected, so a bulk action never reaches rows out of sight. */
  onPage(): void {
    this.selectedIds.clear();
  }

  /** "Showing 11 to 20 of 23": from the pager's own page size, which the user can change. */
  get footerRange(): { from: number; to: number; total: number } {
    const total = this.dataSource.filteredData.length;
    const size = this.paginator?.pageSize ?? this.pageSize;
    const index = this.paginator?.pageIndex ?? 0;
    return { from: total ? index * size + 1 : 0, to: Math.min((index + 1) * size, total), total };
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
    const targets = this.tenants.filter(t =>
      this.selectedIds.has(t.id) && t.isActive !== active && !(this.isPlatformCompany(t) && !active));
    if (!targets.length) {
      this.toast.warning(active
        ? 'None of the selected companies is switched off.'
        : 'None of the selected companies can be switched off.');
      return;
    }
    this.openStatusDialog(targets, active);
  }

  private openStatusDialog(targets: Tenant[], activate: boolean): void {
    this.statusError = null;
    this.statusBusy = false;
    this.statusAsk = { targets, activate };
  }

  get statusDialogConfig(): ReasonDialogConfig {
    const ask = this.statusAsk!;
    const one = ask.targets.length === 1 ? ask.targets[0] : null;
    const what = one ? one.name : `${ask.targets.length} companies`;
    return {
      title: ask.activate ? `Switch on ${what}` : `Switch off ${what}`,
      context: one ? tenantDisplayCode(one) : ask.targets.map(t => t.name).slice(0, 6).join(', ')
        + (ask.targets.length > 6 ? ` and ${ask.targets.length - 6} more` : ''),
      confirmLabel: ask.activate ? 'Switch on' : 'Switch off',
      danger: !ask.activate,
      reasonPlaceholder: 'Why? Stored with your name in Audit Center',
      consequences: ask.activate
        ? ['Its users can sign in again. Billing and the subscription are not changed.']
        : [
            'Its users can\'t sign in, and every request from them is refused, until it is switched on again.',
            'Billing and the subscription are not changed; GPS data keeps arriving.'
          ]
    };
  }

  closeStatusDialog(): void {
    if (this.statusBusy) return;
    this.statusAsk = null;
  }

  /** One request per company, one after another, so the result per company is known. */
  confirmStatus(result: ReasonDialogResult): void {
    const ask = this.statusAsk;
    if (!ask || this.statusBusy) return;
    this.statusBusy = true;
    this.statusError = null;

    const failures: string[] = [];
    let done = 0;
    const next = (index: number): void => {
      if (index >= ask.targets.length) {
        this.finishStatus(ask, done, failures);
        return;
      }
      const tenant = ask.targets[index];
      this.platform.setTenantStatus(tenant.id, ask.activate, result.reason).subscribe({
        next: () => {
          tenant.isActive = ask.activate;
          done++;
          next(index + 1);
        },
        error: (err) => {
          failures.push(`${tenant.name}: ${apiErrorMessage(err, 'failed')}`);
          next(index + 1);
        }
      });
    };
    next(0);
  }

  private finishStatus(ask: { targets: Tenant[]; activate: boolean }, done: number, failures: string[]): void {
    this.statusBusy = false;
    this.dataSource.data = [...this.tenants];
    this.applyFilters();
    const action = ask.activate ? 'switched on' : 'switched off';
    if (!failures.length) {
      this.statusAsk = null;
      this.toast.success(done === 1 ? `${ask.targets[0].name} ${action}.` : `${done} companies ${action}.`);
      return;
    }
    if (done) {
      this.statusAsk = null;
      this.toast.error(`${done} ${action}, ${failures.length} failed. ${failures.join(' · ')}`);
      return;
    }
    this.statusError = failures.join(' · ');
  }

  exportCsv(): void {
    const rows = this.dataSource.filteredData;
    if (!rows.length) {
      this.toast.warning('No companies to export.');
      return;
    }
    this.download(this.exportFileName(), this.csvFor(rows));
  }

  /** Pure: build RFC 4180 CSV text for the filtered companies. */
  csvFor(rows: Tenant[]): string {
    const header: string[] = ['Code', 'Name', 'Type', 'Country', 'Status'];
    if (this.canViewSubscriptions) header.push('Subscription');
    header.push('Plan', 'Modules', 'Units used', 'Units licensed');
    header.push(this.showingArchived ? 'State' : 'Health');

    const dataRows = rows.map(t => {
      const row: (string | number | null)[] = [
        tenantDisplayCode(t),
        t.name,
        t.tenantType ?? '',
        t.country ?? '',
        this.showingArchived ? 'Archived' : (t.isActive ? 'On' : 'Switched off')
      ];
      if (this.canViewSubscriptions) {
        const status = t.subscriptionStatus?.trim();
        if (!status) {
          row.push('No subscription');
        } else if (isSubscriptionStatus(status)) {
          row.push(STATUS_TOKENS[status].label);
        } else {
          row.push(status);
        }
      }
      row.push(
        tenantPlanMeta(t.subscriptionPlan).label,
        tenantModuleList(t).join('; '),
        t.unitsInUse ?? t.activeVehicleCount ?? null,
        t.licensedUnits ?? null,
        this.showingArchived
          ? (TENANT_DELETION_TOKENS[t.deletionState!]?.label ?? 'Archived')
          : tenantHealthStatus(t)
      );
      return row;
    });

    return toCsv(header, dataRows);
  }

  /** File name: companies-YYYY-MM-DD.csv (local date, not UTC). */
  exportFileName(now = new Date()): string {
    const y = now.getFullYear();
    const m = String(now.getMonth() + 1).padStart(2, '0');
    const d = String(now.getDate()).padStart(2, '0');
    return `companies-${y}-${m}-${d}.csv`;
  }

  /** Wrapper so specs can spy on the download without mocking ES module exports. */
  protected download(name: string, text: string): void {
    downloadText(name, text);
  }

  openOrganizationDesigner(tenant?: Tenant): void {
    if (tenant) {
      void this.companySwitchConfirm.openIn({ id: tenant.id, name: tenant.name }, ['/platform/organization-designer']);
    } else {
      void this.router.navigate(['/platform/organization-designer']);
    }
  }

  openAccessControl(tenant?: Tenant): void {
    if (tenant) {
      void this.companySwitchConfirm.openIn({ id: tenant.id, name: tenant.name }, ['/platform/access-control']);
    } else {
      void this.router.navigate(['/platform/access-control']);
    }
  }

  openModuleManagement(tenant?: Tenant): void {
    if (tenant) {
      void this.companySwitchConfirm.openIn({ id: tenant.id, name: tenant.name }, ['/platform/module-management']);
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

  /** MRR / ARR per currency, with paise: "Rs. 14,166.67". */
  readonly formatReportingAmounts = formatReportingAmounts;

  /** Platform.Tenants.Delete — purge only; archive and restore need Manage. */
  get canDelete(): boolean {
    return this.auth.hasPermission('Platform.Tenants.Delete');
  }

  // ── X1 Archive ─────────────────────────────────────────────────
  openArchiveDialog(tenant: Tenant): void {
    if (!this.canManage || this.isPlatformCompany(tenant)) return;
    this.archiveTarget = tenant;
    this.archiveBusy = false;
    this.archiveError = null;
  }

  get archiveDialogConfig(): ReasonDialogConfig {
    const t = this.archiveTarget!;
    return {
      title: `Archive ${t.name}`,
      context: tenantDisplayCode(t),
      confirmLabel: 'Archive',
      danger: true,
      reasonPlaceholder: 'Why is this company being archived?',
      consequences: [
        'Its users can\'t sign in. GPS intake and Guardian AI stop.',
        'All company data is kept. You can restore it later.',
      ],
      fields: [{
        key: 'confirmName',
        label: 'Type the company name to confirm',
        type: 'text',
        required: true,
        mustMatch: t.name,
        placeholder: t.name,
      }],
    };
  }

  closeArchiveDialog(): void {
    if (this.archiveBusy) return;
    this.archiveTarget = null;
  }

  confirmArchive(result: ReasonDialogResult): void {
    const t = this.archiveTarget;
    if (!t || this.archiveBusy) return;
    this.archiveBusy = true;
    this.archiveError = null;
    this.platform.archiveTenant(t.id, result.reason, String(result.values['confirmName'])).subscribe({
      next: () => {
        this.archiveTarget = null;
        this.archiveBusy = false;
        this.toast.success(`${t.name} archived.`);
        this.load();
      },
      error: err => {
        this.archiveBusy = false;
        this.archiveError = apiErrorMessage(err, 'Archive failed.');
      },
    });
  }

  // ── X1 Restore ─────────────────────────────────────────────────
  openRestoreDialog(tenant: Tenant): void {
    if (!this.canManage) return;
    this.restoreTarget = tenant;
    this.restoreBusy = false;
    this.restoreError = null;
  }

  get restoreDialogConfig(): ReasonDialogConfig {
    const t = this.restoreTarget!;
    return {
      title: `Restore ${t.name}`,
      context: tenantDisplayCode(t),
      confirmLabel: 'Restore',
      danger: false,
      reasonPlaceholder: 'Why is this company being restored?',
      consequences: [
        'The company is restored but stays switched off. Switch it on separately.',
        'GPS intake and Guardian AI resume when the company is switched on.',
      ],
    };
  }

  closeRestoreDialog(): void {
    if (this.restoreBusy) return;
    this.restoreTarget = null;
  }

  confirmRestore(result: ReasonDialogResult): void {
    const t = this.restoreTarget;
    if (!t || this.restoreBusy) return;
    this.restoreBusy = true;
    this.restoreError = null;
    this.platform.restoreTenant(t.id, result.reason).subscribe({
      next: () => {
        this.restoreTarget = null;
        this.restoreBusy = false;
        this.toast.success(`${t.name} restored (still switched off).`);
        this.load();
      },
      error: err => {
        this.restoreBusy = false;
        this.restoreError = apiErrorMessage(err, 'Restore failed.');
      },
    });
  }

  // ── X1 Purge ───────────────────────────────────────────────────
  openPurgeDialog(tenant: Tenant): void {
    if (!this.canDelete) return;
    this.purgeTarget = tenant;
    this.purgeBusy = false;
    this.purgeError = null;
  }

  get purgeDialogConfig(): ReasonDialogConfig {
    const t = this.purgeTarget!;
    return {
      title: `Permanently delete ${t.name}`,
      context: tenantDisplayCode(t),
      confirmLabel: 'Delete permanently',
      danger: true,
      reasonPlaceholder: 'Why is this company being permanently deleted?',
      consequences: [
        'All company data (vehicles, drivers, trips, GPS history, users) is permanently removed.',
        'Only the company record, billing history, and audit logs are kept.',
        'This cannot be undone.',
      ],
      fields: [{
        key: 'confirmName',
        label: 'Type the company name to confirm',
        type: 'text',
        required: true,
        mustMatch: t.name,
        placeholder: t.name,
      }],
    };
  }

  closePurgeDialog(): void {
    if (this.purgeBusy) return;
    this.purgeTarget = null;
  }

  confirmPurge(result: ReasonDialogResult): void {
    const t = this.purgeTarget;
    if (!t || this.purgeBusy) return;
    this.purgeBusy = true;
    this.purgeError = null;
    this.platform.purgeTenant(t.id, result.reason, String(result.values['confirmName'])).subscribe({
      next: () => {
        this.purgeTarget = null;
        this.purgeBusy = false;
        this.toast.success(`Permanent delete of ${t.name} started.`);
        this.load();
      },
      error: err => {
        this.purgeBusy = false;
        this.purgeError = apiErrorMessage(err, 'Permanent delete failed.');
      },
    });
  }

  // ── X1 Archived view toggle ────────────────────────────────────
  toggleArchivedView(): void {
    this.showingArchived = !this.showingArchived;
    this.load();
  }
}
