/**
 * Pure mappers from the ERP's existing API shapes (core/models/*) to the fleet-v2 view models (./models).
 * No HTTP here — FleetApi does the calls and these functions do the translation, so they can be unit-tested.
 */
import { FleetAssignment, AssignmentValidationResult, AssignmentCalendarItem } from '../../../core/models/fleet-assignment.model';
import { DriverDocument, DriverListItem, DriverStatus, normalizeDriverStatus } from '../../../core/models/driver.model';
import { FleetTrackStatus, GpsTrip, PositionDto, VehicleLocation } from '../../../core/models/gps-tracking.model';
import { Vehicle, VehicleDocument, VehicleListItem, VehicleStatus, normalizeVehicleStatus } from '../../../core/models/vehicle.model';
import { resolveFleetStatus } from '../../../core/utils/gps-status.util';
import * as M from './models';

const DAY = 86_400_000;

/* ------------------------------------------------------------------ vehicles */

/** ERP fleet status bucket → design status. Unknown/never-seen collapse to Offline and get a flag. */
export function liveStatusOf(track: FleetTrackStatus | undefined, hasTracker: boolean): M.LiveStatus {
  if (!hasTracker) return 'NoGps';
  switch (track) {
    case 'moving': return 'Moving';
    case 'idle': return 'Idle';
    case 'parked': return 'Parked';
    case 'sos': return 'Idle';
    default: return 'Offline';
  }
}

/** GSM as 0–5 bars. Accepts dBm (negative), CSQ (0–31) or bars (0–5). */
export function gsmBars(v?: number | null): number | null {
  if (v == null || !Number.isFinite(v)) return null;
  if (v < 0) return v >= -70 ? 5 : v >= -80 ? 4 : v >= -90 ? 3 : v >= -100 ? 2 : v >= -110 ? 1 : 0;
  if (v <= 5) return Math.round(v);
  return Math.min(5, Math.ceil((Math.min(31, v) / 31) * 5));
}

export function isServiceDue(v: Pick<VehicleListItem, 'status' | 'serviceAlert' | 'nextDueMileage' | 'currentMileage' | 'nextServiceDue'>): boolean {
  if (normalizeVehicleStatus(v.status) === VehicleStatus.Maintenance) return true;
  if (v.serviceAlert?.trim()) return true;
  if (v.nextDueMileage != null && v.currentMileage >= v.nextDueMileage) return true;
  return !!v.nextServiceDue && new Date(v.nextServiceDue).getTime() < Date.now();
}

export function insuranceState(expiry?: string | null, now = Date.now()): M.DocumentState {
  if (!expiry) return 'Missing';
  const t = new Date(expiry).getTime();
  if (!Number.isFinite(t)) return 'Missing';
  if (t < now) return 'Expired';
  return t - now <= 30 * DAY ? 'ExpiringSoon' : 'Valid';
}

function flagsFor(v: VehicleListItem | undefined, loc: VehicleLocation | undefined, status: M.LiveStatus): M.VehicleFlag[] {
  const flags: M.VehicleFlag[] = [];
  if (loc?.status === 'sos') flags.push({ code: 'sos', severity: 'danger', text: 'SOS alarm from this vehicle' });
  if (status === 'NoGps') flags.push({ code: 'no_tracker', severity: 'info', text: 'Install and link a tracker to see this vehicle live' });
  else if (loc?.status === 'never_seen') flags.push({ code: 'never_seen', severity: 'warn', text: 'Tracker linked but no position received yet' });
  else if (status === 'Offline' && loc?.lastUpdated) flags.push({ code: 'tracker_silent', severity: 'warn', text: `Tracker silent since ${new Date(loc.lastUpdated).toLocaleString()} — check power or SIM` });
  if (loc?.isGpsValid === false) flags.push({ code: 'gps_unreliable', severity: 'warn', text: 'GPS fix unreliable — location may be stale' });
  if (v && isServiceDue(v)) flags.push({ code: 'service_due', severity: 'warn', text: v.serviceAlert?.trim() || 'Service due' });
  if (status === 'Idle' && !(loc?.driverName || v?.driverName)) flags.push({ code: 'engine_on_no_driver', severity: 'warn', text: 'Engine on with no driver assigned' });
  const ins = insuranceState(v?.insuranceExpiryDate);
  if (ins === 'Expired') flags.push({ code: 'doc_expired', severity: 'danger', text: 'Insurance expired' });
  else if (ins === 'ExpiringSoon') flags.push({ code: 'doc_expiring', severity: 'warn', text: 'Insurance expires within 30 days' });
  return flags;
}

