import { Component, OnInit, OnDestroy } from '@angular/core';
import { Params, Router } from '@angular/router';
import { forkJoin, of, Observable, Subject, interval } from 'rxjs';
import { catchError, map, take, takeUntil } from 'rxjs/operators';

import { SharedModule } from '../../../../shared/shared.module';
import { DashboardAnalyticsComponent } from '../../dashboard-analytics/dashboard-analytics.component';

import { DashboardService } from '../../../../core/services/dashboard.service';
import { BookingService } from '../../../../core/services/booking.service';
import { AuthService } from '../../../../core/services/auth.service';
import { NotificationService } from '../../../../core/services/notification.service';
import { SmartAlertService } from '../../../../core/services/smart-alert.service';
import { GpsTrackingService } from '../../../../core/services/gps-tracking.service';
import { TenantBranding, TenantConfigService } from '../../../../core/services/tenant-config.service';
import { selectPrimaryRole } from '../../../../core/auth/role-priority';
import { isRouteAllowedForPrimaryRole } from '../../../../core/navigation/menu-config';
import { isAnyModuleEntitled } from '../../../../core/navigation/module-entitlement.util';
import { formatMoney } from '../../../../core/subscription/subscription.util';
import { DEFAULT_CURRENCY } from '../../../../core/models/platform.model';
import { DashboardSummary } from '../../../../core/models/common.model';
import { Booking } from '../../../../core/models/booking.model';
import { NotificationStats } from '../../../../core/models/notification.model';
import { SmartAlert } from '../../../../core/models/smart-alert.model';
import { GpsFleetStatusLocal } from '../../../../core/models/gps-tracking.model';
import {
  StatTile, TaskItem, DataTableColumn, QuickLaunchApp
} from '../../../../shared/ui';
import { BookingReport } from '../../../../core/models/common.model';
import { InvoiceService } from '../../../../core/services/invoice.service';
import { InvoiceBillingSummary } from '../../../../core/models/invoice.model';

type AssignedTask = TaskItem & { pickupKey?: string };

/** Where a KPI card leads. Set on a tile only when the route's guard would let the user in. */
export interface KpiLink {
  route: string;
  queryParams?: Params;
  /** Destination name for the link's tooltip, e.g. "Invoices". */
  name: string;
}

export type KpiTile = StatTile & { link?: KpiLink };

/**
 * Existing destination per card, with what its route declares in app-routing: the permissions (the
 * guard accepts any one of them) and, for /bookings and /trips, the modules (any one must be
 * enabled for the company). No filtered views are invented here.
 */
const KPI_DESTINATIONS: Record<string, KpiLink & { permissions: string[]; modules?: string[] }> = {
  invoiceBilled: { route: '/invoices', name: 'Invoices', permissions: ['Invoice.View'] },
  invoiceCollected: { route: '/payments', name: 'Payments', permissions: ['Payment.View'] },
  invoiceOutstanding: { route: '/invoices', name: 'Invoices', permissions: ['Invoice.View'] },
  activeTrips: { route: '/trips', name: 'Trips', permissions: ['Trip.View'], modules: ['trips', 'bookings'] },
  pendingBookings: { route: '/bookings', name: 'Bookings', permissions: ['Booking.View'], modules: ['bookings', 'trips'] },
  totalVehicles: { route: '/vehicles', name: 'Vehicles', permissions: ['Vehicle.View'] },
  totalRevenue: { route: '/reports', name: 'Reports', permissions: ['Report.View'] },
  fuelExpense: { route: '/fuel-logs', name: 'Fuel logs', permissions: ['Fuel.View'] },
  netProfit: { route: '/reports', name: 'Reports', permissions: ['Report.View'] }
};

/**
 * The fleet-status endpoint and the live map both need GPS.View. Without it the strip is not asked
 * for and not shown — "not permitted" must not look like "failed to load".
 */
const FLEET_STATUS_PERMISSION = 'GPS.View';

/**
 * GET /bookings needs Booking.View and GET /reports/bookings needs Report.View. Without the
 * permission the request is not made, and the blocks it feeds say so instead of "could not be loaded".
 */
const BOOKINGS_PERMISSION = 'Booking.View';
const REPORTS_PERMISSION = 'Report.View';

/** Booking revenue is compared over the last 14 days by pickup date: this week and the week before. */
const REVENUE_WINDOW_DAYS = 14;
/**
 * One page of that window. When the API holds more bookings in the window than one page, nothing is
 * totalled: a partial list must never be shown as the week's revenue or used for a percentage.
 */
const REVENUE_WINDOW_PAGE_SIZE = 200;

/** Bookings picked up in the revenue window, and whether they are all of them. */
type RevenueWindowState = 'complete' | 'incomplete' | 'failed' | 'not-permitted';
interface RevenueWindow {
  state: RevenueWindowState;
  items: Booking[];
}

/** Shown instead of the weekly revenue chart when the window cannot be totalled ('failed' has its own text). */
const REVENUE_UNAVAILABLE: Partial<Record<RevenueWindowState, string>> = {
  incomplete: 'Weekly revenue is not shown: there are too many bookings in the last 14 days to total here.',
  'not-permitted': 'Booking revenue is not shown: your role cannot view bookings.'
};

const BOOKING_STATUS_NOT_PERMITTED = 'Booking status is not shown: your role cannot view reports.';

/** Shapes used only to derive the cards' labels and icons for the first-load skeletons. */
const KPI_SHAPE_SUMMARY: DashboardSummary = {
  totalVehicles: 0, activeTrips: 0, totalRevenue: 0, pendingBookings: 0, fuelExpense: 0, netProfit: 0
};
const KPI_SHAPE_BILLING: InvoiceBillingSummary = {
  totalBilled: 0, totalCollected: 0, outstanding: 0, pendingCount: 0, overdueCount: 0, paidCount: 0
};

/** Week-on-week change in booking revenue, or the reason there is nothing to compare. */
interface RevenueTrend {
  /** "+12.5%", "-8%", "0%" or "New"; absent when no comparison is possible. */
  label?: string;
  up?: boolean;
  /** Absent only when the user may not see bookings: then no comparison is offered at all. */
  detail?: string;
}

/** Grouped Smart Ops alerts by stable ruleType (not message text). */
export interface OpsAlertGroup {
  key: string;
  title: string;
  description: string;
  severity: string;
  alerts: SmartAlert[];
  affectedCount: number;
  affectedLabel: string;
  latestAt: string;
  newCount: number;
}

