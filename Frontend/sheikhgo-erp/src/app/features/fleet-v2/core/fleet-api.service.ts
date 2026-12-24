import { Injectable, inject } from '@angular/core';
import { Observable, catchError, combineLatest, concatMap, forkJoin, from, map, of, shareReplay, startWith, switchMap, tap, throwError, timeout, toArray } from 'rxjs';
import { EMPTY_ASSIGNMENT_FILTERS, FleetAssignment } from '../../../core/models/fleet-assignment.model';
import { DriverListItem, DriverStatus, normalizeDriverStatus } from '../../../core/models/driver.model';
import { DriverScore, Geofence as GpsGeofence, VehicleLocation } from '../../../core/models/gps-tracking.model';
import { corridorFromGeofence } from '../../../core/google-maps/gmap-geofence-layer';
import { ringFromGeoJson } from '../../../modules/gps-tracking/geofences/geofence-geometry.util';
import { Branch, Department } from '../../../core/models/platform.model';
import { MaintenanceStatus, VehicleDocument, VehicleListItem, VehicleStatus, normalizeVehicleStatus, normalizeFuelType, FuelType } from '../../../core/models/vehicle.model';
import { PagedResult } from '../../../core/models/common.model';
import { AuditLogService } from '../../../core/services/audit-log.service';
import { AuthService } from '../../../core/services/auth.service';
import { DriverService } from '../../../core/services/driver.service';
import { FleetAssignmentService } from '../../../core/services/fleet-assignment.service';
import { GlobalSearchService } from '../../../core/services/global-search.service';
import { GpsTrackingService } from '../../../core/services/gps-tracking.service';
import { LookupService } from '../../../core/services/lookup.service';
import { MaintenanceService } from '../../../core/services/maintenance.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SmartAlertService } from '../../../core/services/smart-alert.service';
import { TenantConfigService } from '../../../core/services/tenant-config.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { TenantTimeService } from '../../../core/services/tenant-time.service';
import { VehicleService } from '../../../core/services/vehicle.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { resolveDriverPhotoUrl, resolveVehicleImageUrl } from '../../../core/utils/upload-url.util';
import { activeTimeZone, fromZonedDateTimeLocal, toZonedDateInput, zonedAddDays, zonedEndOfDay, zonedStartOfDay } from '../../../core/utils/zoned-time.util';
import { FleetService } from '../../../modules/fleet-management/services/fleet.service';
import * as B from './erp-bridge';
import { FleetLiveService } from './fleet-live.service';
import * as M from './models';
import { TenantService } from './tenant.service';
import { ToastService } from './toast.service';
import { trackerModel } from './tracker-catalog';

/** Thrown for design features the ERP API does not have yet; the screen shows the message as a toast. */
export class NotAvailableError extends Error {}

interface Snapshot { vehicles: VehicleListItem[]; locations: VehicleLocation[]; branches: Branch[]; departments: Department[]; live: M.VehicleLive[]; }

const AVATAR_COLORS = ['#0B7A70', '#1D4ED8', '#6D28D9', '#B45309', '#0E3D3A', '#BE185D'];
const VIEWS_KEY = 'sg.fleet-v2.views';
const PAGE = 200;
/** The ranking can take ~50 s on the shared VM; screens never wait longer than this for safety scores. */
export const SCORES_TIMEOUT_MS = 10_000;

/**
 * Fleet-v2 data layer. Same method signatures the redesigned screens were built against, implemented on
 * the ERP's existing services and endpoints (VehicleService, DriverService, FleetAssignmentService,
 * GpsTrackingService, …). Tenant comes from the global TenantContextService through the ERP interceptor;
 * nothing here sends a tenant in a body or query string except the SUPER_ADMIN act-as scope the ERP
 * services already accept.
 */
/**
 * A geofence for the fleet live map: a route corridor (LineString centre line + width), a polygon or rectangle
 * (outer ring), or a circle. Coordinates are [lat, lng].
 */
export function toFleetGeofence(f: GpsGeofence): M.Geofence {
  const base = { id: f.id, name: f.name, lat: f.centerLat, lng: f.centerLng, radiusM: f.radiusMeters };
  const corridor = corridorFromGeofence(f);
  if (corridor) {
    return { ...base, kind: 'corridor', polygon: null, line: corridor.path.map((p) => [p.lat, p.lng]), widthM: corridor.widthMeters };
  }
  const ring = ringFromGeoJson(f.geoJson);
  const polygon = ring ? ring.map((p) => [p.lat, p.lng]) : null;
  return { ...base, kind: polygon ? 'polygon' : f.radiusMeters ? 'circle' : 'unknown', polygon };
}

@Injectable({ providedIn: 'root' })
export class FleetApi {
  private readonly vehiclesSvc = inject(VehicleService);
  private readonly driversSvc = inject(DriverService);
  private readonly assignSvc = inject(FleetAssignmentService);
  private readonly gps = inject(GpsTrackingService);
  private readonly platform = inject(PlatformService);
  private readonly alertsSvc = inject(SmartAlertService);
  private readonly searchSvc = inject(GlobalSearchService);
  private readonly auditSvc = inject(AuditLogService);
  private readonly maintSvc = inject(MaintenanceService);
  private readonly lookups = inject(LookupService);
  private readonly fleetSvc = inject(FleetService);
  private readonly auth = inject(AuthService);
  private readonly ctx = inject(TenantContextService);
  private readonly config = inject(TenantConfigService);
  private readonly time = inject(TenantTimeService);
  private readonly tenant = inject(TenantService);
  private readonly live = inject(FleetLiveService);
  private readonly toast = inject(ToastService);

  private snap?: { key: string; at: number; obs: Observable<Snapshot> };
  private scores?: { key: string; obs: Observable<Map<number, DriverScore>>; done: boolean };

  /* ================================================================== shell & tenants */

  shell(): Observable<M.ShellStatus> {
    const scope = this.tenant.scopeId();
    return forkJoin({
      status: this.gps.getFleetStatusLocal(scope).pipe(catchError(() => of(null))),
      traccar: this.gps.getTraccarStatus().pipe(catchError(() => of(null))),
      unread: this.alertsSvc.getNewCount().pipe(catchError(() => of(0))),
      branding: this.config.loadBranding(),
    }).pipe(map(({ status, traccar, unread, branding }) => {
      if (branding?.effectiveTimeZone) this.time.setCompanyTimeZone(branding.effectiveTimeZone);
      const user = this.auth.getCurrentUser();
      const name = this.ctx.isAllCompanies ? 'All companies' : this.ctx.currentTenant?.name ?? branding?.name ?? 'Company';
      const tz = activeTimeZone();
      const counts: M.LiveCounts = status
        ? { total: status.totalVehicles, moving: status.moving, idle: status.idle, parked: status.parked, offline: status.offline + status.neverSeen, noGps: Math.max(0, status.totalVehicles - status.online - status.offline - status.neverSeen), live: status.online }
        : { total: 0, moving: 0, idle: 0, parked: 0, offline: 0, noGps: 0, live: 0 };
      const branches = this.tenant.branchIds();
      return {
        tenantId: this.ctx.currentTenantId, tenantName: name, tenantInitials: B.initialsOf(name),
        tenantColor: AVATAR_COLORS[(this.ctx.currentTenantId ?? 0) % AVATAR_COLORS.length],
        branchLabel: branches.length ? `${branches.length} branch${branches.length > 1 ? 'es' : ''}` : null,
        counts, traccarConnected: traccar?.connected ?? false, unreadAlerts: unread,
        timeZoneId: tz, timeZoneLabel: tz.split('/').pop()?.replace(/_/g, ' ') ?? tz,
        userName: user?.fullName ?? '', userRole: (user?.roles?.[0] ?? '').replace(/_/g, ' '), userInitials: B.initialsOf(user?.fullName),
      } satisfies M.ShellStatus;
    }));
  }

  tenants(): Observable<M.TenantSwitcher> {
    return this.tenantCards().pipe(switchMap((t) => {
      const cur = t.companies.find((c) => c.isCurrent);
      if (!cur) return of(t);
      // branch counts for the open company come from its own fleet list
      return this.snapshot().pipe(map((s) => ({ ...t, companies: t.companies.map((c) => c !== cur ? c : {
        ...c,
        branches: s.branches.map((b) => ({ id: b.id, name: b.name, vehicles: s.vehicles.filter((v) => v.branchId === b.id).length })),
        serviceDue: s.live.filter((v) => v.flags.some((f) => f.code === 'service_due')).length,
      }) })), catchError(() => of(t)));
    }));
  }

  private tenantCards(): Observable<M.TenantSwitcher> {
    const role = (this.auth.getCurrentUser()?.roles?.[0] ?? '').replace(/_/g, ' ');
    if (!this.ctx.canUseSwitcher) {
      return this.shell().pipe(map((s) => ({
        totalVehiclesAllCompanies: s.counts.total, isSuperAdmin: false,
        companies: [{ id: s.tenantId ?? 0, name: s.tenantName, code: '', initials: s.tenantInitials, avatarColor: s.tenantColor, role, isCurrent: true,
          counts: s.counts, branches: [], alertsToday: s.unreadAlerts, serviceDue: 0, offlineTrackers: s.counts.offline }],
      })));
    }
    return this.platform.getSwitchableTenants().pipe(
      switchMap((rows) => {
        const list = rows.slice(0, 25);
        if (!list.length) return of({ rows, cards: [] as M.TenantCard[] });
        return forkJoin(list.map((r, i) => forkJoin({
          status: this.gps.getFleetStatusLocal(r.id).pipe(catchError(() => of(null))),
          branches: this.platform.getBranchesForTenant(r.id).pipe(catchError(() => of([] as Branch[]))),
        }).pipe(map(({ status, branches }): M.TenantCard => ({
          id: r.id, name: r.name, code: r.code ?? r.slug, initials: B.initialsOf(r.name), avatarColor: AVATAR_COLORS[i % AVATAR_COLORS.length],
          role, plan: r.subscriptionStatus ?? undefined, city: branches.find((b) => b.city)?.city ?? undefined,
          isCurrent: !this.ctx.isAllCompanies && this.ctx.currentTenantId === r.id,
          counts: status
            ? { total: status.totalVehicles, moving: status.moving, idle: status.idle, parked: status.parked, offline: status.offline + status.neverSeen, noGps: Math.max(0, status.totalVehicles - status.online - status.offline - status.neverSeen), live: status.online }
            : { total: 0, moving: 0, idle: 0, parked: 0, offline: 0, noGps: 0, live: 0 },
          branches: branches.map((b) => ({ id: b.id, name: b.name, vehicles: 0 })),
          alertsToday: status?.sos ?? 0, serviceDue: 0, offlineTrackers: status ? status.offline : 0,
        }))))).pipe(map((cards) => ({ rows, cards })));
      }),
      map(({ cards }) => ({ totalVehiclesAllCompanies: cards.reduce((a, c) => a + c.counts.total, 0), isSuperAdmin: true, companies: cards })),
    );
  }