/** Join of a Vehicles row and its /gps/live/fleet row. Either side may be missing. */
export function toVehicleLive(v: VehicleListItem | undefined, loc: VehicleLocation | undefined, branchName?: string | null): M.VehicleLive {
  // mapLiveFleetRow sets hasGps=false both for "no tracker" and "tracker, no fix yet" (never_seen).
  const hasTracker = loc ? loc.hasGps === true || loc.status === 'never_seen' : !!(v?.hasGpsDevice || v?.gpsImei);
  const status = liveStatusOf(loc?.status, hasTracker);
  const hasFix = !!loc && !!loc.lastUpdated && (loc.latitude !== 0 || loc.longitude !== 0);
  const model = [v?.make, v?.model].filter((x) => !!x?.trim()).join(' ') || v?.name || loc?.vehicleName || '';
  return {
    id: v?.id ?? loc!.vehicleId,
    plate: v?.registrationNumber || loc?.registrationNumber || `#${v?.id ?? loc?.vehicleId}`,
    vehicleCode: v?.vehicleCode ?? '',
    model,
    year: v?.year ?? null,
    vehicleType: v?.vehicleType ?? loc?.vehicleType ?? null,
    isDraft: v ? normalizeVehicleStatus(v.status) === VehicleStatus.Draft : false,
    status,
    statusSinceUtc: status === 'Offline' ? (loc?.lastUpdated || v?.gpsLastSeenAt || null) : null,
    lastFixUtc: (hasFix ? loc!.lastUpdated : null) || v?.gpsLastSeenAt || null,
    speedKmh: hasFix ? loc!.speed : null,
    ignition: loc?.ignition ?? v?.engineIgnition ?? null,
    batteryPct: loc?.batteryLevel ?? null,
    gsmSignal: gsmBars(loc?.gsmSignal),
    lat: hasFix ? loc!.latitude : v?.locationLatitude ?? null,
    lng: hasFix ? loc!.longitude : v?.locationLongitude ?? null,
    course: loc?.heading ?? null,
    // The vehicle's odometer (entered by hand, moved forward by the server with every fix);
    // the tracker's own counter only when no odometer was ever entered.
    odometerKm: v?.currentMileage ? v.currentMileage : loc?.totalDistanceKm ?? v?.currentMileage ?? null,
    trackerKm: loc?.totalDistanceKm ?? null,
    address: loc?.address ?? null,
    deviceModel: loc?.trackerName ?? null,
    imei: loc?.imei ?? v?.gpsImei ?? null,
    sim: v?.gpsSim ?? null,
    driverId: v?.driverId ?? null,
    driverName: v?.driverName ?? loc?.driverName ?? null,
    assignmentNumber: null,
    branchId: v?.branchId ?? null,
    branchName: branchName ?? null,
    fleetGroupId: null,
    fleetGroupName: null,
    flags: flagsFor(v, loc, status),
  };
}

/** Same as the server's GpsPositionIngestionHelper.MaxOdometerStepKm: a larger jump is a bad reading. */
export const MAX_ODOMETER_STEP_KM = 2000;

/**
 * The odometer after one live position: grows by how far the tracker's counter grew since the last
 * one (the server applies the same rule to Vehicles.CurrentMileage). A reset, a huge jump or a
 * missing counter leaves it as it was.
 */
export function advanceOdometer(odometerKm: number | null | undefined, prevTrackerKm: number | null | undefined, trackerKm: number | null | undefined): number | null {
  const odo = odometerKm ?? null;
  if (trackerKm == null) return odo;
  if (odo == null) return trackerKm;
  if (prevTrackerKm == null) return odo;
  const step = trackerKm - prevTrackerKm;
  return step > 0 && step <= MAX_ODOMETER_STEP_KM ? odo + step : odo;
}