@Component({
  selector: 'app-default-dashboard',
  standalone: true,
  // Keep analytics in imports so @defer template type-check sees @Input bindings; Chart.js still lazy via @defer.
  imports: [SharedModule, DashboardAnalyticsComponent],
  templateUrl: './default-dashboard.component.html',
  styleUrls: ['./default-dashboard.component.scss']
})
export class DefaultDashboardComponent implements OnInit, OnDestroy {
  /** First load, or a Retry: the blocks show skeletons. */
  loading = true;
  /** A refresh (header button or the 60 s poll) is in flight; what is on screen stays visible. */
  refreshing = false;
  /** When the figures on screen were last loaded successfully. */
  lastUpdated: Date | null = null;
  /** Read out once after a header Refresh (role="status"). */
  refreshAnnouncement = '';
  error: string | null = null;
  summaryFailed = false;
  /** The latest-bookings list failed: to-do, assignments and recent bookings must not read as "none". */
  bookingsFailed = false;
  /** False without Booking.View: the bookings requests are not made and the blocks say why. */
  canViewBookings = true;
  /** The 14-day revenue window failed: the weekly chart and the comparison say so. */
  revenueFailed = false;
  /** Why the weekly revenue chart is not shown (window incomplete, or not permitted); '' when it is. */
  revenueUnavailable = '';
  /** The 30-day status report is on its way (first load or Retry): its card shows a skeleton. */
  bookingStatusLoading = false;
  /** The 30-day status report could not be loaded. */
  bookingStatusFailed = false;
  /** Why the status card is empty although nothing failed (not permitted); '' otherwise. */
  bookingStatusUnavailable = '';
  /** The invoice totals request failed (only asked for with Invoice.View). */
  billingFailed = false;
  opsHealthy = true;

  userName = 'there';
  summary: DashboardSummary | null = null;

  unreadCount$: Observable<number>;
  notifStats: NotificationStats | null = null;
  gpsFleet: GpsFleetStatusLocal | null = null;
  smartAlerts: SmartAlert[] = [];
  smartAlertNewCount = 0;
  smartAlertBusyId: number | null = null;
  smartAlertActiveCount = 0;
  /** Collapsed Alert Center groups; expand only on user action. */
  opsAlertGroups: OpsAlertGroup[] = [];
  /** Severity filter for chips: null = all. */
  opsAlertSeverityFilter: 'Critical' | 'Warning' | 'Info' | null = null;
  /** Expanded group keys (ruleType). Empty by default. */
  expandedOpsAlertKeys = new Set<string>();
  /** When false, only first page of groups is shown. */
  opsAlertsShowAllGroups = false;
  /** View All lifts max-height and shows every group. */
  opsAlertsViewAll = false;
  readonly opsAlertGroupsPageSize = 5;
  readonly opsAlertRowsPageSize = 8;
  /** Per-group visible row count when expanded (Show more). */
  private opsAlertRowsVisible = new Map<string, number>();
  private destroy$ = new Subject<void>();

  /** Summary KPI rows (mirrors DashboardSummaryDto). */
  stats: KpiTile[] = [];
  kpiRowPrimary: KpiTile[] = [];
  kpiRowSecondary: KpiTile[] = [];

  revenueWeekTrend = '';
  revenueWeekTrendUp: boolean | undefined;
  revenueWeekTrendDetail = '';
  bookingChartTotal = 0;

  gpsLoadFailed = false;
  notifLoadFailed = false;

  /** Today's to-do list (Pending / Confirmed needing attention). */
  todoTasks: TaskItem[] = [];

  /** Assignments list (filterable). */
  assignedTasks: AssignedTask[] = [];
  private allAssignedTasks: AssignedTask[] = [];
  assignedFilters = ['Today', 'Upcoming', 'All'];
  assignedFilter = 'Today';

  // One brand colour: accent colours are reserved for status, so actions must not look like warnings.
  quickActions: QuickLaunchApp[] = [
    { id: 'new-booking', label: 'New Booking', icon: 'add_circle', route: '/bookings/new', color: 'teal' },
    { id: 'live-map', label: 'Live Map', icon: 'map', route: '/gps-tracking/live', color: 'teal' },
    { id: 'trips', label: 'Trips', icon: 'route', route: '/trips', color: 'teal' },
    { id: 'assign', label: 'Assignments', icon: 'assignment_ind', route: '/fleet/assignments', color: 'teal' },
    { id: 'fuel', label: 'Fuel Logs', icon: 'local_gas_station', route: '/fuel-logs', color: 'teal' },
    { id: 'reports', label: 'Reports', icon: 'assessment', route: '/reports', color: 'teal' }
  ];

  /** Recent bookings table. */
  recentColumns: DataTableColumn<Booking>[] = [
    { key: 'bookingNumber', header: 'Booking #' },
    { key: 'customerName',  header: 'Customer' },
    { key: 'routeName',     header: 'Route' },
    { key: 'pickupTime',    header: 'Pickup', cell: r => this.formatDate(r.pickupTime) },
    { key: 'status', header: 'Status', badge: true },
    { key: 'totalAmount',   header: 'Amount', align: 'right',
      cell: r => formatMoney(r.totalAmount, DEFAULT_CURRENCY) },
  ];
  recentBookings: Booking[] = [];

  revenueChartLabels: string[] = [];
  revenueChartValues: number[] = [];
  revenueWeekTotal = 0;
  bookingChartLabels: string[] = [];
  bookingChartValues: number[] = [];
  fleetChartLabels = ['Trips in progress', 'Vehicles available', 'Pending bookings'];
  fleetChartValues: number[] = [0, 0, 0];
  fleetUtilizationPct = 0;
  invoiceBilling: InvoiceBillingSummary | null = null;

  private loadGeneration = 0;
  private announceNextLoad = false;
  /** The company's enabled modules, for the KPI links' module check (the guard's own source). */
  private enabledModules: string[] = [];

  constructor(
    private dashboard: DashboardService,
    private bookings: BookingService,
    private invoiceService: InvoiceService,
    private auth: AuthService,
    private notificationService: NotificationService,
    private smartAlertsApi: SmartAlertService,
    private gps: GpsTrackingService,
    private tenantConfig: TenantConfigService,
    private router: Router
  ) {
    this.unreadCount$ = this.notificationService.unreadCount;
  }