  switchTenant(tenantId: number | null, branchIds: number[]): Observable<M.SwitchTenantResult> {
    return this.tenant.switch(tenantId, branchIds).pipe(map(() => ({ tenantId, name: this.ctx.currentTenant?.name ?? '', readOnly: tenantId == null, branchIds })));
  }

  search(q: string): Observable<M.GlobalSearchHit[]> {
    return this.searchSvc.search(q).pipe(map((rows) => rows
      .filter((r) => r.type === 'vehicle' || r.type === 'driver')
      .map((r) => ({ kind: r.type as 'vehicle' | 'driver', id: Number(r.id), title: r.title, subtitle: r.subtitle,
        route: `/${r.type === 'vehicle' ? 'vehicles' : 'drivers'}/${r.id}` }))));
  }

  alerts(vehicleId?: number, driverId?: number): Observable<M.AlertItem[]> {
    return this.gps.getAlertEvents(vehicleId, { driverId, limit: 50, tenantScopeId: this.tenant.scopeId() }).pipe(
      map((rows) => rows.map((e) => ({ id: e.id, atUtc: e.timestamp, kind: e.eventType, severity: (e.severity ?? 'info').toLowerCase(), text: e.message,
        vehiclePlate: e.registrationNumber ?? e.vehicleName ?? null, driverName: e.driverName ?? null }))),
      catchError(() => of([])),
    );
  }

  audit(entity: 'Vehicle' | 'Driver' | 'Assignment', id: number): Observable<M.AuditEntry[]> {
    if (entity === 'Assignment') {
      return this.assignSvc.changelog(id).pipe(map((rows) => rows.map((c) => ({ atUtc: c.createdAt, action: c.actionType, by: c.createdBy ?? '—', detail: c.reason ?? null }))));
    }
    return this.auditSvc.getAll({ entityName: entity, page: 1, pageSize: 100 }).pipe(
      map((p) => p.items.filter((a) => a.entityId === id).map((a) => ({ atUtc: a.createdAt, action: a.action, by: a.userName ?? '—', detail: null }))),
      catchError(() => of([])),
    );
  }

  /** Saved views live in this browser, per user and company — the ERP has no saved-view API. */
  saveView(screen: string, name: string, filterJson: string, _columnsJson?: string): Observable<number> {
    const all = this.loadViews();
    const id = Date.now();
    all.push({ id, screen, name, filterJson, owner: this.viewOwner() });
    this.storeViews(all);
    return of(id);
  }
  deleteView(id: number): Observable<void> { this.storeViews(this.loadViews().filter((v) => v.id !== id)); return of(undefined); }

  /* ================================================================== vehicles */

  liveMap(): Observable<M.LiveMap> {
    return forkJoin({
      s: this.snapshot(),
      fences: this.gps.getGeofences().pipe(catchError(() => of([]))),
    }).pipe(map(({ s, fences }) => ({
      // Drafts (no tracker, placeholder plates) stay in the register, not on the map.
      vehicles: s.live.filter((v) => !v.isDraft),
      counts: B.countsOf(s.live.filter((v) => !v.isDraft)),
      geofences: fences.filter((f) => f.isActive).map(toFleetGeofence),
    })));
  }

  register(q: { q?: string; type?: string; status?: M.LiveStatus | ''; branchId?: number | null; view?: string; page?: number; pageSize?: number; sort?: string }): Observable<M.VehicleRegister> {
    const scope = this.tenant.scopeId();
    return forkJoin({
      s: this.snapshot(),
      summary: this.vehiclesSvc.getSummary(scope),
      status: this.gps.getFleetStatusLocal(scope).pipe(catchError(() => of(null))),
    }).pipe(map(({ s, summary, status }) => {
      const byId = new Map(s.vehicles.map((v) => [v.id, v]));
      const rows = s.live.map((l) => B.registerRow(l, byId.get(l.id)));
      const builtIn: [string, string, (r: M.VehicleRegisterRow) => boolean][] = [
        ['all', 'All vehicles', () => true],
        ['attention', 'Needs attention', (r) => r.complianceState === 'warn' || r.live.status === 'Offline'],
        ['unassigned', 'Unassigned', (r) => !r.live.driverId],
        ['onroad', 'On the road', (r) => r.live.status === 'Moving'],
      ];
      const saved = this.loadViews().filter((v) => v.screen === 'vehicles.register' && v.owner === this.viewOwner());
      let list = rows.filter((builtIn.find((v) => v[0] === (q.view ?? 'all')) ?? builtIn[0])[2]);
      const term = (q.q ?? '').trim().toLowerCase();
      if (term) list = list.filter((r) => [r.live.plate, r.live.vehicleCode, r.vin, r.live.imei, r.live.sim, r.live.driverName, r.live.model].some((x) => x?.toLowerCase().includes(term)));
      if (q.type) list = list.filter((r) => r.live.vehicleType === q.type);
      if (q.status) list = list.filter((r) => r.live.status === q.status);
      if (q.branchId) list = list.filter((r) => r.live.branchId === q.branchId);
      const order = ['Moving', 'Idle', 'Parked', 'Offline', 'NoGps'];
      list.sort((a, b) => q.sort === 'plate' ? a.live.plate.localeCompare(b.live.plate)
        : q.sort === 'odometer' ? (b.live.odometerKm ?? -1) - (a.live.odometerKm ?? -1)
        : order.indexOf(a.live.status) - order.indexOf(b.live.status) || a.live.plate.localeCompare(b.live.plate));
      const pageSize = q.pageSize ?? 25, page = q.page ?? 1;
      const sdPlates = rows.filter((r) => r.live.flags.some((f) => f.code === 'service_due')).map((r) => r.live.plate);
      return {
        // KPI tiles come from server summaries (CLAUDE.md), not from this list.
        kpis: {
          totalFleet: summary.totalFleet, liveNow: status?.online ?? summary.gpsOnline, moving: status?.moving ?? 0, idle: status?.idle ?? 0, parked: status?.parked ?? 0,
          offlineTrackers: summary.gpsOffline, noTracker: summary.noTracker, serviceDue: summary.maintenanceDue, serviceDuePlates: sdPlates.slice(0, 6),
          documentAlerts: summary.insuranceExpired + summary.insuranceExpiringSoon,
        },
        views: [
          ...builtIn.map(([key, name, t]) => ({ key, name, count: rows.filter(t).length, builtIn: true })),
          ...saved.map((v) => ({ id: v.id, key: `saved:${v.id}`, name: v.name, count: 0, builtIn: false, filterJson: v.filterJson })),
        ],
        page: { items: list.slice((page - 1) * pageSize, page * pageSize), total: list.length, page, pageSize },
        branches: s.branches.map((b) => ({ id: b.id, name: b.name, vehicles: s.vehicles.filter((v) => v.branchId === b.id).length })),
        vehicleTypes: [...new Set(s.vehicles.map((v) => v.vehicleType).filter((t): t is string => !!t?.trim()))].sort(),
      };
    }));
  }

  vehicle(id: number): Observable<M.VehicleDetail> {
    return forkJoin({
      v: this.vehiclesSvc.getById(id),
      s: this.snapshot(),
      docs: this.vehiclesSvc.getDocuments(id).pipe(catchError(() => of([]))),
      asg: this.assignSvc.list({ ...EMPTY_ASSIGNMENT_FILTERS, vehicleId: String(id) }, 1, 20).pipe(catchError(() => of(null))),
      maint: this.vehiclesSvc.getMaintenance(id, 1, 50).pipe(catchError(() => of(null))),
    }).pipe(switchMap(({ v, s, docs, asg, maint }) => {
      const live = s.live.find((x) => x.id === id)
        ?? B.toVehicleLive(s.vehicles.find((x) => x.id === id) ?? { ...v, seatingCapacity: v.seatingCapacity, createdAt: v.createdAt } as VehicleListItem, undefined, null);
      const briefs = (asg?.items ?? []).map(B.toBrief);
      const current = briefs.find((a) => a.status === 'Active') ?? null;
      const driver$ = v.driverId ? this.driversSvc.getById(v.driverId).pipe(catchError(() => of(null))) : of(null);
      return this.withScores(driver$.pipe(map((d) => ({ d })))).pipe(map(({ d, scores }): M.VehicleDetail => ({
        live: { ...live, assignmentNumber: current?.number ?? null },
        vin: v.vin ?? null, make: v.make ?? null, modelName: v.model ?? null, color: v.color ?? null, seats: v.seatingCapacity ?? null,
        fuelType: FuelType[normalizeFuelType(v.fuelType)] ?? null, photoUrl: resolveVehicleImageUrl(v.imageUrl), fuelAverageKmL: v.fuelAverage || null,
        driver: d ? { id: d.id, name: d.fullName, initials: B.initialsOf(d.fullName), phoneMasked: B.maskPhone(d.phone), phoneE164: d.phone,
          licenseNo: d.licenseNumber, licenseExpiresOn: d.licenseExpiryDate, safetyScore: Math.round(scores.get(d.id)?.safetyScore ?? scores.get(d.id)?.score ?? 0) } : null,
        currentAssignment: current, serviceDue: B.isServiceDue({ ...v }),
        serviceIntervalKm: v.nextDueMileage ?? null,
        openMaintenance: (maint?.items ?? []).filter((m) => m.status === MaintenanceStatus.Scheduled || m.status === MaintenanceStatus.InProgress).length,
        tracker: { online: !!v.gpsOnline, imei: v.gpsImei ?? null, sim: v.gpsSim ?? null, model: [v.trackerBrand, v.trackerModel].filter(Boolean).join(' ') || v.trackerName || null,
          lastFixUtc: v.gpsLastSeenAt ?? v.locationLastUpdate ?? null, pingInterval: '—', ignitionInput: null },
        documents: B.vehicleDocuments(docs, v),
        assignments: briefs,
      })));
    }));
  }