/** Merge one TrackingHub position into a known vehicle and re-classify it (same rule as the ERP live map). */
export function applyPosition(prev: M.VehicleLive, p: PositionDto): M.VehicleLive {
  if (prev.status === 'NoGps') return prev;
  const track = resolveFleetStatus({ speed: p.speed, ignition: p.ignition, lastUpdated: p.timestamp, hasGps: true, alarmType: p.alarmType });
  const status = liveStatusOf(track, true);
  return {
    ...prev,
    status,
    statusSinceUtc: status === prev.status ? prev.statusSinceUtc : p.timestamp,
    lastFixUtc: p.timestamp,
    speedKmh: Number(p.speed) || 0,
    ignition: p.ignition ?? prev.ignition,
    lat: p.latitude, lng: p.longitude,
    course: p.heading ?? prev.course,
    batteryPct: p.batteryLevel ?? prev.batteryPct,
    gsmSignal: gsmBars(p.gsmSignal) ?? prev.gsmSignal,
    odometerKm: advanceOdometer(prev.odometerKm, prev.trackerKm, p.totalDistanceKm),
    trackerKm: p.totalDistanceKm ?? prev.trackerKm ?? null,
    address: p.address ?? prev.address,
    flags: prev.flags.filter((f) => f.code !== 'tracker_silent' && f.code !== 'never_seen'),
  };
}

export function countsOf(list: M.VehicleLive[]): M.LiveCounts {
  const c: M.LiveCounts = { total: list.length, moving: 0, idle: 0, parked: 0, offline: 0, noGps: 0 };
  for (const v of list) {
    if (v.status === 'Moving') c.moving++; else if (v.status === 'Idle') c.idle++; else if (v.status === 'Parked') c.parked++;
    else if (v.status === 'Offline') c.offline++; else c.noGps++;
  }
  c.live = c.moving + c.idle + c.parked;
  return c;
}

export function registerRow(live: M.VehicleLive, v?: VehicleListItem): M.VehicleRegisterRow {
  const doc = live.flags.find((f) => f.code === 'doc_expired' || f.code === 'doc_expiring');
  const sd = live.flags.find((f) => f.code === 'service_due');
  const label = sd ? 'Service due' : doc ? doc.text : live.isDraft ? 'Profile incomplete' : 'All valid';
  return { live, vin: v?.vin ?? null, complianceState: label === 'All valid' ? 'ok' : 'warn', complianceLabel: label };
}

const DOC_LABELS: Record<string, string> = {
  Registration: 'Registration', RegistrationCard: 'Registration', Insurance: 'Insurance', Fitness: 'Fitness certificate',
  RoutePermit: 'Route permit', Permit: 'Route permit', Token: 'Token tax', TokenTax: 'Token tax', RoadTax: 'Road tax', VehicleImage: 'Photo',
};

export function vehicleDocuments(docs: VehicleDocument[], v: Pick<Vehicle, 'insuranceExpiryDate'>): M.DocumentInfo[] {
  const out: M.DocumentInfo[] = docs
    .filter((d) => d.documentType !== 'VehicleImage')
    .map((d) => ({
      id: d.id, docType: d.documentType, label: DOC_LABELS[d.documentType] ?? d.documentType,
      state: d.expiryDate ? insuranceState(d.expiryDate) : d.fileUrl ? 'Valid' : 'Missing',
      expiresOn: d.expiryDate ?? null, fileUrl: d.fileUrl ?? null,
    }));
  if (!out.some((d) => d.docType === 'Insurance')) {
    out.unshift({ docType: 'Insurance', label: 'Insurance', state: insuranceState(v.insuranceExpiryDate), expiresOn: v.insuranceExpiryDate ?? null });
  }
  // 'Permit' is the type the API takes for a route permit (it refuses 'RoutePermit' uploads).
  for (const req of ['Registration', 'Fitness', 'Permit']) {
    if (!out.some((d) => d.docType === req || DOC_LABELS[d.docType] === DOC_LABELS[req])) out.push({ docType: req, label: DOC_LABELS[req], state: 'Missing' });
  }
  return out;
}