  ngOnInit(): void {
    this.userName = this.resolveDisplayName(this.auth.getCurrentUser()?.fullName);
    this.loadDashboardData(true);
    this.smartAlertsApi.refresh();

    this.smartAlertsApi.summary.pipe(takeUntil(this.destroy$)).subscribe(s => {
      this.smartAlerts = s.items ?? [];
      this.smartAlertNewCount = s.newCount ?? 0;
      this.smartAlertActiveCount = s.activeCount ?? this.smartAlerts.length;
      this.rebuildOpsAlertGroups();
      if (this.smartAlertNewCount > 0) this.opsHealthy = false;
    });

    interval(60000).pipe(takeUntil(this.destroy$)).subscribe(() => {
      this.loadDashboardData(false);
      this.smartAlertsApi.refresh();
    });
  }

  acknowledgeSmartAlert(alert: SmartAlert, event?: Event): void {
    event?.stopPropagation();
    this.smartAlertBusyId = alert.id;
    this.smartAlertsApi.acknowledge(alert.id).pipe(takeUntil(this.destroy$)).subscribe(() => {
      this.smartAlertBusyId = null;
    });
  }

  resolveSmartAlert(alert: SmartAlert, event?: Event): void {
    event?.stopPropagation();
    this.smartAlertBusyId = alert.id;
    this.smartAlertsApi.resolve(alert.id).pipe(takeUntil(this.destroy$)).subscribe(() => {
      this.smartAlertBusyId = null;
    });
  }

  severityClass(severity: string): string {
    const s = (severity || '').toLowerCase();
    if (s === 'critical') return 'sev-critical';
    if (s === 'info') return 'sev-info';
    return 'sev-warning';
  }

  get opsAlertSeverityCounts(): { critical: number; warning: number; info: number } {
    let critical = 0;
    let warning = 0;
    let info = 0;
    for (const a of this.smartAlerts) {
      const s = (a.severity || '').toLowerCase();
      if (s === 'critical') critical++;
      else if (s === 'info') info++;
      else warning++;
    }
    return { critical, warning, info };
  }

  get visibleOpsAlertGroups(): OpsAlertGroup[] {
    const filtered = this.opsAlertSeverityFilter
      ? this.opsAlertGroups.filter(g =>
          g.alerts.some(a => (a.severity || '').toLowerCase() === this.opsAlertSeverityFilter!.toLowerCase()))
      : this.opsAlertGroups;

    if (this.opsAlertsViewAll || this.opsAlertsShowAllGroups) return filtered;
    return filtered.slice(0, this.opsAlertGroupsPageSize);
  }

  get hasMoreOpsAlertGroups(): boolean {
    if (this.opsAlertsViewAll || this.opsAlertsShowAllGroups) return false;
    const filtered = this.opsAlertSeverityFilter
      ? this.opsAlertGroups.filter(g =>
          g.alerts.some(a => (a.severity || '').toLowerCase() === this.opsAlertSeverityFilter!.toLowerCase()))
      : this.opsAlertGroups;
    return filtered.length > this.opsAlertGroupsPageSize;
  }

  get hiddenOpsAlertGroupCount(): number {
    const filtered = this.opsAlertSeverityFilter
      ? this.opsAlertGroups.filter(g =>
          g.alerts.some(a => (a.severity || '').toLowerCase() === this.opsAlertSeverityFilter!.toLowerCase()))
      : this.opsAlertGroups;
    return Math.max(0, filtered.length - this.opsAlertGroupsPageSize);
  }

  setOpsAlertSeverityFilter(sev: 'Critical' | 'Warning' | 'Info' | null): void {
    this.opsAlertSeverityFilter = this.opsAlertSeverityFilter === sev ? null : sev;
  }

  toggleOpsAlertGroup(key: string, event?: Event): void {
    event?.stopPropagation();
    const next = new Set(this.expandedOpsAlertKeys);
    if (next.has(key)) next.delete(key);
    else {
      next.add(key);
      if (!this.opsAlertRowsVisible.has(key)) {
        this.opsAlertRowsVisible.set(key, this.opsAlertRowsPageSize);
      }
    }
    this.expandedOpsAlertKeys = next;
  }

  isOpsAlertGroupExpanded(key: string): boolean {
    return this.expandedOpsAlertKeys.has(key);
  }

  visibleRowsForGroup(group: OpsAlertGroup): SmartAlert[] {
    if (this.opsAlertSeverityFilter) {
      const sev = this.opsAlertSeverityFilter.toLowerCase();
      const filtered = group.alerts.filter(a => (a.severity || '').toLowerCase() === sev);
      const limit = this.opsAlertRowsVisible.get(group.key) ?? this.opsAlertRowsPageSize;
      return filtered.slice(0, limit);
    }
    const limit = this.opsAlertRowsVisible.get(group.key) ?? this.opsAlertRowsPageSize;
    return group.alerts.slice(0, limit);
  }

  hasMoreRowsForGroup(group: OpsAlertGroup): boolean {
    const total = this.opsAlertSeverityFilter
      ? group.alerts.filter(a => (a.severity || '').toLowerCase() === this.opsAlertSeverityFilter!.toLowerCase()).length
      : group.alerts.length;
    const shown = this.opsAlertRowsVisible.get(group.key) ?? this.opsAlertRowsPageSize;
    return total > shown;
  }

  showMoreRowsForGroup(group: OpsAlertGroup, event?: Event): void {
    event?.stopPropagation();
    const current = this.opsAlertRowsVisible.get(group.key) ?? this.opsAlertRowsPageSize;
    this.opsAlertRowsVisible.set(group.key, current + this.opsAlertRowsPageSize);
  }

  showMoreOpsAlertGroups(): void {
    this.opsAlertsShowAllGroups = true;
  }

  /** View All: expand card height and reveal every group (still collapsed by default). */
  toggleOpsAlertsViewAll(): void {
    this.opsAlertsViewAll = !this.opsAlertsViewAll;
    if (this.opsAlertsViewAll) this.opsAlertsShowAllGroups = true;
  }

  ruleTypeTitle(ruleType: string): string {
    const map: Record<string, string> = {
      MaintenanceDue: 'Maintenance Due',
      DocumentExpiry: 'Document Expiry',
      UnassignedTrip: 'Unassigned Trip',
      OverdueInvoice: 'Overdue Invoice',
      FuelAnomaly: 'Fuel Anomaly',
      AccidentRisk: 'Accident Risk',
      GpsOffline: 'GPS Offline'
    };
    if (map[ruleType]) return map[ruleType];
    return (ruleType || 'Alert').replace(/([a-z])([A-Z])/g, '$1 $2');
  }