  vehicleActivity(id: number, day?: string): Observable<M.TodayActivity> {
    const base = day ? fromZonedDateTimeLocal(day) ?? new Date() : new Date();
    const from = zonedStartOfDay(base), to = zonedEndOfDay(base);
    return forkJoin({
      pts: this.gps.getHistory(id, from, to).pipe(catchError(() => of([]))),
      trips: this.gps.getTrips(id, from, to, undefined, { page: 1, pageSize: 50 }).pipe(map((p) => p.items), catchError(() => of([]))),
    }).pipe(map(({ pts, trips }) => B.activityFromHistory(pts, from, to, trips)));
  }

  vehicleRoute(id: number, fromIso: string, toIso: string): Observable<M.RoutePoint[]> {
    return this.gps.getHistory(id, new Date(fromIso), new Date(toIso)).pipe(map((pts) => pts
      .filter((p) => p.latitude || p.longitude)
      .map((p) => ({ atUtc: p.timestamp, lat: p.latitude, lng: p.longitude, speedKmh: Number(p.speed) || 0, course: p.heading ?? null, ignition: p.ignition ?? null }))));
  }

  vehicleTrips(id: number, days = 30): Observable<M.TripRow[]> {
    const to = new Date(), from = new Date(to.getTime() - days * 86_400_000);
    return this.gps.getTrips(id, from, to, undefined, { page: 1, pageSize: 50, sortBy: 'startTime', sortDir: 'desc' }).pipe(map((p) => p.items.map(B.vehicleTripRow)));
  }

  /** "Fleet groups" are the ERP's departments. */
  groups(): Observable<M.VehicleGroup[]> {
    return this.snapshot().pipe(map((s) => s.departments.filter((d) => d.isActive).map((d) => ({
      id: d.id, name: d.name, branchName: s.branches.find((b) => b.id === d.branchId)?.name ?? null,
      vehicles: s.vehicles.filter((v) => v.departmentId === d.id).length,
    }))));
  }
  createGroup(name: string, _branchId?: number | null): Observable<number> {
    return this.write(this.platform.createDepartment({ name }));
  }
  moveToGroup(vehicleIds: number[], groupId: number | null, newGroupName?: string): Observable<number> {
    const target$ = groupId != null ? of(groupId) : newGroupName ? this.createGroup(newGroupName) : throwError(() => new NotAvailableError('Pick a group'));
    return this.write(target$.pipe(switchMap((dep) => from(vehicleIds).pipe(
      concatMap((id) => this.vehiclesSvc.getById(id).pipe(switchMap((v) => this.vehiclesSvc.update({ id, vehicle: {
        name: v.name, registrationNumber: v.registrationNumber, model: v.model, year: v.year, seatingCapacity: v.seatingCapacity, fuelAverage: v.fuelAverage,
        fuelType: v.fuelType, currentMileage: v.currentMileage, insuranceExpiryDate: v.insuranceExpiryDate, vehicleCode: v.vehicleCode, vin: v.vin, make: v.make,
        color: v.color, vehicleType: v.vehicleType, engineNo: v.engineNo, chassisNo: v.chassisNo, purchaseDate: v.purchaseDate, purchasePrice: v.purchasePrice,
        purchaseCurrencyCode: v.purchaseCurrencyCode, branchId: v.branchId, departmentId: dep, status: normalizeVehicleStatus(v.status),
      } })))),
      toArray(), map((r) => r.length), tap(() => this.invalidate()),
    ))));
  }

  compliance(): Observable<M.ComplianceRow[]> {
    return forkJoin({ s: this.snapshot(), docs: this.fleetSvc.getComplianceDocuments() }).pipe(map(({ s, docs }) => s.vehicles.map((v) => {
      const mine = docs.filter((d) => d.entityType === 'Vehicle' && (d.entityName === v.registrationNumber || d.entityName === v.name));
      const documents = B.vehicleDocuments(mine.map((d) => ({ id: d.id, vehicleId: v.id, documentType: d.documentType, fileUrl: d.fileUrl, expiryDate: d.expiryDate })), v);
      const overall = documents.some((d) => d.state === 'Expired') ? 'expired' : documents.some((d) => d.state !== 'Valid') ? 'attention' : 'ok';
      return { vehicleId: v.id, plate: v.registrationNumber, documents, overall } satisfies M.ComplianceRow;
    })));
  }

  /** Branches and departments (the snapshot's) and the currencies a purchase price can be in. */
  formChoices(): Observable<M.FormChoices> {
    return forkJoin({
      s: this.snapshot(),
      currencies: this.lookups.getCurrencies().pipe(catchError(() => of([]))),
    }).pipe(map(({ s, currencies }) => ({
      branches: s.branches.map((b) => ({ id: b.id, name: b.name })),
      departments: s.departments.filter((d) => d.isActive).map((d) => ({ id: d.id, name: d.name, branchId: d.branchId ?? null })),
      currencies: currencies.map((c) => ({ code: c.code, name: c.name })),
    })));
  }

  /** Trackers in GPS → Devices that are active and on no vehicle, as the old form listed them. */
  freeTrackers(): Observable<M.FreeTracker[]> {
    return this.gps.getDevices().pipe(
      map((ds) => ds.filter((d) => !d.vehicleId && d.isActive).map((d) => ({ id: d.id, label: `${d.name} · ${d.uniqueId}` }))),
      catchError(() => of([])));
  }

  /** Vehicle types for the form: the usual ones plus whatever this fleet already uses (e.g. "MOTOR CAR"). */
  vehicleTypes(): Observable<string[]> {
    return this.snapshot().pipe(map((s) => s.vehicles.map((v) => v.vehicleType?.trim()).filter((t): t is string => !!t)), catchError(() => of([] as string[])));
  }

  /** The stored vehicle as the form edits it: every field the old vehicle form had, plus the tracker. */
  vehicleForm(id: number): Observable<M.CreateVehicleData> {
    return forkJoin({
      v: this.vehiclesSvc.getById(id),
      docs: this.vehiclesSvc.getDocuments(id).pipe(catchError(() => of([] as VehicleDocument[]))),
    }).pipe(map(({ v, docs }): M.CreateVehicleData => ({
      name: v.name ?? null, registrationNo: v.registrationNumber, vehicleCode: v.vehicleCode ?? null, vin: v.vin ?? null, make: v.make ?? null, model: v.model ?? null,
      year: v.year ?? null, color: v.color ?? null, vehicleType: v.vehicleType ?? null, fuelType: FuelType[normalizeFuelType(v.fuelType)] ?? null,
      seats: v.seatingCapacity ?? null, branchId: v.branchId ?? null, fleetGroupId: v.departmentId ?? null,
      fuelAverage: v.fuelAverage ?? null, currentMileage: v.currentMileage ?? null, payloadKg: v.payloadKg ?? null, chassisNo: v.chassisNo ?? null, engineNo: v.engineNo ?? null,
      purchaseDate: v.purchaseDate?.slice(0, 10) ?? null, purchasePrice: v.purchasePrice ?? null, purchaseCurrencyCode: v.purchaseCurrencyCode ?? null,
      insuranceExpiryDate: v.insuranceExpiryDate?.slice(0, 10) ?? null, status: normalizeVehicleStatus(v.status),
      imei: v.gpsImei ?? null, sim: v.gpsSim ?? null, deviceModel: v.trackerModel ?? null, serviceIntervalKm: v.nextDueMileage ?? null,
      trackerLinked: !!v.gpsDeviceId,
      registrationExpiryDate: expiryOf(docs, 'Registration'), roadTaxExpiryDate: expiryOf(docs, 'RoadTax'), fitnessExpiryDate: expiryOf(docs, 'Fitness'),
    })));
  }

  /**
   * With a tracker (an IMEI to register, or one picked from GPS → Devices) the vehicle is created and the tracker
   * linked the way the old register wizard did it; without one it is saved as a Draft
   * (not assignable). Then a service interval becomes a mileage maintenance schedule and the registration, road tax
   * and fitness expiry dates go on those documents. A failed step keeps the vehicle and says what was not saved.
   */
  createVehicle(d: M.CreateVehicleData): Observable<number> {
    const vehicle = { name: d.name?.trim() || defaultVehicleName(d), ...vehicleFields(d) };
    const create$ = hasTracker(d) ? this.vehiclesSvc.create({ vehicle }) : this.vehiclesSvc.createDraft(vehicle);
    return this.write(create$).pipe(
      switchMap((id) => this.afterSave(id, d, { tracker: true, schedule: true }).pipe(map(() => id))),
      tap(() => this.invalidate()));
  }