/** Today's activity bar from the GPS history of one day. Segments are merged runs of the same state. */
export function activityFromHistory(points: PositionDto[], fromUtc: Date, toUtc: Date, trips: GpsTrip[]): M.TodayActivity {
  const pts = [...points].filter((p) => p.timestamp).sort((a, b) => a.timestamp.localeCompare(b.timestamp));
  const segments: M.ActivitySegment[] = [];
  const kindOf = (p: PositionDto): M.ActivitySegment['kind'] => {
    const s = resolveFleetStatus({ speed: p.speed, ignition: p.ignition, lastUpdated: p.timestamp, hasGps: true }, new Date(p.timestamp).getTime());
    return s === 'moving' ? 'moving' : s === 'idle' ? 'idle' : 'parked';
  };
  let moving = 0, idle = 0, parked = 0, maxSpeed = 0;
  for (let i = 0; i < pts.length; i++) {
    const p = pts[i];
    const end = i + 1 < pts.length ? pts[i + 1].timestamp : (toUtc.getTime() < Date.now() ? toUtc.toISOString() : new Date().toISOString());
    const gapMin = (new Date(end).getTime() - new Date(p.timestamp).getTime()) / 60000;
    const kind: M.ActivitySegment['kind'] = gapMin > 30 ? 'offline' : kindOf(p);
    maxSpeed = Math.max(maxSpeed, Number(p.speed) || 0);
    if (kind === 'moving') moving += gapMin; else if (kind === 'idle') idle += gapMin; else if (kind === 'parked') parked += gapMin;
    const last = segments[segments.length - 1];
    if (last && last.kind === kind) last.endUtc = end; else segments.push({ kind, startUtc: p.timestamp, endUtc: end });
  }
  const distanceKm = trips.reduce((s, t) => s + (t.distanceKm || 0), 0);
  const events: M.ActivityEvent[] = trips.map((t) => ({
    kind: 'trip', atUtc: t.startTime, title: `Trip · ${t.distanceKm.toFixed(1)} km`,
    detail: `${t.startAddress || 'Start'} → ${t.endAddress || 'End'} · max ${Math.round(t.maxSpeedKmh)} km/h`, severity: 'info',
  }));
  return {
    fromUtc: fromUtc.toISOString(), toUtc: toUtc.toISOString(), segments,
    movingMin: Math.round(moving), idleMin: Math.round(idle), parkedMin: Math.round(parked),
    distanceKm: Math.round(distanceKm * 10) / 10, maxSpeedKmh: Math.round(maxSpeed), events,
  };
}

export function tripRow(t: GpsTrip, i: number): M.TripRow {
  return {
    id: i + 1, startUtc: t.startTime, route: `${t.startAddress || '—'} → ${t.endAddress || '—'}`,
    vehiclePlate: t.plateNumber ?? t.vehicleName ?? '', distanceKm: t.distanceKm, durationMin: t.durationMinutes,
    events: `max ${Math.round(t.maxSpeedKmh)} km/h`, assignmentNumber: null,
  };
}

/** Vehicle trips list shows who drove in the last column. */
export function vehicleTripRow(t: GpsTrip, i: number): M.TripRow {
  return { ...tripRow(t, i), events: t.driverName ?? '—' };
}

/* ------------------------------------------------------------------ assignments */

export function assignmentType(t?: string | null): M.AssignmentType {
  const k = (t ?? '').toLowerCase();
  if (k.startsWith('perm')) return 'Permanent';
  if (k.startsWith('temp')) return 'Temporary';
  if (k === 'trip') return 'Trip';
  if (k.startsWith('rent')) return 'Rental';
  if (k.startsWith('trans')) return 'Transfer';
  return 'Manual';
}

export function assignmentStatus(a: Pick<FleetAssignment, 'status' | 'displayStatus' | 'endAt'>, now = Date.now()): { status: M.AssignmentStatus; isOverdue: boolean } {
  const s = (a.displayStatus || a.status || '').toLowerCase();
  const overdueByTime = !!a.endAt && new Date(a.endAt).getTime() < now;
  if (s === 'overdue') return { status: 'Active', isOverdue: true };
  if (s === 'active' || s === 'assigned') return { status: 'Active', isOverdue: overdueByTime };
  if (s === 'scheduled') return { status: 'Scheduled', isOverdue: false };
  if (s === 'pendingapproval') return { status: 'Draft', isOverdue: false };
  if (s === 'completed') return { status: 'Completed', isOverdue: false };
  return { status: 'Cancelled', isOverdue: false };
}