  alertEntityLabel(alert: SmartAlert): string {
    const type = (alert.relatedEntityType || '').trim();
    const id = alert.relatedEntityId;
    const msg = alert.message || '';

    // Prefer name embedded in scanner messages: "... for {label} ..."
    const forMatch = msg.match(/\bfor\s+(.+?)\s+(?:is|expires|expired|due)\b/i);
    if (forMatch?.[1]) return forMatch[1].trim();

    if (type && id != null) return `${type} #${id}`;
    if (type) return type;
    if (id != null) return `#${id}`;
    return '—';
  }

  formatAlertTime(iso: string): string {
    return this.formatDate(iso);
  }

  trackOpsAlertGroup(_: number, g: OpsAlertGroup): string {
    return g.key;
  }

  trackSmartAlert(_: number, a: SmartAlert): number {
    return a.id;
  }

  private rebuildOpsAlertGroups(): void {
    const byRule = new Map<string, SmartAlert[]>();
    const seenIds = new Set<number>();

    for (const alert of this.smartAlerts) {
      if (seenIds.has(alert.id)) continue;
      seenIds.add(alert.id);
      const key = (alert.ruleType || 'Unknown').trim() || 'Unknown';
      const list = byRule.get(key) ?? [];
      list.push(alert);
      byRule.set(key, list);
    }

    const groups: OpsAlertGroup[] = [];
    for (const [key, alerts] of byRule) {
      alerts.sort((a, b) => (b.createdAt || '').localeCompare(a.createdAt || ''));
      const severity = this.highestSeverity(alerts);
      const { count, label } = this.affectedSummary(alerts);
      const latest = alerts[0]?.createdAt || '';
      groups.push({
        key,
        title: this.ruleTypeTitle(key),
        description: this.groupDescription(key, count, label),
        severity,
        alerts,
        affectedCount: count,
        affectedLabel: label,
        latestAt: latest,
        newCount: alerts.filter(a => a.status === 'New').length
      });
    }

    // Critical first, then by latest activity
    const sevRank = (s: string) => {
      const x = (s || '').toLowerCase();
      if (x === 'critical') return 0;
      if (x === 'warning') return 1;
      return 2;
    };
    groups.sort((a, b) => {
      const d = sevRank(a.severity) - sevRank(b.severity);
      if (d !== 0) return d;
      return (b.latestAt || '').localeCompare(a.latestAt || '');
    });

    this.opsAlertGroups = groups;

    // Drop expansions for rule types no longer present
    const valid = new Set(groups.map(g => g.key));
    this.expandedOpsAlertKeys = new Set([...this.expandedOpsAlertKeys].filter(k => valid.has(k)));
  }

  private highestSeverity(alerts: SmartAlert[]): string {
    let hasWarning = false;
    let hasInfo = false;
    for (const a of alerts) {
      const s = (a.severity || '').toLowerCase();
      if (s === 'critical') return 'Critical';
      if (s === 'warning') hasWarning = true;
      else if (s === 'info') hasInfo = true;
      else hasWarning = true;
    }
    if (hasWarning) return 'Warning';
    if (hasInfo) return 'Info';
    return 'Warning';
  }

  private affectedSummary(alerts: SmartAlert[]): { count: number; label: string } {
    const byType = new Map<string, Set<string>>();
    for (const a of alerts) {
      const type = (a.relatedEntityType || 'Item').trim() || 'Item';
      const idKey = a.relatedEntityId != null ? String(a.relatedEntityId) : `alert:${a.id}`;
      if (!byType.has(type)) byType.set(type, new Set());
      byType.get(type)!.add(idKey);
    }

    if (byType.size === 1) {
      const [type, ids] = [...byType.entries()][0];
      const count = ids.size;
      const label = this.pluralEntityLabel(type, count);
      return { count, label };
    }

    // Mixed entities: prefer Vehicle count in label when present
    const vehicleIds = byType.get('Vehicle');
    if (vehicleIds?.size) {
      return { count: vehicleIds.size, label: this.pluralEntityLabel('Vehicle', vehicleIds.size) };
    }

    const total = [...byType.values()].reduce((n, s) => n + s.size, 0);
    return { count: total, label: total === 1 ? 'item' : 'items' };
  }

  private pluralEntityLabel(type: string, count: number): string {
    const t = type.toLowerCase();
    if (t === 'vehicle') return count === 1 ? 'vehicle' : 'vehicles';
    if (t === 'driver') return count === 1 ? 'driver' : 'drivers';
    if (t === 'booking' || t === 'trip') return count === 1 ? 'trip' : 'trips';
    if (t === 'invoice') return count === 1 ? 'invoice' : 'invoices';
    return count === 1 ? 'item' : 'items';
  }