  updateVehicle(id: number, d: M.CreateVehicleData): Observable<void> {
    return this.write(this.vehiclesSvc.getById(id).pipe(
      switchMap((v) => this.vehiclesSvc.update({ id, vehicle: {
        name: d.name?.trim() || v.name, ...vehicleFields(d),
        // "Keep current" in the form: no fuel picked keeps the stored one
        ...(d.fuelType ? {} : { fuelType: v.fuelType }),
        status: d.status != null ? (d.status as VehicleStatus) : normalizeVehicleStatus(v.status),
      } }).pipe(
        // A tracker is only linked here when none is: changing one stays in GPS → Devices.
        switchMap(() => this.afterSave(id, d, { tracker: !v.gpsDeviceId, schedule: false })))),
      map(() => undefined), tap(() => this.invalidate())));
  }

  /** Soft-deletes a vehicle (backend sets IsDeleted=1 and unlinks its tracker). Clears caches so lists refresh. */
  deleteVehicle(id: number): Observable<void> {
    return this.write(this.vehiclesSvc.delete(id)).pipe(map(() => undefined), tap(() => this.invalidate()));
  }

  /** The steps after the vehicle itself is saved. Each one that fails is reported; the vehicle stays and the rest still run. */
  private afterSave(vehicleId: number, d: M.CreateVehicleData, what: { tracker: boolean; schedule: boolean }): Observable<void> {
    const plate = d.registrationNo.trim().toUpperCase();
    const step = (call: Observable<unknown>, failed: string) =>
      call.pipe(catchError((e) => { this.toast.error(`${plate} saved, but ${failed}: ${apiErrorMessage(e)}`); return of(null); }));
    const steps: Observable<unknown>[] = [];
    if (what.tracker && hasTracker(d)) steps.push(step(this.linkTracker(vehicleId, d), 'the tracker was not linked'));
    const km = Number(d.serviceIntervalKm);
    if (what.schedule && Number.isFinite(km) && km > 0) {
      steps.push(step(this.maintSvc.createSchedule({ vehicleId, serviceTypeName: 'General service', intervalType: 'Mileage', intervalValue: Math.round(km), priority: 'Medium' }),
        'the service interval was not saved'));
    }
    const docs = expiryDocuments(d);
    if (docs.length) steps.push(step(forkJoin(docs.map((x) => this.vehiclesSvc.addDocument(vehicleId, x))), 'the expiry dates were not saved'));
    return steps.length ? from(steps).pipe(concatMap((x) => x), toArray(), map(() => undefined)) : of(undefined);
  }

  /** The tracker the form names: one picked from GPS → Devices, or the IMEI registered as a new one and linked. */
  private linkTracker(vehicleId: number, d: M.CreateVehicleData): Observable<unknown> {
    if (d.existingDeviceId) return this.vehiclesSvc.assignGps(vehicleId, { gpsDeviceId: d.existingDeviceId });
    const catalog = trackerModel(d.deviceModel);
    return this.gps.registerTracker({
      name: d.deviceName?.trim() || d.registrationNo.trim().toUpperCase(), uniqueId: d.imei!.trim(), category: 'car', trackerModelId: 0,
      trackerModelKey: catalog.key, phone: d.sim?.trim() || undefined, vendor: catalog.vendor, supportsEngineCutoff: false, vehicleId,
    }).pipe(
      switchMap((r) => {
        const deviceId = typeof r === 'number' ? r : Number((r as { id?: number } | null)?.id);
        if (!Number.isFinite(deviceId) || deviceId <= 0) return throwError(() => new Error('no device id was returned'));
        // Register may already link the vehicle; assign only when it did not.
        return this.vehiclesSvc.getGps(vehicleId).pipe(catchError(() => of(null)),
          switchMap((g) => g?.gpsDeviceId === deviceId ? of(true) : this.vehiclesSvc.assignGps(vehicleId, { gpsDeviceId: deviceId })));
      }));
  }

  /** Uploads a photo and makes it the vehicle's main picture (the old wizard's image gallery did the same). */
  uploadVehiclePhoto(vehicleId: number, file: File): Observable<void> {
    return this.write(this.vehiclesSvc.uploadDocument(vehicleId, file, 'VehicleImage').pipe(
      switchMap((r) => {
        const doc = ((r as unknown as { data?: { documentId?: number } })?.data ?? r) as { documentId?: number };
        return doc?.documentId ? this.vehiclesSvc.setPrimaryVehicleImage(vehicleId, doc.documentId) : of(true);
      }),
      map(() => undefined), tap(() => this.invalidate())));
  }