export function toBrief(a: FleetAssignment): M.AssignmentBrief {
  const st = assignmentStatus(a);
  return {
    id: a.id, number: a.assignmentNo, driverId: a.driverId ?? null, driverName: a.driverName ?? null,
    vehicleId: a.vehicleId, vehiclePlate: a.vehicleRegistration || a.vehicleName, type: assignmentType(a.assignmentType),
    status: st.status, isOverdue: st.isOverdue, startUtc: a.startAt,
    expectedReturnUtc: st.status === 'Completed' || st.status === 'Cancelled' ? null : a.endAt ?? null,
    returnedUtc: st.status === 'Completed' ? a.endAt ?? null : null,
  };
}

export function calendarBrief(c: AssignmentCalendarItem): M.AssignmentBrief {
  return toBrief({
    id: c.id, assignmentNo: c.assignmentNo, vehicleId: c.vehicleId, vehicleName: c.vehicleName, driverId: c.driverId, driverName: c.driverName,
    assignmentType: c.assignmentType, status: c.status, displayStatus: c.status, startAt: c.startAt, endAt: c.endAt, createdAt: c.startAt,
    gpsOnline: false, driverLicenseExpiringSoon: false, vehicleMaintenanceDue: false,
  });
}

const BAR_OF: Record<M.AssignmentType, M.BarKind> = { Permanent: 'perm', Temporary: 'temp', Trip: 'trip', Rental: 'rent', Transfer: 'temp', Manual: 'temp' };

/** Bars for one row, packed into lanes so overlapping assignments stack instead of hiding each other. */
export function barsFor(items: M.AssignmentBrief[], from: Date, to: Date, rowsBy: 'vehicles' | 'drivers'): { bars: M.TimelineBar[]; lanes: number } {
  const sorted = [...items].sort((a, b) => a.startUtc.localeCompare(b.startUtc));
  const laneEnds: number[] = [];
  const bars: M.TimelineBar[] = [];
  for (const a of sorted) {
    const start = new Date(a.startUtc).getTime();
    const endIso = a.returnedUtc ?? a.expectedReturnUtc ?? null;
    // an overdue assignment is still open: draw it up to now, not to its missed return date
    const end = a.isOverdue ? Math.max(Date.now(), endIso ? new Date(endIso).getTime() : 0) : endIso ? new Date(endIso).getTime() : Number.POSITIVE_INFINITY;
    let lane = laneEnds.findIndex((e) => e <= start);
    if (lane < 0) { lane = laneEnds.length; laneEnds.push(end); } else laneEnds[lane] = end;
    const kind: M.BarKind = a.isOverdue ? 'over' : a.status === 'Draft' || a.status === 'Scheduled' ? 'ghost' : BAR_OF[a.type];
    bars.push({
      assignmentId: a.id, number: a.number, kind, lane,
      startUtc: new Date(Math.max(start, from.getTime())).toISOString(),
      endUtc: Number.isFinite(end) ? new Date(Math.min(end, to.getTime())).toISOString() : null,
      startsBefore: start < from.getTime(), endsAfter: !Number.isFinite(end) || end > to.getTime(),
      text: rowsBy === 'vehicles' ? a.driverName || 'No driver' : a.vehiclePlate,
      sub: `${a.number} · ${a.type}${a.isOverdue ? ' · overdue' : ''}`,
      driverName: a.driverName ?? null,
    });
  }
  return { bars, lanes: Math.max(1, laneEnds.length) };
}

/** Active or scheduled assignments of the same vehicle (or driver) that overlap in time. */
export function overlaps(items: M.AssignmentBrief[]): [M.AssignmentBrief, M.AssignmentBrief][] {
  const open = items.filter((a) => a.status === 'Active' || a.status === 'Scheduled');
  const pairs: [M.AssignmentBrief, M.AssignmentBrief][] = [];
  const endOf = (a: M.AssignmentBrief) => (a.isOverdue || !a.expectedReturnUtc ? Number.POSITIVE_INFINITY : new Date(a.expectedReturnUtc).getTime());
  for (let i = 0; i < open.length; i++) for (let j = i + 1; j < open.length; j++) {
    const a = open[i], b = open[j];
    if (new Date(a.startUtc).getTime() < endOf(b) && new Date(b.startUtc).getTime() < endOf(a)) pairs.push([a, b]);
  }
  return pairs;
}