  private groupDescription(ruleType: string, count: number, label: string): string {
    const titles: Record<string, string> = {
      MaintenanceDue: 'Scheduled maintenance due or overdue',
      DocumentExpiry: 'Compliance documents nearing expiry',
      UnassignedTrip: 'Confirmed trips missing driver or vehicle',
      OverdueInvoice: 'Invoices past due date',
      FuelAnomaly: 'Unusual fuel consumption detected',
      AccidentRisk: 'Elevated accident risk signals',
      GpsOffline: 'GPS devices offline'
    };
    const base = titles[ruleType] || 'Active operations alerts for this rule';
    return `${base} · ${count} ${label}`;
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  private loadDashboardData(isInitial = false): void {
    const gen = ++this.loadGeneration;
    const canViewInvoices = this.auth.hasPermission('Invoice.View');
    const canViewFleetStatus = this.auth.hasPermission(FLEET_STATUS_PERMISSION);
    const canViewBookings = this.auth.hasPermission(BOOKINGS_PERMISSION);
    const canViewReports = this.auth.hasPermission(REPORTS_PERMISSION);
    this.canViewBookings = canViewBookings;

    if (isInitial) {
      this.loading = true;
      this.error = null;
      // Skeleton cards: labels and icons only, so nothing on screen can be read as a figure.
      this.setStats(this.placeholderStats());
      // The status card waits for its own report; it never shows another source meanwhile.
      this.bookingStatusLoading = canViewReports;
    } else {
      this.refreshing = true;
    }

    forkJoin({
      summary: this.dashboard.getSummary().pipe(
        map(s => ({ ok: true as const, value: s })),
        catchError(() => of({ ok: false as const, value: null }))
      ),
      bookings: canViewBookings
        ? this.bookings.getAll(1, 50).pipe(
            map(p => ({ ok: true, items: p?.items ?? [] })),
            catchError(() => of({ ok: false, items: [] as Booking[] }))
          )
        : of({ ok: true, items: [] as Booking[] }),
      revenueWindow: canViewBookings
        ? this.loadRevenueWindow()
        : of<RevenueWindow>({ state: 'not-permitted', items: [] }),
      // Cached for the session by the service (the shell loads it first); a company switch reloads it.
      branding: this.tenantConfig.loadBranding().pipe(
        take(1),
        catchError(() => of<TenantBranding | null>(null))
      ),
      gps: canViewFleetStatus
        ? this.gps.getFleetStatusLocal().pipe(catchError(() => of<GpsFleetStatusLocal | null>(null)))
        : of<GpsFleetStatusLocal | null>(null),
      notifStats: this.notificationService.getStats().pipe(
        catchError(() => of<NotificationStats | null>(null))
      ),
      invoiceBilling: canViewInvoices
        ? this.invoiceService.getBillingSummary().pipe(
            map(b => ({ ok: true, value: b as InvoiceBillingSummary | null })),
            catchError(() => of({ ok: false, value: null as InvoiceBillingSummary | null }))
          )
        : of({ ok: true, value: null as InvoiceBillingSummary | null }),
    }).pipe(takeUntil(this.destroy$)).subscribe({
      next: ({ summary, bookings: bookingList, revenueWindow, branding, gps, notifStats, invoiceBilling }) => {
        if (gen !== this.loadGeneration) return;
        const bookings = bookingList.items;
        const billing = invoiceBilling.value;
        this.summaryFailed = !summary.ok;
        this.bookingsFailed = !bookingList.ok;
        this.billingFailed = !invoiceBilling.ok;
        this.enabledModules = branding?.enabledModules ?? [];
        // A failed load is never shown as zeros: the summary cards are replaced by an error panel.
        this.error = summary.ok
          ? null
          : 'The dashboard summary could not be loaded. Key metrics are unavailable — they are not zero.';
        this.summary = summary.value;
        this.gpsFleet = gps;
        this.notifStats = notifStats;
        this.invoiceBilling = billing;
        this.opsHealthy = summary.ok && (gps?.sos ?? 0) === 0;
        this.setStats(this.buildStats(summary.value, revenueWindow, billing));
        this.recentBookings = bookings.slice(0, 8);
        this.todoTasks = this.mergeTodoTasks(
          this.buildOperationalTodos(summary.value, billing),
          this.bookingsToTasks(bookings, 5)
        );
        this.allAssignedTasks = this.bookingsToAssignedTasks(bookings);
        this.applyAssignedFilter();
        this.fleetUtilizationPct = summary.value ? this.calcFleetUtilization(summary.value) : 0;
        this.gpsLoadFailed = canViewFleetStatus && gps == null;
        this.notifLoadFailed = notifStats == null;
        this.applyChartData(revenueWindow, summary.value);
        this.finishLoad(summary.ok);

        this.loadDeferredExtras(gen, canViewReports);
      },
      error: () => {
        if (gen !== this.loadGeneration) return;
        this.summaryFailed = true;
        this.bookingsFailed = canViewBookings;
        this.billingFailed = canViewInvoices;
        this.error = 'The dashboard could not be loaded. Key metrics are unavailable — they are not zero.';
        this.opsHealthy = false;
        this.summary = null;
        this.setStats([]);
        this.gpsLoadFailed = canViewFleetStatus;
        this.notifLoadFailed = true;
        this.applyChartData({ state: canViewBookings ? 'failed' : 'not-permitted', items: [] }, null);
        this.applyBookingStatus(null, canViewReports ? '' : BOOKING_STATUS_NOT_PERMITTED);
        this.finishLoad(false);
      }
    });
  }

  /**
   * Bookings picked up in the last 14 days, today included (GET /bookings filters dateFrom/dateTo on
   * PickupTime, dateTo inclusive). Not the latest-bookings list: that one is ordered by creation date,
   * so it can miss every booking picked up in the window.
   */
  private loadRevenueWindow(): Observable<RevenueWindow> {
    const from = new Date();
    from.setDate(from.getDate() - (REVENUE_WINDOW_DAYS - 1));
    return this.bookings.getAll(1, REVENUE_WINDOW_PAGE_SIZE, {
      dateFrom: this.localDateKey(from),
      dateTo: this.localDateKey(new Date())
    }).pipe(
      map((page): RevenueWindow => {
        const items = page?.items ?? [];
        // A page that is not full is the whole window; a full one is only when the total says so.
        const complete = items.length < REVENUE_WINDOW_PAGE_SIZE
          || (Number.isFinite(page?.totalCount) && page.totalCount <= items.length);
        return { state: complete ? 'complete' : 'incomplete', items };
      }),
      catchError(() => of<RevenueWindow>({ state: 'failed', items: [] }))
    );
  }

  private finishLoad(ok: boolean): void {
    this.loading = false;
    this.refreshing = false;
    if (ok) this.lastUpdated = new Date();
    if (this.announceNextLoad) {
      this.announceNextLoad = false;
      this.refreshAnnouncement = ok
        ? 'Dashboard updated.'
        : 'Refresh failed. Key metrics are unavailable.';
    }
  }

  /** True while any dashboard load is in flight. */
  get busy(): boolean {
    return this.loading || this.refreshing;
  }

  /**
   * Header Refresh: re-runs every dashboard load in place, without a page reload and without
   * skeletons. A click while a load is already in flight is ignored.
   */
  refreshDashboard(): void {
    if (this.busy) return;
    this.refreshAnnouncement = '';
    this.announceNextLoad = true;
    this.loadDashboardData(false);
    this.smartAlertsApi.refresh();
  }

  /** Retry after a failure: a full reload with skeletons. */
  retryDashboard(): void {
    if (this.loading) return;
    this.loadDashboardData(true);
  }

  /** Non-blocking: the 30-day booking status report (Report.View). */
  private loadDeferredExtras(gen: number, canViewReports: boolean): void {
    if (!canViewReports) {
      this.applyBookingStatus(null, BOOKING_STATUS_NOT_PERMITTED);
      return;
    }

    const to = new Date();
    const from = new Date();
    from.setDate(from.getDate() - 30);

    this.dashboard.getBookingStatusReport(
      this.localDateKey(from),
      this.localDateKey(to)
    ).pipe(
      catchError(() => of<BookingReport[] | null>(null)),
      takeUntil(this.destroy$)
    ).subscribe(bookingReport => {
      if (gen !== this.loadGeneration) return;
      this.applyBookingStatus(bookingReport);
    });

  }

  // ---------- Helpers ----------

  private resolveDisplayName(fullName?: string | null): string {
    const parts = (fullName || '').trim().split(/\s+/).filter(Boolean);
    if (!parts.length) return 'there';
    const generic = new Set(['system', 'admin', 'user', 'test', 'demo']);
    const preferred = parts.find(p => !generic.has(p.toLowerCase()));
    if (preferred) return preferred;
    return parts.length > 1 ? parts[parts.length - 1] : parts[0];
  }

  private buildStats(
    s: DashboardSummary | null,
    revenue: RevenueWindow,
    billing: InvoiceBillingSummary | null
  ): KpiTile[] {
    // An arrow and a colour mean "up" or "down". A count of zero is neither: `trendUp` stays
    // undefined, which the tile renders neutral.
    const billingTiles: StatTile[] = billing
      ? [
          {
            key: 'invoiceBilled',
            label: 'Client billed',
            value: this.money(billing.totalBilled),
            icon: 'receipt_long',
            color: 'blue',
            hint: 'Trip invoices issued',
            trend: `${billing.paidCount} paid`,
            trendUp: billing.paidCount > 0 ? true : undefined,
            trendDetail: 'invoices'
          },
          {
            key: 'invoiceCollected',
            label: 'Collected',
            value: this.money(billing.totalCollected),
            icon: 'account_balance',
            color: 'teal',
            hint: 'Payments applied to invoices',
            trend: billing.pendingCount > 0 ? `${billing.pendingCount} pending` : 'Clear',
            trendUp: billing.pendingCount > 0 ? false : undefined,
            trendDetail: 'open'
          },
          {
            key: 'invoiceOutstanding',
            label: 'Outstanding AR',
            value: this.money(billing.outstanding),
            icon: 'warning',
            color: 'orange',
            variant: billing.outstanding > 0 ? 'warning' : 'default',
            hint: 'Unpaid invoice balance',
            trend: billing.overdueCount > 0 ? `${billing.overdueCount} overdue` : 'On track',
            trendUp: billing.overdueCount > 0 ? false : undefined,
            trendDetail: 'follow up'
          }
        ]
      : [];

    // No summary (the request failed): no summary cards at all — never zeros.
    const summaryTiles: StatTile[] = s ? this.buildSummaryTiles(s, revenue) : [];

    return [...billingTiles, ...summaryTiles].map(tile => ({ ...tile, link: this.kpiLink(tile.key) }));
  }

  private buildSummaryTiles(s: DashboardSummary, revenue: RevenueWindow): StatTile[] {
    const netProfit = s.netProfit ?? 0;
    const utilization = this.calcFleetUtilization(s);
    const revTrend = this.revenueTrend(revenue);
    // Only a complete window is drawn; a partial one would show a partial week as the week.
    const bookings = revenue.state === 'complete' ? revenue.items : [];

    return [
      {
        key: 'activeTrips',
        label: 'Active Trips',
        value: s.activeTrips,
        icon: 'local_shipping',
        color: 'teal',
        hint: 'Bookings currently in progress',
        trend: s.activeTrips > 0 ? 'Live' : 'Idle',
        trendUp: s.activeTrips > 0 ? true : undefined,
        trendDetail: 'right now',
        sparkline: this.sparkFromRevenue(bookings).every(v => v === 0)
          ? undefined
          : this.sparkFromCount(s.activeTrips)
      },
      {
        key: 'pendingBookings',
        label: 'Pending Bookings',
        value: s.pendingBookings,
        icon: 'pending_actions',
        color: 'teal',
        hint: 'Awaiting confirmation',
        variant: s.pendingBookings > 3 ? 'warning' : 'default',
        trend: s.pendingBookings > 0 ? `${s.pendingBookings} open` : 'Clear',
        trendUp: s.pendingBookings > 0 ? false : true,
        trendIcon: s.pendingBookings > 0 ? undefined : 'check',
        trendDetail: s.pendingBookings > 0 ? 'needs action' : undefined
      },
      {
        key: 'totalVehicles',
        label: 'Fleet Vehicles',
        value: s.totalVehicles,
        icon: 'directions_bus',
        color: 'blue',
        hint: 'Active fleet (excludes drafts)',
        trend: `${Math.min(s.activeTrips, s.totalVehicles)} of ${s.totalVehicles} in use`,
        trendUp: s.activeTrips > 0 ? true : undefined,
        trendDetail: 'right now'
      },
      {
        key: 'totalRevenue',
        label: 'Total Revenue',
        value: this.money(s.totalRevenue),
        icon: 'payments',
        color: 'teal',
        // The figure is lifetime; the trend beside it is weekly — each says its own window.
        hint: 'All-time payments received',
        trend: revTrend.label,
        trendUp: revTrend.up,
        trendDetail: revTrend.detail,
        sparkline: this.sparkFromRevenue(bookings)
      },
      {
        key: 'fuelExpense',
        label: 'Fuel Spend',
        value: this.money(s.fuelExpense),
        icon: 'local_gas_station',
        color: 'blue',
        hint: 'All-time fuel cost',
        trend: s.fuelExpense > 0 ? 'Tracked' : undefined,
        trendDetail: 'lifetime'
      },
      {
        key: 'netProfit',
        label: 'Net Profit',
        value: this.money(s.netProfit),
        // Exactly zero is neither a profit nor a loss: no arrow, no green, neutral wording.
        icon: netProfit > 0 ? 'trending_up' : netProfit < 0 ? 'warning' : 'trending_flat',
        color: 'teal',
        variant: netProfit > 0 ? 'success' : netProfit < 0 ? 'danger' : 'default',
        hint: 'All time',
        trend: netProfit > 0 ? 'Profit' : netProfit < 0 ? 'Loss' : 'No profit or loss',
        trendUp: netProfit > 0 ? true : netProfit < 0 ? false : undefined,
        trendDetail: 'revenue − fuel − maintenance'
      }
    ];
  }

  /** A card links to its destination only when the user may open that route. */
  private kpiLink(key: string): KpiLink | undefined {
    const destination = KPI_DESTINATIONS[key];
    if (!destination || !this.mayOpen(destination)) return undefined;
    const { route, queryParams, name } = destination;
    return { route, queryParams, name };
  }

  /**
   * The checks permissionGuard makes for these routes, in its order: the primary role's route
   * allowlist (the sidebar's rule too), one of the route's permissions, and one of its modules
   * enabled for the company. A link that fails any of them would only bounce back with a toast.
   */
  private mayOpen(destination: { route: string; permissions: string[]; modules?: string[] }): boolean {
    const primaryRole = selectPrimaryRole(this.auth.getCurrentUser()?.roles ?? [], '');
    if (primaryRole && !isRouteAllowedForPrimaryRole(destination.route, primaryRole)) return false;
    if (!this.auth.hasAnyPermission(destination.permissions)) return false;
    return isAnyModuleEntitled(this.enabledModules, destination.modules);
  }

  /** Skeleton cards: the real cards' labels and icons, with no value, trend, hint or link. */
  private placeholderStats(): KpiTile[] {
    const billing = this.auth.hasPermission('Invoice.View') ? KPI_SHAPE_BILLING : null;
    return this.buildStats(KPI_SHAPE_SUMMARY, { state: 'complete', items: [] }, billing)
      .map(({ key, label, icon, color }) => ({ key, label, icon, color, value: '' }));
  }

  private setStats(all: KpiTile[]): void {
    this.stats = all;
    this.splitKpiRows(all);
  }

  trackKpi(_: number, tile: KpiTile): string {
    return tile.key;
  }

  private splitKpiRows(all: KpiTile[]): void {
    const secondaryKeys = new Set(['totalRevenue', 'fuelExpense', 'netProfit']);
    this.kpiRowPrimary = all.filter(s => !secondaryKeys.has(s.key));
    this.kpiRowSecondary = all.filter(s => secondaryKeys.has(s.key));
  }

  /** Action items derived from summary counts — not fabricated business rows. */
  private buildOperationalTodos(s: DashboardSummary | null, billing: InvoiceBillingSummary | null): TaskItem[] {
    const items: TaskItem[] = [];
    if (s && s.pendingBookings > 0) {
      items.push({
        id: -1,
        title: `Confirm pending bookings (${s.pendingBookings})`,
        subtitle: 'Bookings awaiting confirmation',
        priority: 'high',
        done: false,
        status: 'Pending'
      });
    }
    if (billing && billing.outstanding > 0) {
      items.push({
        id: -2,
        title: 'Review outstanding AR',
        subtitle: `${this.money(billing.outstanding)} unpaid · ${billing.overdueCount} overdue`,
        priority: billing.overdueCount > 0 ? 'high' : 'medium',
        done: false,
        status: 'AR'
      });
    }
    if (s && s.pendingBookings > 0 && s.totalVehicles > 0) {
      items.push({
        id: -3,
        title: 'Assign vehicles to pending trips',
        subtitle: `${s.pendingBookings} booking(s) may need fleet assignment`,
        priority: 'medium',
        done: false,
        status: 'Assignment'
      });
    }
    return items;
  }

  private mergeTodoTasks(primary: TaskItem[], fromBookings: TaskItem[]): TaskItem[] {
    const seen = new Set<string>();
    const out: TaskItem[] = [];
    for (const t of [...primary, ...fromBookings]) {
      const key = t.title;
      if (seen.has(key)) continue;
      seen.add(key);
      out.push(t);
      if (out.length >= 8) break;
    }
    return out;
  }

  private sparkFromCount(n: number): number[] | undefined {
    if (!n) return undefined;
    const base = Math.max(1, n);
    return [base * 0.6, base * 0.75, base * 0.9, base, base * 0.95, base * 1.05, base];
  }

  private sparkFromRevenue(bookings: Booking[]): number[] {
    const days = this.buildWeekBuckets(bookings);
    const vals = days.map(d => d.total);
    return vals.some(v => v > 0) ? vals : [];
  }

  private sumWeekRevenue(bookings: Booking[]): number {
    return this.buildWeekBuckets(bookings).reduce((a, d) => a + d.total, 0);
  }

  private sumPreviousWeekRevenue(bookings: Booking[]): number {
    const start = new Date();
    start.setHours(0, 0, 0, 0);
    start.setDate(start.getDate() - 13);
    const end = new Date();
    end.setHours(0, 0, 0, 0);
    end.setDate(end.getDate() - 7);
    let total = 0;
    for (const b of bookings) {
      if (!b.pickupTime) continue;
      const d = this.parseLocalDate(b.pickupTime);
      if (!d) continue;
      if (d >= start && d < end) total += b.totalAmount || 0;
    }
    return total;
  }

  /**
   * Booking revenue, last 7 days against the 7 days before. A percentage needs a prior week to
   * divide by; without one the result says why instead of showing a bare dash (or dividing by zero).
   * Only a complete 14-day window states a fact; a partial, failed or forbidden one states none.
   */
  private revenueTrend(revenue: RevenueWindow): RevenueTrend {
    if (revenue.state === 'not-permitted') return {};
    if (revenue.state !== 'complete') return { detail: 'Weekly comparison unavailable' };
    const current = this.sumWeekRevenue(revenue.items);
    const previous = this.sumPreviousWeekRevenue(revenue.items);
    if (previous <= 0 && current <= 0) return { detail: 'No booking revenue in the last 14 days to compare' };
    if (previous <= 0) return { label: 'New', up: true, detail: 'no booking revenue in the prior week' };
    const pct = Math.round(((current - previous) / previous) * 1000) / 10;
    const detail = 'booking revenue vs prior week';
    if (pct === 0) return { label: '0%', detail };
    return { label: `${pct > 0 ? '+' : ''}${pct}%`, up: pct > 0, detail };
  }

  private localDateKey(d: Date): string {
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${y}-${m}-${day}`;
  }

  private parseLocalDate(iso: string): Date | null {
    const key = iso.slice(0, 10);
    const parts = key.split('-').map(Number);
    if (parts.length !== 3 || parts.some(n => !Number.isFinite(n))) return null;
    return new Date(parts[0], parts[1] - 1, parts[2]);
  }

  private buildWeekBuckets(bookings: Booking[]): { label: string; key: string; total: number }[] {
    const days: { label: string; key: string; total: number }[] = [];
    for (let i = 6; i >= 0; i--) {
      const d = new Date();
      d.setHours(0, 0, 0, 0);
      d.setDate(d.getDate() - i);
      days.push({
        key: this.localDateKey(d),
        label: d.toLocaleDateString(undefined, { weekday: 'short' }),
        total: 0
      });
    }
    for (const b of bookings) {
      if (!b.pickupTime) continue;
      const key = b.pickupTime.slice(0, 10);
      const bucket = days.find(x => x.key === key);
      if (bucket) bucket.total += b.totalAmount || 0;
    }
    return days;
  }

  private calcFleetUtilization(s: DashboardSummary): number {
    if (!s.totalVehicles) return 0;
    return Math.min(100, Math.round((s.activeTrips / s.totalVehicles) * 100));
  }

  private applyChartData(revenue: RevenueWindow, summary: DashboardSummary | null): void {
    // Weekly revenue: from the complete 14-day window only. Otherwise the card says why it is empty.
    const days = this.buildWeekBuckets(revenue.state === 'complete' ? revenue.items : []);
    this.revenueChartLabels = days.map(d => d.label);
    this.revenueChartValues = days.map(d => d.total);
    this.revenueWeekTotal = days.reduce((a, d) => a + d.total, 0);
    this.revenueFailed = revenue.state === 'failed';
    this.revenueUnavailable = REVENUE_UNAVAILABLE[revenue.state] ?? '';

    const revTrend = this.revenueTrend(revenue);
    this.revenueWeekTrend = revTrend.label ?? '';
    this.revenueWeekTrendUp = revTrend.up;
    this.revenueWeekTrendDetail = revTrend.detail ?? '';

    const inUse = summary?.activeTrips || 0;
    const pending = summary?.pendingBookings || 0;
    const available = Math.max(0, (summary?.totalVehicles || 0) - inUse);
    this.fleetChartValues = [inUse, available, pending];
  }

  /**
   * Bookings by status ("Last 30 days") comes from the 30-day report and nothing else. A report of
   * all zeros is an empty period; a failed report is said to have failed. No other source (such as
   * the latest-bookings list, which can hold bookings of any date) is ever drawn under that label.
   */
  private applyBookingStatus(report: BookingReport[] | null, unavailable = ''): void {
    this.bookingStatusLoading = false;
    this.bookingStatusUnavailable = unavailable;
    this.bookingStatusFailed = report === null && !unavailable;
    const withCount = (report ?? []).filter(r => r.count > 0);
    this.bookingChartLabels = withCount.map(r => r.status);
    this.bookingChartValues = withCount.map(r => r.count);
    this.bookingChartTotal = this.bookingChartValues.reduce((a, n) => a + n, 0);
  }

  private bookingsToTasks(list: Booking[], take: number): TaskItem[] {
    const todayKey = this.localDateKey(new Date());
    const actionable = list
      .filter(b => b.status === 'Pending' || b.status === 'Confirmed')
      .sort((a, b) => (a.pickupTime || '').localeCompare(b.pickupTime || ''));

    const todayFirst = [
      ...actionable.filter(b => (b.pickupTime || '').slice(0, 10) === todayKey),
      ...actionable.filter(b => (b.pickupTime || '').slice(0, 10) !== todayKey)
    ];

    return todayFirst.slice(0, take).map(b => ({
      id: b.id,
      title: b.routeName || 'Booking',
      subtitle: `${b.bookingNumber || '—'} · Pickup ${this.formatDate(b.pickupTime)} · ${b.customerName || 'Customer'}`,
      priority: (b.pickupTime || '').slice(0, 10) === todayKey || b.status === 'Pending' ? 'high' as const : 'medium' as const,
      done: false,
      status: b.status
    }));
  }

  private bookingsToAssignedTasks(list: Booking[]): AssignedTask[] {
    return list
      .filter(b => !!b.driverName)
      .map(b => ({
        id: b.id,
        title: (b.bookingNumber || 'Booking') + ' — ' + (b.routeName || ''),
        subtitle: 'Pickup ' + this.formatDate(b.pickupTime),
        meta: b.driverName,
        avatarInitials: this.initials(b.driverName),
        done: b.status === 'Completed',
        status: b.status,
        priority: this.priorityFromStatus(b.status),
        pickupKey: (b.pickupTime || '').slice(0, 10)
      }));
  }

  private applyAssignedFilter(): void {
    const todayKey = this.localDateKey(new Date());
    let filtered = this.allAssignedTasks;
    if (this.assignedFilter === 'Today') {
      // Today pickups + currently running trips only (not old Confirmed rows).
      filtered = this.allAssignedTasks.filter(
        t => t.pickupKey === todayKey || this.isInProgressStatus(t.status)
      );
    } else if (this.assignedFilter === 'Upcoming') {
      filtered = this.allAssignedTasks.filter(
        t => !!t.pickupKey && t.pickupKey >= todayKey && !t.done && !this.isInProgressStatus(t.status)
      );
    }
    this.assignedTasks = filtered.slice(0, 8);
  }

  private isInProgressStatus(status?: string): boolean {
    const s = (status || '').toLowerCase();
    return s === 'started' || s.includes('progress') || s.includes('enroute') || s.includes('pickup');
  }

  private priorityFromStatus(status?: string): 'high' | 'medium' | 'low' | undefined {
    const s = (status || '').toLowerCase();
    if (s.includes('pending') || s.includes('cancel')) return 'high';
    if (s.includes('active') || s.includes('start') || s.includes('confirm')) return 'medium';
    if (s.includes('complete')) return 'low';
    return undefined;
  }

  private money(v: number): string {
    return formatMoney(v, DEFAULT_CURRENCY);
  }

  private formatDate(iso: string): string {
    try {
      const d = new Date(iso);
      return d.toLocaleString(undefined, { month: 'short', day: '2-digit', hour: '2-digit', minute: '2-digit' });
    } catch { return iso; }
  }

  private initials(name?: string): string {
    return (name || '').split(' ').map(p => p[0]).slice(0, 2).join('').toUpperCase();
  }

  onTaskToggle(t: TaskItem): void {
    if (typeof t.id === 'number' && t.id > 0) {
      this.router.navigate(['/bookings', t.id]);
      return;
    }
    if (t.status === 'AR') {
      this.router.navigate(['/invoices']);
      return;
    }
    if (t.status === 'Assignment') {
      this.router.navigate(['/fleet/assignments']);
      return;
    }
    this.router.navigate(['/bookings'], { queryParams: { status: 'Pending' } });
  }

  onAssignedFilter(f: string): void {
    this.assignedFilter = f;
    this.applyAssignedFilter();
  }

  onQuickAction(app: QuickLaunchApp): void {
    if (app.route) this.router.navigateByUrl(app.route);
  }

  onGpsStripClick(): void {
    this.router.navigate(['/gps-tracking/live']);
  }

  onRecentBookingClick(booking: Booking): void {
    this.router.navigate(['/bookings', booking.id]);
  }

  onViewBooking(booking: Booking): void {
    this.router.navigate(['/bookings', booking.id]);
  }

  onEditBooking(booking: Booking): void {
    this.router.navigate(['/bookings', booking.id, 'edit']);
  }

  onAssignBooking(booking: Booking): void {
    this.router.navigate(['/bookings', booking.id], { queryParams: { tab: 'assign' } });
  }

  onViewAllBookings(): void {
    this.router.navigate(['/bookings']);
  }
}