  /** CSV of the current fleet (or the selected rows) built from the list the user can see. */
  exportVehicles(ids?: number[]): Observable<Blob> {
    return this.snapshot().pipe(map((s) => {
      const rows = s.live.filter((l) => !ids?.length || ids.includes(l.id));
      const esc = (x: unknown) => { const t = String(x ?? ''); const safe = /^[=+\-@\t\r]/.test(t) ? `'${t}` : t; return /[",\n]/.test(safe) ? `"${safe.replace(/"/g, '""')}"` : safe; };
      const head = ['Plate', 'Code', 'Model', 'Year', 'Type', 'Status', 'Driver', 'Branch', 'Odometer km', 'Last fix (UTC)'];
      const lines = rows.map((r) => [r.plate, r.vehicleCode, r.model, r.year, r.vehicleType, r.status, r.driverName, r.branchName, r.odometerKm, r.lastFixUtc].map(esc).join(','));
      return new Blob(['﻿' + [head.join(','), ...lines].join('\n')], { type: 'text/csv;charset=utf-8' });
    }));
  }

  /** One scheduled Maintenance record per vehicle (the ERP's service schedule). */
  scheduleService(vehicleIds: number[], dueOn: string, note?: string): Observable<void> {
    return this.write(from(vehicleIds).pipe(
      concatMap((vehicleId) => this.maintSvc.create({ maintenance: { vehicleId, description: note?.trim() || 'Scheduled service', cost: 0, maintenanceDate: dueOn, nextDueDate: dueOn } })),
      toArray(), map(() => undefined), tap(() => this.invalidate())));
  }

  yardMove(_vehicleId: number): Observable<void> { return this.unavailable('Yard moves are not in the ERP yet.'); }
  share(_vehicleId: number, _hours = 4): Observable<M.ShareLink> {
    return this.unavailable('Live links are shared per trip — open the trip and use “Share tracking link”.');
  }

  uploadVehicleFile(vehicleId: number, docType: string, file: File, expiresOn?: string | null): Observable<void> {
    return this.write(this.vehiclesSvc.uploadDocument(vehicleId, file, docType, expiresOn ?? undefined).pipe(map(() => undefined)));
  }

  /* ================================================================== drivers */

  roster(q: { availability?: M.DriverAvailability | ''; q?: string; branchId?: number | null }): Observable<M.DriverRoster> {
    const branchId = q.branchId ?? undefined;
    return this.withScores(forkJoin({
      drivers: this.allDrivers(),
      stats: this.driversSvc.getStats(branchId),
      s: this.snapshot(),
      asg: this.assignSvc.list({ ...EMPTY_ASSIGNMENT_FILTERS, status: 'Active' }, 1, 200).pipe(map((p) => p.items), catchError(() => of([] as FleetAssignment[]))),
      today: this.gps.getTrips(undefined, zonedStartOfDay(new Date()), new Date(), undefined, { page: 1, pageSize: 500 }).pipe(map((p) => p.items), catchError(() => of([]))),
    })).pipe(map(({ drivers, stats, scores, s, asg, today }) => {
      const liveById = new Map(s.live.map((v) => [v.id, v]));
      const todayBy = new Map<string, { driveMin: number; km: number }>();
      for (const t of today) {
        const k = (t.driverName ?? '').trim().toLowerCase(); if (!k) continue;
        const cur = todayBy.get(k) ?? { driveMin: 0, km: 0 };
        todayBy.set(k, { driveMin: cur.driveMin + (t.durationMinutes || 0), km: cur.km + (t.distanceKm || 0) });
      }
      const all = drivers.map((d) => B.toDriverRow(d, scores.has(d.id) ? Math.round(scores.get(d.id)!.safetyScore ?? scores.get(d.id)!.score) : null,
        d.assignedVehicleId ? liveById.get(d.assignedVehicleId) : null, todayBy.get(d.fullName.trim().toLowerCase())));
      // a driver holding more than one active assignment → "Also on …"
      for (const r of all) {
        const mine = asg.filter((a) => a.driverId === r.id);
        if (mine.length > 1) r.conflictWith = mine.filter((a) => a.vehicleId !== r.vehicleId).map((a) => a.vehicleRegistration || a.vehicleName).join(', ') || null;
      }
      let rows = all;
      if (q.branchId) rows = rows.filter((r) => r.branchId === q.branchId);
      if (q.availability) rows = rows.filter((r) => r.availability === q.availability);
      const term = (q.q ?? '').trim().toLowerCase();
      if (term) {
        const full = new Map(drivers.map((d) => [d.id, d]));
        rows = rows.filter((r) => [r.name, full.get(r.id)?.phone, r.licenseNo, r.vehiclePlate].some((x) => x?.toLowerCase().includes(term)));
      }
      const scored = all.filter((r) => scores.has(r.id));
      const attention: M.AttentionItem[] = [];
      for (const r of all) {
        if (r.conflictWith) attention.push({ kind: 'conflict', severity: 'danger', title: `${r.name} is on two vehicles`, detail: `Also on ${r.conflictWith}`, actionLabel: 'Open', actionRoute: `/drivers/${r.id}`, driverId: r.id });
        if (r.licenseSeverity === 2) attention.push({ kind: 'license_expired', severity: 'danger', title: `${r.name} · license expired`, detail: `Cannot be dispatched until renewed`, actionLabel: 'Update', actionRoute: `/drivers/${r.id}/licenses`, driverId: r.id });
        else if (r.licenseSeverity === 1) attention.push({ kind: 'license_expiring', severity: 'warn', title: `${r.name} · license expiring`, detail: `Expires ${r.licenseExpiresOn?.slice(0, 10) ?? ''}`, actionLabel: 'Update', actionRoute: `/drivers/${r.id}/licenses`, driverId: r.id });
        if (r.verification === 'Pending') attention.push({ kind: 'verification', severity: 'info', title: `${r.name} · verification pending`, detail: 'Documents waiting for review', actionLabel: 'Review now', actionRoute: `/drivers/verification`, driverId: r.id });
      }
      return {
        kpis: {
          roster: stats.totalDrivers, active: stats.active, offDuty: stats.offDuty, onTrip: stats.onTrip,
          utilizationPct: stats.active ? Math.round((stats.onTrip / stats.active) * 100) : 0,
          available: stats.available, availableNames: all.filter((r) => r.availability === 'Available' && !r.blocked).slice(0, 3).map((r) => r.name.split(' ')[0]),
          avgSafety: scored.length ? Math.round(scored.reduce((a, r) => a + r.safetyScore, 0) / scored.length) : 0,
          cannotDispatch: stats.suspended + stats.onLeave + stats.licensesExpired, needsReview: stats.pendingVerification,
        },
        rows, attention: attention.slice(0, 8),
        dutyOnTrip: stats.onTrip, dutyAvailable: stats.available, dutyOff: Math.max(0, stats.totalDrivers - stats.onTrip - stats.available),
        branches: s.branches.map((b) => ({ id: b.id, name: b.name, vehicles: drivers.filter((d) => d.branchId === b.id).length })),
      };
    }));
  }

  driver(id: number): Observable<M.DriverDetail> {
    const now = new Date(), weekStart = new Date(now.getTime() - 6 * 86_400_000);
    // The performance detail runs the same ranking as the scores, so it gets the same timeout and
    // the profile renders without it first.
    const live$ = combineLatest([
      this.scoresLive(),
      this.gps.getDriverPerformanceDetail(id, undefined, this.tenant.scopeId()).pipe(timeout(SCORES_TIMEOUT_MS), catchError(() => of(null)), startWith(null)),
    ]);
    return forkJoin({
      d: this.driversSvc.getById(id),
      docs: this.driversSvc.getDocuments(id).pipe(catchError(() => of([]))),
      asg: this.assignSvc.list({ ...EMPTY_ASSIGNMENT_FILTERS, driverId: String(id) }, 1, 20).pipe(map((p) => p.items), catchError(() => of([] as FleetAssignment[]))),
      trips: this.gps.getTrips(undefined, zonedStartOfDay(weekStart), now, { driverId: id }, { page: 1, pageSize: 100 }).pipe(map((p) => p.items), catchError(() => of([]))),
      s: this.snapshot(),
    }).pipe(switchMap((base) => live$.pipe(map(([scores, detail]) => ({ ...base, scores, detail })))), map(({ d, scores, detail, docs, asg, trips, s }) => {
      const score = detail?.score ?? scores.get(id) ?? null;
      const live = d.assignedVehicleId ? s.live.find((v) => v.id === d.assignedVehicleId) ?? null : null;
      const listItem = { ...d, licenseExpired: d.licenseExpired, licenseExpiringSoon: d.licenseExpiringSoon } as unknown as DriverListItem;
      const todayKey = new Date().toDateString();
      const todayTrips = trips.filter((t) => new Date(t.startTime).toDateString() === todayKey);
      const row = B.toDriverRow(listItem, score ? Math.round(score.safetyScore ?? score.score) : null, live,
        { driveMin: todayTrips.reduce((a, t) => a + t.durationMinutes, 0), km: Math.round(todayTrips.reduce((a, t) => a + t.distanceKm, 0)) });
      row.phone = d.phone; // the profile is opened by someone allowed to call the driver
      const days: M.DayHours[] = [];
      for (let i = 6; i >= 0; i--) {
        const day = new Date(now.getTime() - i * 86_400_000);
        const mins = trips.filter((t) => new Date(t.startTime).toDateString() === day.toDateString()).reduce((a, t) => a + t.durationMinutes, 0);
        days.push({ day: day.toLocaleDateString('en-US', { weekday: 'short', timeZone: activeTimeZone() }), date: day.toISOString().slice(0, 10), hours: Math.round((mins / 60) * 10) / 10, isToday: i === 0 });
      }
      const briefs = asg.map(B.toBrief);
      const fields = [d.phone, d.address, d.branchId, d.hireDate, d.emergencyContact, d.licenseNumber, d.licenseExpiryDate, d.cnic, d.photoUrl, d.dateOfBirth];
      return {
        row, address: d.address ?? null, branchName: d.branchName ?? null, department: d.departmentName ?? null, hireDate: d.hireDate ?? null,
        emergencyContact: [d.emergencyContactName, d.emergencyContact].filter(Boolean).join(' · ') || null, phoneE164: d.phone,
        profileCompletePct: Math.round((fields.filter((f) => f != null && f !== '').length / fields.length) * 100),
        currentAssignment: briefs.find((a) => a.status === 'Active') ?? null,
        currentVehicleModel: live?.model ?? d.assignedVehicleModel ?? null, currentVehiclePlace: live?.address ?? null, currentVehicleStatus: live?.status ?? null,
        safety: {
          score: score ? Math.round(score.score) : 0, gpsSafety: score ? Math.round(score.safetyScore ?? score.score) : 0,
          compliance: d.licenseExpired ? 0 : B.verificationOf(d.verificationStatus) === 'Verified' ? 100 : 50,
          rank: score?.rank ?? 0, of: score?.totalDrivers ?? 0,
          harshBrakes: score?.factors.harshEventCount ?? 0, harshAccels: 0, overspeeds: score?.factors.overspeedCount ?? 0, idlingMin: Math.round(score?.factors.idleMinutes ?? 0),
        },
        week: days, weekDriveMin: trips.reduce((a, t) => a + t.durationMinutes, 0), weekKm: Math.round(trips.reduce((a, t) => a + t.distanceKm, 0)),
        recentTrips: [...trips].sort((a, b) => b.startTime.localeCompare(a.startTime)).slice(0, 6).map(B.tripRow),
        documents: B.driverDocuments(docs),
        cnic: d.cnic ?? null, departmentId: d.departmentId ?? null,
        email: d.email ?? null, dateOfBirth: d.dateOfBirth ?? null, gender: d.gender ?? null, nationality: d.nationality ?? null,
        emergencyContactName: d.emergencyContactName ?? null, emergencyContactPhone: d.emergencyContact ?? null,
        status: normalizeDriverStatus(d.status), isActive: d.isActive, photoUrl: resolveDriverPhotoUrl(d.photoUrl),
      } satisfies M.DriverDetail;
    }));
  }

  /** Light call for list screens (licenses, verification queue): documents only. */
  driverDocuments(id: number): Observable<M.DocumentInfo[]> {
    return this.driversSvc.getDocuments(id).pipe(map(B.driverDocuments), catchError(() => of(B.driverDocuments([]))));
  }

  dutyLog(id: number): Observable<M.DutyLog[]> {
    return this.driversSvc.getAttendance(id).pipe(map((rows) => rows.map((a) => ({
      atUtc: a.checkInAt ?? a.attendanceDate, by: a.notes ?? '—',
      duty: (/leave/i.test(a.status) ? 'OnLeave' : /absent|off/i.test(a.status) ? 'OffDuty' : 'OnDuty') as M.DutyStatus,
    }))));
  }

  safetyEvents(driverId?: number, days = 7): Observable<M.SafetyEvent[]> {
    return this.gps.getAlertEvents(undefined, { driverId, datePreset: days <= 1 ? 'today' : days <= 7 ? 'last7' : 'last30', limit: 200, tenantScopeId: this.tenant.scopeId() }).pipe(
      map((rows) => rows.filter((e) => /harsh|speed|brak|accel|idle|fatigue|corner/i.test(e.eventType)).map((e) => ({
        id: e.id, atUtc: e.timestamp, kind: e.eventType, detail: e.message, vehiclePlate: e.registrationNumber ?? e.vehicleName ?? '', driverName: e.driverName ?? '',
      }))),
      catchError(() => of([])),
    );
  }

  createDriver(fullName: string, data: M.DriverProfileData): Observable<number> {
    const text = (v?: string | null) => v?.trim() || null;
    return this.write(this.driversSvc.create({ driver: {
      ...splitName(fullName), phone: data.phone ?? '', licenseNumber: data.licenseNo ?? '', licenseExpiryDate: apiDay(data.licenseExpiresOn) ?? '',
      email: text(data.email), dateOfBirth: apiDay(data.dateOfBirth), gender: data.gender || null, nationality: data.nationality || null,
      emergencyContactName: text(data.emergencyContactName), emergencyContact: data.emergencyContact ?? null,
      branchId: data.branchId ?? null, departmentId: data.departmentId ?? null, hireDate: apiDay(data.hireDate), address: data.address ?? null,
      cnic: text(data.cnic),
    } }));
  }

  /** Saves the fields `data` has (a field set to null is cleared); every other field keeps its stored value. */
  updateDriverProfile(id: number, data: M.DriverProfileData): Observable<void> {
    const has = (k: keyof M.DriverProfileData) => Object.prototype.hasOwnProperty.call(data, k);
    const text = (v?: string | null) => v?.trim() || null;
    return this.write(this.driversSvc.getById(id).pipe(switchMap((d) => {
      const name = data.fullName?.trim();
      const renamed = name && name !== d.fullName?.trim() ? splitName(name) : null;
      // Days go out as UTC midnight, the stored ones too: sent as they come back they would move a day (apiDay).
      return this.driversSvc.update({ id, driver: {
        firstName: renamed?.firstName ?? d.firstName ?? d.fullName.split(' ')[0],
        lastName: renamed?.lastName ?? d.lastName ?? (d.fullName.split(' ').slice(1).join(' ') || '-'),
        phone: has('phone') ? data.phone?.trim() ?? '' : d.phone,
        licenseNumber: has('licenseNo') ? data.licenseNo?.trim() ?? '' : d.licenseNumber,
        licenseExpiryDate: apiDay(has('licenseExpiresOn') ? data.licenseExpiresOn : d.licenseExpiryDate) ?? '',
        email: has('email') ? text(data.email) : d.email,
        dateOfBirth: apiDay(has('dateOfBirth') ? data.dateOfBirth : d.dateOfBirth),
        gender: has('gender') ? data.gender || null : d.gender,
        nationality: has('nationality') ? data.nationality || null : d.nationality,
        emergencyContactName: has('emergencyContactName') ? text(data.emergencyContactName) : d.emergencyContactName,
        emergencyContact: has('emergencyContact') ? text(data.emergencyContact) : d.emergencyContact,
        hireDate: apiDay(has('hireDate') ? data.hireDate : d.hireDate),
        branchId: has('branchId') ? data.branchId ?? null : d.branchId,
        departmentId: has('departmentId') ? data.departmentId ?? null : d.departmentId,
        cnic: has('cnic') ? text(data.cnic) : d.cnic,
        address: has('address') ? text(data.address) : d.address,
        status: data.status ?? normalizeDriverStatus(d.status),
        isActive: data.isActive ?? d.isActive,
      } });
    }), map(() => undefined)));
  }

  /** A new profile photo for the driver (the old driver form took one). */
  uploadDriverPhoto(id: number, file: File): Observable<void> {
    return this.write(this.driversSvc.uploadPhoto(id, file).pipe(map(() => undefined)));
  }

  /** On duty / Off duty / On leave → the ERP driver status. The API refuses changes during an active trip. */
  setDuty(id: number, duty: M.DutyStatus): Observable<void> {
    const status = duty === 'OnLeave' ? DriverStatus.OnLeave : duty === 'OffDuty' ? DriverStatus.OffDuty : DriverStatus.Available;
    return this.write(this.driversSvc.changeStatus(id, status).pipe(map(() => undefined)));
  }

  setVerification(id: number, status: M.VerificationStatus, note?: string): Observable<void> {
    const call = this.driversSvc.updateVerification(id, status).pipe(
      switchMap(() => note?.trim() ? this.driversSvc.addReviewNote(id, { note: note.trim() }).pipe(catchError(() => of(null))) : of(null)));
    return this.write(call.pipe(map(() => undefined)));
  }

  uploadDriverFile(id: number, docType: string, file: File, expiresOn?: string | null): Observable<void> {
    return this.write(this.driversSvc.uploadDocument(id, docType, file, expiresOn ?? undefined).pipe(map(() => undefined)));
  }

  /* ================================================================== assignments */

  timeline(fromIso?: string, days = 14, rowsBy: 'vehicles' | 'drivers' = 'vehicles'): Observable<M.Timeline> {
    const start = fromIso ? zonedStartOfDay(fromZonedDateTimeLocal(fromIso) ?? new Date(fromIso)) : zonedStartOfDay(new Date(Date.now() - 2 * 86_400_000));
    const end = new Date(start.getTime() + days * 86_400_000);
    return forkJoin({
      cal: this.assignSvc.calendar(start.toISOString(), end.toISOString(), rowsBy),
      // open assignments that began before the window (and overdue ones whose return date already passed)
      open: this.assignSvc.list({ ...EMPTY_ASSIGNMENT_FILTERS, status: 'Active' }, 1, 200).pipe(map((p) => p.items), catchError(() => of([] as FleetAssignment[]))),
      kpis: this.assignmentKpis(),
      s: this.snapshot(),
      drivers: rowsBy === 'drivers' ? this.allDrivers() : of([] as DriverListItem[]),
    }).pipe(map(({ cal, open, kpis, s, drivers }) => {
      const seen = new Set(cal.map((c) => c.id));
      const items = [...cal.map(B.calendarBrief), ...open.filter((a) => !seen.has(a.id)).map(B.toBrief)];
      const keyOf = (a: M.AssignmentBrief) => (rowsBy === 'vehicles' ? a.vehicleId : a.driverId ?? 0);
      const rows: M.TimelineRow[] = (rowsBy === 'vehicles'
        ? s.live.filter((v) => !v.isDraft).map((v) => ({ id: v.id, title: v.plate, subtitle: [v.model, v.branchName].filter(Boolean).join(' · '), dim: v.isDraft }))
        : drivers.map((d) => ({ id: d.id, title: d.fullName, subtitle: d.assignedVehicleRegistration ?? (B.blockReason(d) ?? 'No vehicle'), dim: !!B.blockReason(d) })))
        .map((r) => ({ ...r, ...B.barsFor(items.filter((a) => keyOf(a) === r.id), start, end, rowsBy) }));
      const attention: M.AttentionItem[] = [];
      for (const a of items.filter((x) => x.isOverdue)) {
        attention.push({ kind: 'overdue', severity: 'danger', title: `${a.number} · ${a.vehiclePlate} is overdue`, detail: `${a.driverName ?? 'No driver'} · was due ${a.expectedReturnUtc?.slice(0, 10) ?? ''}`, actionLabel: 'Open', actionRoute: `/fleet/assignments/${a.id}`, assignmentId: a.id, vehicleId: a.vehicleId });
      }
      const byVehicle = new Map<number, M.AssignmentBrief[]>();
      for (const a of items) byVehicle.set(a.vehicleId, [...(byVehicle.get(a.vehicleId) ?? []), a]);
      let conflicts = 0;
      for (const [, list] of byVehicle) for (const [a, b] of B.overlaps(list)) {
        conflicts++;
        attention.push({ kind: 'conflict', severity: 'danger', title: `${a.vehiclePlate} double-booked`, detail: `${a.number} and ${b.number} overlap`, actionLabel: 'Open', actionRoute: `/fleet/assignments/${b.id}`, assignmentId: b.id, vehicleId: a.vehicleId });
      }
      return {
        from: toZonedDateInput(start), to: toZonedDateInput(zonedAddDays(start, days - 1)), rowsBy,
        kpis: { ...kpis, conflicts, conflictNote: conflicts ? 'in this window' : null },
        rows, attention: attention.slice(0, 8),
      };
    }));
  }

  assignmentKpis(): Observable<M.AssignmentKpis> {
    return forkJoin({ st: this.assignSvc.stats(), ds: this.driversSvc.getStats().pipe(catchError(() => of(null))), s: this.snapshot().pipe(catchError(() => of(null))) })
      .pipe(map(({ st, ds, s }) => ({
        active: st.activeAssignments, fleetAssignedPct: Math.round(st.assignmentUtilizationPct),
        overdue: st.overdueReturns, overdueNote: st.overdueReturns ? 'past expected return' : null,
        conflicts: 0, conflictNote: null,
        upcoming: st.upcomingAssignments, upcomingNote: st.upcomingAssignments ? 'scheduled' : null,
        // The summary endpoint has no draft count; drafts are counted from the whole-fleet snapshot.
        freeVehicles: st.availableVehicles, draftNotAssignable: s ? s.live.filter((v) => v.isDraft).length : 0,
        freeDrivers: st.availableDrivers, blockedDrivers: ds ? ds.suspended + ds.onLeave + ds.licensesExpired : st.driversOnLeave,
      })));
  }

  assignments(tab: string, q?: string): Observable<M.AssignmentBrief[]> {
    const status = tab === 'history' ? '' : tab === 'approvals' ? 'PendingApproval' : '';
    return this.assignSvc.list({ ...EMPTY_ASSIGNMENT_FILTERS, search: q ?? '', status }, 1, 200).pipe(map((p) => {
      const now = Date.now(), in48 = now + 48 * 3_600_000;
      const briefs = p.items.map(B.toBrief);
      if (tab === 'history') return briefs.filter((a) => a.status === 'Completed' || a.status === 'Cancelled');
      if (tab === 'approvals') return briefs.filter((a) => a.status === 'Draft');
      if (tab === 'handovers') return briefs.filter((a) => (a.status === 'Scheduled' && new Date(a.startUtc).getTime() <= in48)
        || (a.status === 'Active' && !!a.expectedReturnUtc && new Date(a.expectedReturnUtc).getTime() <= in48));
      return briefs.filter((a) => a.status === 'Active' || a.status === 'Scheduled' || a.status === 'Draft');
    }));
  }

  assignment(id: number): Observable<M.AssignmentDetail> {
    return this.assignSvc.getById(id).pipe(switchMap((a) => forkJoin({
      log: this.assignSvc.changelog(id).pipe(catchError(() => of([]))),
      s: this.snapshot(),
      d: a.driverId ? this.driversSvc.getById(a.driverId).pipe(catchError(() => of(null))) : of(null),
      others: this.assignSvc.list({ ...EMPTY_ASSIGNMENT_FILTERS, vehicleId: String(a.vehicleId), status: 'Active' }, 1, 20).pipe(map((p) => p.items), catchError(() => of([] as FleetAssignment[]))),
      trips: a.startAt ? this.gps.getTrips(a.vehicleId, new Date(a.startAt), a.endAt && new Date(a.endAt).getTime() < Date.now() ? new Date(a.endAt) : new Date(), undefined, { page: 1, pageSize: 200 })
        .pipe(map((p) => p.items), catchError(() => of([]))) : of([]),
    }).pipe(map(({ log, s, d, others, trips }): M.AssignmentDetail => {
      const brief = B.toBrief(a);
      const live = s.live.find((v) => v.id === a.vehicleId) ?? null;
      const conflict = others.map(B.toBrief).find((o) => o.id !== a.id) ?? null;
      const daysOverdue = brief.isOverdue && brief.expectedReturnUtc ? Math.max(1, Math.floor((Date.now() - new Date(brief.expectedReturnUtc).getTime()) / 86_400_000)) : 0;
      const steps: M.LifecycleStep[] = [
        { key: 'created', label: 'Created', detail: `${a.createdBy ?? '—'} · ${a.createdAt.slice(0, 10)}`, state: 'done' },
        { key: 'approved', label: 'Approved', detail: brief.status === 'Draft' ? 'Waiting for approval' : 'Approved', state: brief.status === 'Draft' ? 'current' : 'done' },
        { key: 'handover', label: 'Handed over', detail: a.odometerStart != null ? `${a.odometerStart.toLocaleString()} km out` : 'At start', state: brief.status === 'Draft' || brief.status === 'Scheduled' ? 'pending' : 'done' },
        { key: 'return', label: brief.isOverdue ? `Overdue ${daysOverdue} d` : 'Returned',
          detail: brief.returnedUtc ? `${brief.returnedUtc.slice(0, 10)}` : brief.expectedReturnUtc ? `Due ${brief.expectedReturnUtc.slice(0, 10)}` : 'Open-ended',
          state: brief.status === 'Completed' ? 'done' : brief.isOverdue ? 'late' : brief.status === 'Active' ? 'current' : 'pending' },
      ];
      return {
        brief, daysOverdue, createdBy: a.createdBy ?? '—', createdUtc: a.createdAt, purpose: a.purpose ?? a.notes ?? null,
        vehicleModel: live?.model ?? a.vehicleName, vehicleState: live ? `${live.status}${live.address ? ' · ' + live.address : ''}` : '—',
        driverInitials: a.driverName ? B.initialsOf(a.driverName) : null, driverLicense: d?.licenseNumber ?? null,
        driverNote: d ? (B.blockReason(d as unknown as DriverListItem) ?? (a.driverLicenseExpiringSoon ? 'License expiring soon' : null)) : null,
        conflict: conflict ? `${conflict.vehiclePlate} also has ${conflict.number} active` : null, conflictingAssignment: conflict,
        lifecycle: steps, pickup: a.pickupLocation ?? null, dropoff: a.dropLocation ?? null,
        odometerOutKm: a.odometerStart ?? null, odometerInKm: a.odometerEnd ?? null, fuelOut: 'NotChecked', fuelIn: 'NotChecked', conditionIn: null, returnNote: null,
        gps: live && live.status !== 'NoGps' ? {
          km: Math.round(trips.reduce((x, t) => x + t.distanceKm, 0)), engineOnHours: Math.round((trips.reduce((x, t) => x + t.durationMinutes, 0) / 60) * 10) / 10,
          safetyEvents: 0, odometerAtLastIgnitionOffKm: live.odometerKm ?? null, lastIgnitionOffUtc: live.ignition === false ? live.lastFixUtc ?? null : null,
        } : null,
        suggestedReturnUtc: live?.ignition === false ? live.lastFixUtc ?? null : null,
        activity: log.map((c) => ({ atUtc: c.createdAt, text: `${c.actionType}${c.newDriverName ? ' → ' + c.newDriverName : ''}${c.reason ? ' · ' + c.reason : ''} (${c.createdBy ?? '—'})` })),
        canWrite: this.ctx.canMutate && this.auth.hasPermission('Driver.Assign'),
      };
    }))));
  }

  driverCandidates(vehicleId: number, start: string, _end?: string | null): Observable<M.DriverCandidate[]> {
    return this.withScores(forkJoin({ drivers: this.allDrivers() })).pipe(map(({ drivers, scores }) => drivers
      .filter((d) => d.isActive)
      .map((d): M.DriverCandidate => {
        const block = B.blockReason(d);
        const busy = !block && B.availabilityOf(d) !== 'Available' && d.assignedVehicleId !== vehicleId;
        const score = Math.round(scores.get(d.id)?.safetyScore ?? scores.get(d.id)?.score ?? 0);
        return {
          id: d.id, name: d.fullName, initials: B.initialsOf(d.fullName), safetyScore: score,
          tag: block ? 'Blocked' : busy ? 'Busy' : 'Available', selectable: !block,
          note: block ?? (busy ? (d.assignedVehicleRegistration ? `On ${d.assignedVehicleRegistration}` : 'Busy') : `Free from ${start.slice(11, 16) || 'now'} · score ${score || '—'}`),
        };
      })
      .sort((a, b) => ['Available', 'Busy', 'Blocked'].indexOf(a.tag) - ['Available', 'Busy', 'Blocked'].indexOf(b.tag) || b.safetyScore - a.safetyScore)));
  }

  vehicleCandidates(q?: string): Observable<M.VehicleCandidate[]> {
    return this.snapshot().pipe(map((s) => {
      const t = (q ?? '').trim().toLowerCase();
      const byId = new Map(s.vehicles.map((v) => [v.id, v]));
      return s.live
        .filter((v) => !t || [v.plate, v.vehicleCode, v.model, v.driverName].some((x) => x?.toLowerCase().includes(t)))
        .map((v): M.VehicleCandidate => {
          const raw = byId.get(v.id);
          const st = raw ? normalizeVehicleStatus(raw.status) : VehicleStatus.Available;
          const assignable = !v.isDraft && st !== VehicleStatus.Retired && st !== VehicleStatus.Maintenance;
          return { id: v.id, plate: v.plate, model: v.model, status: v.status, address: v.address ?? null, assignable,
            note: v.isDraft ? 'Draft — finish the profile first' : st === VehicleStatus.Maintenance ? 'In maintenance' : v.driverName ? `With ${v.driverName}` : 'Free' };
        });
    }));
  }

  readiness(body: { vehicleId: number; driverId?: number | null; type: M.AssignmentType; startUtc: string; expectedReturnUtc?: string | null }): Observable<M.Readiness> {
    if (!body.driverId) {
      return of({ checks: [{ key: 'driver', state: 'Blocked', title: 'Pick a driver', detail: 'The ERP needs a driver on every assignment' }], blocked: true, warnings: 0, summary: 'Pick a driver', willClose: [] });
    }
    return forkJoin({
      r: this.assignSvc.validate({ vehicleId: body.vehicleId, driverId: body.driverId, startDate: body.startUtc, assignmentType: body.type }),
      s: this.snapshot(),
      d: this.driversSvc.getById(body.driverId).pipe(catchError(() => of(null))),
    }).pipe(map(({ r, s, d }) => B.readinessFrom(r, { vehicle: s.live.find((v) => v.id === body.vehicleId), driverName: d?.fullName })));
  }

  createAssignment(body: M.CreateAssignment): Observable<M.CreateAssignmentResult> {
    if (!body.driverId) return this.unavailable('Pick a driver — every ERP assignment needs one.');
    const req = {
      vehicleId: body.vehicleId, driverId: body.driverId, assignmentType: body.type === 'Manual' ? 'Temporary' : body.type,
      startDate: body.startUtc, endDate: body.expectedReturnUtc ?? null, purpose: body.purpose ?? null, odometerStart: body.odometerOutKm ?? null,
      notes: body.fuelOut !== 'NotChecked' ? `Fuel out: ${body.fuelOut}` : null,
      requiresApproval: body.saveAsDraft === true,
    };
    return this.write(this.assignSvc.create(req).pipe(
      switchMap((id) => this.assignSvc.getById(id).pipe(catchError(() => of(null)), map((a) => ({ id, number: a?.assignmentNo ?? `#${id}`,
        closed: [], readiness: { checks: [], blocked: false, warnings: 0, summary: 'Created', willClose: [] } })))),
      tap((r) => { this.live.assignment$.next({ id: r.id, number: r.number, change: 'created' }); this.invalidate(); })));
  }