/** POST /assignments/validate issues → the design's readiness checklist. */
export function readinessFrom(r: AssignmentValidationResult, ctx: { vehicle?: M.VehicleLive | null; driverName?: string | null; willClose?: string[] }): M.Readiness {
  const checks: M.ReadinessCheck[] = [];
  const add = (key: string, title: string, codes: RegExp, okDetail: string) => {
    const hit = r.issues.filter((i) => codes.test(i.code) || codes.test(i.message));
    if (!hit.length) { checks.push({ key, state: 'Ok', title, detail: okDetail }); return; }
    const blocked = hit.some((i) => i.severity === 'Error');
    checks.push({ key, state: blocked ? 'Blocked' : 'Warning', title, detail: hit.map((i) => i.message).join(' · ') });
  };
  add('vehicle', 'Vehicle is free', /vehicle|overlap|already.*assign|maintenance|retired|draft/i, ctx.vehicle ? `${ctx.vehicle.plate} has no clashing assignment` : 'No clashing assignment');
  add('driver', 'Driver can take it', /driver|suspend|leave|verif|inactive|busy/i, ctx.driverName ? `${ctx.driverName} is free and verified` : 'Driver is free and verified');
  add('license', 'License valid', /licen/i, 'Valid for the whole period');
  add('documents', 'Vehicle documents', /insur|document|fitness|permit/i, 'No expired documents');
  const known = /vehicle|overlap|already.*assign|maintenance|retired|draft|driver|suspend|leave|verif|inactive|busy|licen|insur|document|fitness|permit/i;
  for (const i of r.issues.filter((x) => !known.test(x.code) && !known.test(x.message))) {
    checks.push({ key: i.code, state: i.severity === 'Error' ? 'Blocked' : 'Warning', title: i.code, detail: i.message });
  }
  if (ctx.vehicle) {
    const tracked = ctx.vehicle.status !== 'NoGps';
    checks.push({ key: 'gps', state: tracked ? 'Ok' : 'Warning', title: 'GPS tracking', detail: tracked ? 'Tracker linked — usage is recorded' : 'No tracker — km and engine hours will not be recorded' });
  }
  const blocked = !r.canProceed || checks.some((c) => c.state === 'Blocked');
  const warnings = checks.filter((c) => c.state === 'Warning').length;
  return {
    checks, blocked, warnings,
    // the ERP completes the vehicle's / driver's other open assignment on create (VehicleConflict / DriverConflict)
    willClose: ctx.willClose ?? r.issues.filter((i) => i.code === 'VehicleConflict' || i.code === 'DriverConflict').map((i) => i.message.split(' Continuing')[0]),
    summary: blocked ? 'Fix the blocked items to continue' : warnings ? `Ready · ${warnings} warning${warnings > 1 ? 's' : ''}` : 'Ready to assign',
  };
}

/* ------------------------------------------------------------------ drivers */

export function availabilityOf(d: Pick<DriverListItem, 'status' | 'availabilityBucket'>): M.DriverAvailability {
  const b = (d.availabilityBucket ?? '').toLowerCase();
  if (b === 'ontrip') return 'OnTrip';
  if (b === 'available') return 'Available';
  const s = normalizeDriverStatus(d.status);
  if (s === DriverStatus.OnTrip) return 'OnTrip';
  if (s === DriverStatus.Available && b !== 'unavailable' && b !== 'busy') return 'Available';
  return 'OffDuty';
}

export function dutyOf(status: DriverStatus | number | string): M.DutyStatus {
  const s = normalizeDriverStatus(status);
  return s === DriverStatus.OnLeave ? 'OnLeave' : s === DriverStatus.OffDuty || s === DriverStatus.Suspended ? 'OffDuty' : 'OnDuty';
}

export function verificationOf(v?: string | null): M.VerificationStatus {
  const k = (v ?? '').toLowerCase();
  return k === 'verified' ? 'Verified' : k === 'rejected' ? 'Rejected' : 'Pending';
}

/** Mask all but the last 4 digits (CLAUDE.md: full phone numbers are PII on lists). */
export function maskPhone(p?: string | null): string {
  if (!p) return '';
  const digits = p.replace(/\D/g, '');
  return digits.length <= 4 ? p : `•••• ${digits.slice(-4)}`;
}

export function licenseSeverity(d: Pick<DriverListItem, 'licenseExpired' | 'licenseExpiringSoon'>): 0 | 1 | 2 {
  return d.licenseExpired ? 2 : d.licenseExpiringSoon ? 1 : 0;
}

export function blockReason(d: DriverListItem): string | null {
  if (!d.isActive) return 'Account inactive';
  const s = normalizeDriverStatus(d.status);
  if (s === DriverStatus.Suspended) return 'Suspended';
  if (s === DriverStatus.OnLeave) return 'On leave';
  if (d.licenseExpired) return 'License expired';
  if (verificationOf(d.verificationStatus) !== 'Verified') return 'Not verified';
  return null;
}

export function toDriverRow(d: DriverListItem, score: number | null, live?: M.VehicleLive | null, today?: { driveMin: number; km: number }): M.DriverRow {
  const availability = availabilityOf(d);
  const block = blockReason(d);
  const driveMin = today?.driveMin ?? 0;
  return {
    id: d.id, name: d.fullName, initials: initialsOf(d.fullName), phone: maskPhone(d.phone),
    availability, blocked: !!block,
    availabilityNote: block ?? (availability === 'OnTrip' ? (live?.address ?? 'On a trip') : availability === 'Available' ? 'Ready to dispatch' : 'Off duty'),
    vehicleId: d.assignedVehicleId ?? null, vehiclePlate: d.assignedVehicleRegistration ?? null, conflictWith: null,
    todayDriveMin: driveMin, todayKm: today?.km ?? 0, todayUtilizationPct: Math.min(100, Math.round((driveMin / 600) * 100)),
    safetyScore: score ?? 0, eventsSummary: score == null ? 'No GPS score yet' : '',
    licenseNo: d.licenseNumber, licenseExpiresOn: d.licenseExpiryDate, licenseSeverity: licenseSeverity(d),
    verification: verificationOf(d.verificationStatus), duty: dutyOf(d.status), branchId: d.branchId ?? null,
  };
}

export function initialsOf(name?: string | null): string {
  if (!name) return '?';
  const p = name.split(/\s+/).filter(Boolean);
  return p.length === 1 ? p[0].slice(0, 2).toUpperCase() : (p[0][0] + p[p.length - 1][0]).toUpperCase();
}

/** Driver documents in the ERP's slots (CNIC, license copy, background check, medical certificate), missing ones included. */
export function driverDocuments(docs: DriverDocument[]): M.DocumentInfo[] {
  const slots: [string, string][] = [['CNIC', 'CNIC'], ['DrivingLicense', 'License copy'], ['BackgroundCheck', 'Background check'], ['MedicalCertificate', 'Medical certificate']];
  const stateOf = (x: DriverDocument): M.DocumentState => {
    const st = (x.status ?? '').toLowerCase();
    if (st === 'expired') return 'Expired';
    if (st === 'missing' || (!x.fileUrl && st !== 'approved')) return 'Missing';
    if (st === 'approved') return x.expiryDate ? insuranceState(x.expiryDate) : 'Valid';
    return 'PendingVerification';
  };
  const out: M.DocumentInfo[] = slots.map(([type, label]) => {
    const x = docs.find((d) => d.documentType.toLowerCase() === type.toLowerCase());
    return x ? { id: x.id, docType: type, label, state: stateOf(x), expiresOn: x.expiryDate ?? null, fileUrl: x.fileUrl ?? null }
      : { docType: type, label, state: 'Missing' };
  });
  for (const x of docs.filter((d) => !slots.some(([t]) => t.toLowerCase() === d.documentType.toLowerCase()))) {
    out.push({ id: x.id, docType: x.documentType, label: x.documentType, state: stateOf(x), expiresOn: x.expiryDate ?? null, fileUrl: x.fileUrl ?? null });
  }
  return out;
}