  bulkAssign(items: { vehicleId: number; driverId: number }[], type: M.AssignmentType, startUtc: string, expectedReturnUtc: string | null, _notify: boolean): Observable<M.BulkAssignResult> {
    return from(items).pipe(
      concatMap((it) => this.assignSvc.create({ vehicleId: it.vehicleId, driverId: it.driverId, assignmentType: type === 'Manual' ? 'Temporary' : type, startDate: startUtc, endDate: expectedReturnUtc }).pipe(
        map((id) => ({ vehicleId: it.vehicleId, driverId: it.driverId, created: true, number: `#${id}`, error: null })),
        catchError((e) => of({ vehicleId: it.vehicleId, driverId: it.driverId, created: false, number: null, error: apiErrorMessage(e) })))),
      toArray(), map((r) => ({ items: r })), tap(() => this.invalidate()));
  }

  /** Return = complete with the odometer reading. Fuel/condition go into the reason note (no columns for them yet). */
  recordReturn(id: number, b: { returnedUtc: string; odometerInKm?: number | null; fuel: M.FuelLevel; condition: M.VehicleCondition; note?: string | null }): Observable<void> {
    const reason = [`Returned ${b.returnedUtc}`, b.fuel !== 'NotChecked' ? `fuel ${b.fuel}` : '', b.condition !== 'NoDamage' ? b.condition : '', b.note ?? ''].filter(Boolean).join(' · ');
    return this.write(this.assignSvc.complete(id, { odometerEnd: b.odometerInKm ?? null, reason }).pipe(tap(() => this.changed(id, 'returned'))));
  }

  extend(id: number, newExpectedReturnUtc: string): Observable<void> {
    return this.write(this.assignSvc.extend(id, newExpectedReturnUtc).pipe(tap(() => this.changed(id, 'extended'))));
  }

  transfer(id: number, toDriverId: number, _expectedReturnUtc?: string | null, note?: string): Observable<M.CreateAssignmentResult> {
    return this.write(this.assignSvc.transfer(id, { transferType: 'Driver', newDriverId: toDriverId, reason: note ?? null }).pipe(
      map((newId) => ({ id: newId, number: `#${newId}`, closed: [], readiness: { checks: [], blocked: false, warnings: 0, summary: 'Transferred', willClose: [] } })),
      tap(() => this.changed(id, 'transferred'))));
  }

  cancel(id: number, reason?: string): Observable<void> { return this.write(this.assignSvc.cancel(id, { reason: reason ?? null }).pipe(tap(() => this.changed(id, 'cancelled')))); }
  approve(id: number): Observable<void> { return this.write(this.assignSvc.approve(id).pipe(tap(() => this.changed(id, 'approved')))); }

  /* ================================================================== internals */

  /** Whole visible fleet (paged through /vehicles) joined with /gps/live/fleet. Cached 15 s per company. */
  private snapshot(): Observable<Snapshot> {
    const key = `${this.tenant.tenantId()}:${this.tenant.version()}`;
    if (this.snap && this.snap.key === key && Date.now() - this.snap.at < 15_000) return this.snap.obs;
    const scope = this.tenant.scopeId();
    const obs = forkJoin({
      vehicles: this.allVehicles(scope),
      locations: this.gps.getAllVehicleLocations(scope).pipe(catchError(() => of([] as VehicleLocation[]))),
      branches: (scope != null ? this.platform.getBranchesForTenant(scope) : this.platform.getBranches()).pipe(catchError(() => of([] as Branch[]))),
      departments: (scope != null ? this.platform.getDepartmentsForTenant(scope) : this.platform.getDepartments()).pipe(catchError(() => of([] as Department[]))),
    }).pipe(
      map(({ vehicles, locations, branches, departments }) => {
        const locById = new Map(locations.map((l) => [l.vehicleId, l]));
        const branchName = new Map(branches.map((b) => [b.id, b.name]));
        const depName = new Map(departments.map((d) => [d.id, d.name]));
        const branchFilter = this.tenant.branchIds();
        const visible = vehicles.filter((v) => normalizeVehicleStatus(v.status) !== VehicleStatus.Retired && (!branchFilter.length || (v.branchId != null && branchFilter.includes(v.branchId))));
        const live = visible.map((v) => {
          const l = B.toVehicleLive(v, locById.get(v.id), v.branchId != null ? branchName.get(v.branchId) : null);
          return v.departmentId != null ? { ...l, fleetGroupId: v.departmentId, fleetGroupName: depName.get(v.departmentId) ?? null } : l;
        });
        this.live.remember(live);
        return { vehicles: visible, locations, branches, departments, live };
      }),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
    this.snap = { key, at: Date.now(), obs };
    return obs;
  }

  private invalidate(): void { this.snap = undefined; this.scores = undefined; }
  private changed(id: number, change: string): void { this.invalidate(); this.live.assignment$.next({ id, number: '', change }); }

  private allVehicles(scope: number | null): Observable<VehicleListItem[]> {
    const loadPage = (page: number, acc: VehicleListItem[]): Observable<VehicleListItem[]> =>
      this.vehiclesSvc.getAll(page, PAGE, true, scope).pipe(switchMap((r: PagedResult<VehicleListItem>) => {
        const items = [...acc, ...r.items];
        return r.items.length === 0 || items.length >= r.totalCount ? of(items) : loadPage(page + 1, items);
      }));
    return loadPage(1, []);
  }

  private allDrivers(): Observable<DriverListItem[]> {
    const scope = this.tenant.scopeId();
    const loadPage = (page: number, acc: DriverListItem[]): Observable<DriverListItem[]> =>
      this.driversSvc.getAll({ page, pageSize: PAGE, tenantId: scope }).pipe(switchMap((r) => {
        const items = [...acc, ...r.items];
        return r.items.length === 0 || items.length >= r.totalCount ? of(items) : loadPage(page + 1, items);
      }));
    return loadPage(1, []);
  }

  private driverScores(): Observable<Map<number, DriverScore>> {
    const key = `${this.tenant.tenantId()}:${this.tenant.version()}`;
    if (this.scores?.key === key) return this.scores.obs;
    const entry: { key: string; obs: Observable<Map<number, DriverScore>>; done: boolean } = { key, obs: of(new Map()), done: false };
    entry.obs = this.gps.getDriverScoreRanking(undefined, this.tenant.scopeId()).pipe(
      timeout(SCORES_TIMEOUT_MS),
      map((rows) => new Map(rows.map((r) => [r.driverId, r]))),
      tap(() => (entry.done = true)),
      // A slow or failed ranking is not kept: the next screen asks again (the API caches it per minute).
      catchError(() => { if (this.scores === entry) this.scores = undefined; return of(new Map<number, DriverScore>()); }),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
    this.scores = entry;
    return entry.obs;
  }

  /**
   * Safety scores for screens that must not wait for them: emits an empty map at once (unless the scores
   * are already here), then the scores when they arrive or SCORES_TIMEOUT_MS passes.
   */
  private scoresLive(): Observable<Map<number, DriverScore>> {
    const obs = this.driverScores();
    return this.scores?.done ? obs : obs.pipe(startWith(new Map<number, DriverScore>()));
  }

  /** Adds `scores` to a loaded result, re-emitting once the scores arrive. */
  private withScores<T extends object>(base$: Observable<T>): Observable<T & { scores: Map<number, DriverScore> }> {
    return base$.pipe(switchMap((b) => this.scoresLive().pipe(map((scores) => ({ ...b, scores })))));
  }

  /** Writes: All companies is read-only (CLAUDE.md), and API errors become a readable toast. */
  private write<T>(call: Observable<T>): Observable<T> {
    if (!this.ctx.canMutate) {
      this.toast.error('Pick one company to make changes — All companies is read-only.');
      return throwError(() => new NotAvailableError('read-only'));
    }
    return call.pipe(catchError((e) => { if (!(e instanceof NotAvailableError)) this.toast.error(apiErrorMessage(e)); return throwError(() => e); }));
  }

  private unavailable<T>(message: string): Observable<T> {
    this.toast.show(message, 'info', 6000);
    return throwError(() => new NotAvailableError(message));
  }

  private viewOwner(): string { return `${this.auth.getCurrentUser()?.userId ?? 'u'}:${this.tenant.tenantId() ?? 'home'}`; }
  private loadViews(): { id: number; screen: string; name: string; filterJson: string; owner: string }[] {
    try { return JSON.parse(localStorage.getItem(VIEWS_KEY) ?? '[]'); } catch { return []; }
  }
  private storeViews(v: unknown[]): void { try { localStorage.setItem(VIEWS_KEY, JSON.stringify(v)); } catch { /* storage unavailable */ } }
}

/**
 * A calendar day for the API. `YYYY-MM-DD` (and the API's own zone-less midnight) becomes UTC midnight,
 * which the shared dateInputToIso passes through unchanged — sent as a bare date it became local midnight
 * in UTC, i.e. the day before in Pakistan (2028-06-15 → 2028-06-14T19:00Z).
 */
export function apiDay(v?: string | null): string | null {
  if (!v) return null;
  const m = /^(\d{4}-\d{2}-\d{2})(?:T00:00(?::00(?:\.0+)?)?)?$/.exec(v.trim());
  return m ? `${m[1]}T00:00:00Z` : v;
}

function fuelTypeOf(v?: string | null): FuelType {
  const k = (v ?? '').toLowerCase();
  return k.startsWith('dies') ? FuelType.Diesel : k === 'cng' ? FuelType.CNG : FuelType.Petrol;
}

/** A tracker to link: one picked from GPS → Devices, or an IMEI to register. */
function hasTracker(d: M.CreateVehicleData): boolean {
  return !!d.existingDeviceId || !!d.imei?.trim();
}

/** The registration, road tax and fitness expiry dates as those documents. The API updates the document of that type
 *  (its file stays) or adds one without a file, as for the old form. */
function expiryDocuments(d: M.CreateVehicleData): { documentType: string; expiryDate: string }[] {
  const dates: [string, string | null | undefined][] = [['Registration', d.registrationExpiryDate], ['RoadTax', d.roadTaxExpiryDate], ['Fitness', d.fitnessExpiryDate]];
  return dates.filter(([, date]) => !!date).map(([documentType, date]) => ({ documentType, expiryDate: apiDay(date)! }));
}

/** The expiry date (yyyy-MM-dd) of the vehicle's document of that type, if one has a date. */
function expiryOf(docs: VehicleDocument[], type: string): string | null {
  return docs.find((x) => x.documentType === type && x.expiryDate)?.expiryDate?.slice(0, 10) ?? null;
}

/** "Ali Raza Khan" → first "Ali", last "Raza Khan". The API requires a last name, so one word gets "-". */
export function splitName(fullName: string): { firstName: string; lastName: string } {
  const [firstName, ...rest] = fullName.trim().split(/\s+/);
  return { firstName, lastName: rest.join(' ') || '-' };
}

/** The name of a new vehicle saved without one: "Make Model", else the plate. The vehicle form checks it fits. */
export function defaultVehicleName(d: M.CreateVehicleData): string {
  return [d.make?.trim(), d.model?.trim()].filter(Boolean).join(' ') || d.registrationNo;
}

/** The form's values as the ERP vehicle create/update DTO fields (everything but name and status). */
export function vehicleFields(d: M.CreateVehicleData) {
  const text = (v?: string | null) => v?.trim() || null;
  const price = d.purchasePrice ?? null;
  return {
    registrationNumber: d.registrationNo.trim(), model: text(d.model), year: d.year ?? null, seatingCapacity: d.seats ?? 0,
    fuelAverage: d.fuelAverage ?? 0, fuelType: fuelTypeOf(d.fuelType), currentMileage: d.currentMileage ?? 0,
    insuranceExpiryDate: apiDay(d.insuranceExpiryDate), vehicleCode: text(d.vehicleCode), vin: text(d.vin), make: text(d.make),
    color: text(d.color), vehicleType: d.vehicleType ?? null, engineNo: text(d.engineNo), chassisNo: text(d.chassisNo),
    purchaseDate: apiDay(d.purchaseDate),
    // Money: a price only counts with its currency (never assume one).
    purchasePrice: price != null && d.purchaseCurrencyCode ? price : null,
    purchaseCurrencyCode: price != null && d.purchaseCurrencyCode ? d.purchaseCurrencyCode : null,
    branchId: d.branchId ?? null, departmentId: d.fleetGroupId ?? null, payloadKg: d.payloadKg ?? null,
  };
}
