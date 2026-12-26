/* Mirrors Backend/src/SheikhGo.Fleet.Application/Contracts/Dtos.cs (camelCase, enums as strings). */

export type LiveStatus = 'Moving' | 'Idle' | 'Parked' | 'Offline' | 'NoGps';
export type AssignmentType = 'Permanent' | 'Temporary' | 'Trip' | 'Rental' | 'Transfer' | 'Manual';
export type AssignmentStatus = 'Draft' | 'Scheduled' | 'Active' | 'Overdue' | 'Completed' | 'Cancelled';
export type DutyStatus = 'OnDuty' | 'OffDuty' | 'OnLeave';
export type DriverAvailability = 'OnTrip' | 'Available' | 'OffDuty';
export type VerificationStatus = 'Pending' | 'Verified' | 'Rejected';
export type FuelLevel = 'NotChecked' | 'Quarter' | 'Half' | 'ThreeQuarter' | 'Full';
export type VehicleCondition = 'NoDamage' | 'MinorDamage' | 'NeedsInspection';
export type DocumentState = 'Missing' | 'Valid' | 'ExpiringSoon' | 'Expired' | 'PendingVerification';
export type CheckState = 'Ok' | 'Blocked' | 'Warning';

export interface PagedResult<T> { items: T[]; total: number; page: number; pageSize: number; }

export interface LiveCounts { total: number; moving: number; idle: number; parked: number; offline: number; noGps: number; live?: number; }
export interface BranchCount { id: number | null; name: string; vehicles: number; }

export interface TenantCard {
  id: number; name: string; code: string; initials: string; avatarColor: string; role: string; city?: string; plan?: string;
  isCurrent: boolean; counts: LiveCounts; branches: BranchCount[]; alertsToday: number; serviceDue: number; offlineTrackers: number;
}
export interface TenantSwitcher { totalVehiclesAllCompanies: number; isSuperAdmin: boolean; companies: TenantCard[]; }
export interface SwitchTenantResult { tenantId: number | null; name: string; readOnly: boolean; branchIds: number[]; }

export interface ShellStatus {
  tenantId: number | null; tenantName: string; tenantInitials: string; tenantColor: string; branchLabel?: string | null;
  counts: LiveCounts; traccarConnected: boolean; unreadAlerts: number; timeZoneId: string; timeZoneLabel: string;
  userName: string; userRole: string; userInitials: string;
}
export interface GlobalSearchHit { kind: 'vehicle' | 'driver'; id: number; title: string; subtitle: string; route: string; }

export interface VehicleFlag { code: string; severity: 'info' | 'warn' | 'danger'; text: string; }
export interface VehicleLive {
  id: number; plate: string; vehicleCode: string; model: string; year?: number | null; vehicleType?: string | null; isDraft: boolean;
  status: LiveStatus; statusSinceUtc?: string | null; lastFixUtc?: string | null; speedKmh?: number | null; ignition?: boolean | null;
  batteryPct?: number | null; gsmSignal?: number | null; lat?: number | null; lng?: number | null; course?: number | null;
  odometerKm?: number | null; address?: string | null; deviceModel?: string | null; imei?: string | null; sim?: string | null;
  /** The tracker's own distance counter at the last fix; only used to move `odometerKm` forward on live positions. */
  trackerKm?: number | null;
  driverId?: number | null; driverName?: string | null; assignmentNumber?: string | null; branchId?: number | null; branchName?: string | null;
  fleetGroupId?: number | null; fleetGroupName?: string | null; flags: VehicleFlag[];
}
export interface VehicleRegisterRow { live: VehicleLive; vin?: string | null; complianceState: 'ok' | 'warn'; complianceLabel: string; }
export interface RegisterKpis {
  totalFleet: number; liveNow: number; moving: number; idle: number; parked: number; offlineTrackers: number; noTracker: number;
  serviceDue: number; serviceDuePlates: string[]; documentAlerts: number;
}
export interface SavedView { id?: number | null; key: string; name: string; count: number; builtIn: boolean; filterJson?: string | null; }
export interface VehicleRegister { kpis: RegisterKpis; views: SavedView[]; page: PagedResult<VehicleRegisterRow>; branches: BranchCount[]; vehicleTypes: string[]; }
export interface Geofence {
  id: number; name: string; kind: 'circle' | 'polygon' | 'corridor' | 'unknown'; lat?: number | null; lng?: number | null; radiusM?: number | null; polygon?: number[][] | null;
  /** Corridor only: the centre line as [lat, lng] pairs, and the band's full width in metres. */
  line?: number[][] | null; widthM?: number | null;
}
export interface LiveMap { vehicles: VehicleLive[]; counts: LiveCounts; geofences: Geofence[]; }
export interface RoutePoint { atUtc: string; lat: number; lng: number; speedKmh: number; course?: number | null; ignition?: boolean | null; }
export interface ActivitySegment { kind: 'moving' | 'idle' | 'parked' | 'offline'; startUtc: string; endUtc: string; }
export interface ActivityEvent { kind: string; atUtc: string; title: string; detail: string; tripId?: number | null; severity: 'info' | 'warn' | 'danger'; }
export interface TodayActivity {
  fromUtc: string; toUtc: string; segments: ActivitySegment[]; movingMin: number; idleMin: number; parkedMin: number;
  distanceKm: number; maxSpeedKmh: number; events: ActivityEvent[];
}
export interface AssignmentBrief {
  id: number; number: string; driverId?: number | null; driverName?: string | null; vehicleId: number; vehiclePlate: string;
  type: AssignmentType; status: AssignmentStatus; isOverdue: boolean; startUtc: string; expectedReturnUtc?: string | null; returnedUtc?: string | null;
}
export interface DriverBrief { id: number; name: string; initials: string; phoneMasked?: string | null; phoneE164?: string | null; licenseNo?: string | null; licenseExpiresOn?: string | null; safetyScore: number; }
export interface DocumentInfo { id?: number | null; docType: string; label: string; state: DocumentState; expiresOn?: string | null; fileUrl?: string | null; }
export interface TrackerInfo { online: boolean; imei?: string | null; sim?: string | null; model?: string | null; lastFixUtc?: string | null; pingInterval: string; ignitionInput?: string | null; }
export interface VehicleDetail {
  live: VehicleLive; vin?: string | null; make?: string | null; modelName?: string | null; color?: string | null; seats?: number | null;
  fuelType?: string | null; photoUrl?: string | null; fuelAverageKmL?: number | null; driver?: DriverBrief | null;
  currentAssignment?: AssignmentBrief | null; serviceDue: boolean; serviceIntervalKm?: number | null; openMaintenance: number;
  tracker: TrackerInfo; documents: DocumentInfo[]; assignments: AssignmentBrief[];
}
export interface AuditEntry { atUtc: string; action: string; by: string; detail?: string | null; }
export interface AlertItem { id: number; atUtc: string; kind: string; severity: string; text: string; vehiclePlate?: string | null; driverName?: string | null; }
export interface VehicleGroup { id: number; name: string; branchName?: string | null; vehicles: number; }
export interface ComplianceRow { vehicleId: number; plate: string; documents: DocumentInfo[]; overall: 'ok' | 'attention' | 'expired'; }
export interface ShareLink { url: string; expiresUtc: string; }
export interface ImportResult { created: number; updated: number; errors: { row: number; field: string; message: string }[]; }
export interface CreateVehicleData {
  registrationNo: string; vehicleCode?: string | null; vin?: string | null; make?: string | null; model?: string | null; year?: number | null;
  color?: string | null; vehicleType?: string | null; fuelType?: string | null; seats?: number | null; branchId?: number | null;
  fleetGroupId?: number | null; imei?: string | null; sim?: string | null; deviceModel?: string | null; serviceIntervalKm?: number | null;
  /** km per litre; the fuel and trip-cost reports use it. */
  fuelAverage?: number | null;
  /** Odometer, km; maintenance due by mileage uses it. */
  currentMileage?: number | null;
  /** Most weight it may carry, in kg; loading cargo checks it. */
  payloadKg?: number | null;
  chassisNo?: string | null; engineNo?: string | null;
  purchaseDate?: string | null; purchasePrice?: number | null; purchaseCurrencyCode?: string | null;
  insuranceExpiryDate?: string | null;
  /** ERP VehicleStatus (edit only; a new vehicle starts Available). */
  status?: number | null;
  /** Edit only: a tracker is already linked, so the tracker fields are shown but not sent. */
  trackerLinked?: boolean;
  /** The name lists show; make + model (or the plate) when empty. */
  name?: string | null;
  /** Saved as the expiry of the vehicle's Registration, RoadTax and Fitness documents, as the old form did. */
  registrationExpiryDate?: string | null; roadTaxExpiryDate?: string | null; fitnessExpiryDate?: string | null;
  /** A tracker already in GPS → Devices and on no vehicle: linked instead of registering an IMEI. */
  existingDeviceId?: number | null;
  /** The tracker's name in GPS → Devices; the model's name when empty. */
  deviceName?: string | null;
}

/** A tracker in GPS → Devices that is active and on no vehicle. */
export interface FreeTracker { id: number; label: string; }

/** Choices for the vehicle and driver forms. */
export interface FormChoices {
  branches: { id: number; name: string }[];
  departments: { id: number; name: string; branchId?: number | null }[];
  currencies: { code: string; name: string }[];
}

/* drivers */
export interface DriverRow {
  id: number; name: string; initials: string; phone: string; availability: DriverAvailability; availabilityNote: string; blocked: boolean;
  vehicleId?: number | null; vehiclePlate?: string | null; conflictWith?: string | null; todayDriveMin: number; todayKm: number;
  todayUtilizationPct: number; safetyScore: number; eventsSummary: string; licenseNo?: string | null; licenseExpiresOn?: string | null;
  licenseSeverity: 0 | 1 | 2; verification: VerificationStatus; duty: DutyStatus; branchId?: number | null;
}
export interface AttentionItem {
  kind: string; severity: 'danger' | 'warn' | 'info'; title: string; detail: string; actionLabel?: string | null; actionRoute?: string | null;
  assignmentId?: number | null; driverId?: number | null; vehicleId?: number | null;
}
export interface DriverKpis {
  roster: number; active: number; offDuty: number; onTrip: number; utilizationPct: number; available: number; availableNames: string[];
  avgSafety: number; cannotDispatch: number; needsReview: number;
}
export interface DriverRoster { kpis: DriverKpis; rows: DriverRow[]; attention: AttentionItem[]; dutyOnTrip: number; dutyAvailable: number; dutyOff: number; branches: BranchCount[]; }
export interface SafetySummary { score: number; gpsSafety: number; compliance: number; rank: number; of: number; harshBrakes: number; harshAccels: number; overspeeds: number; idlingMin: number; }
export interface DayHours { day: string; date: string; hours: number; isToday: boolean; }
export interface TripRow { id: number; startUtc: string; route: string; vehiclePlate: string; distanceKm?: number | null; durationMin?: number | null; events: string; assignmentNumber?: string | null; }
export interface DriverDetail {
  row: DriverRow; address?: string | null; branchName?: string | null; department?: string | null; hireDate?: string | null;
  emergencyContact?: string | null; phoneE164?: string | null; profileCompletePct: number; currentAssignment?: AssignmentBrief | null;
  currentVehicleModel?: string | null; currentVehiclePlace?: string | null; currentVehicleStatus?: LiveStatus | null;
  safety: SafetySummary; week: DayHours[]; weekDriveMin: number; weekKm: number; recentTrips: TripRow[]; documents: DocumentInfo[];
  /** As the API returns it (unmasked); the page shows the last four digits only. */
  cnic?: string | null;
  departmentId?: number | null;
  /** The stored values the profile edit starts from (`emergencyContact` above is display text). */
  email?: string | null; dateOfBirth?: string | null; gender?: string | null;
  nationality?: string | null; emergencyContactName?: string | null; emergencyContactPhone?: string | null;
  /** ERP DriverStatus. */
  status?: number | null;
  isActive?: boolean;
  photoUrl?: string | null;
}
export interface DutyLog { atUtc: string; duty: DutyStatus; by: string; }
export interface SafetyEvent { id: number; atUtc: string; kind: string; detail: string; vehiclePlate: string; driverName: string; }
export interface DriverProfileData {
  phone?: string | null; address?: string | null; branchId?: number | null; hireDate?: string | null;
  /** The emergency contact's phone (`emergencyContactName` is the person). */
  emergencyContact?: string | null; licenseNo?: string | null; licenseExpiresOn?: string | null;
  /** National ID (CNIC), as the old driver form took it. */
  cnic?: string | null;
  departmentId?: number | null;
  /** Edit only: the name, split into first and last name only when it was changed. */
  fullName?: string | null;
  /** The rest of the old driver form. The API requires email and date of birth for a new driver. */
  email?: string | null; dateOfBirth?: string | null; gender?: string | null;
  nationality?: string | null; emergencyContactName?: string | null;
  /** Edit only: ERP DriverStatus and whether the account can log in and be assigned. */
  status?: number | null; isActive?: boolean | null;
}

/* assignments */
export interface AssignmentKpis {
  active: number; fleetAssignedPct: number; overdue: number; overdueNote?: string | null; conflicts: number; conflictNote?: string | null;
  upcoming: number; upcomingNote?: string | null; freeVehicles: number; draftNotAssignable: number; freeDrivers: number; blockedDrivers: number;
}
export type BarKind = 'perm' | 'temp' | 'trip' | 'rent' | 'over' | 'ghost' | 'block';
export interface TimelineBar {
  assignmentId?: number | null; number?: string | null; kind: BarKind; lane: number; startUtc: string; endUtc?: string | null;
  startsBefore: boolean; endsAfter: boolean; text: string; sub: string; driverName?: string | null;
}
export interface TimelineRow { id: number; title: string; subtitle: string; dim: boolean; lanes: number; bars: TimelineBar[]; }
export interface Timeline { from: string; to: string; rowsBy: 'vehicles' | 'drivers'; kpis: AssignmentKpis; rows: TimelineRow[]; attention: AttentionItem[]; }
export interface LifecycleStep { key: string; label: string; detail: string; state: 'done' | 'current' | 'pending' | 'late'; }
export interface GpsUsage { km: number; engineOnHours: number; safetyEvents: number; odometerAtLastIgnitionOffKm?: number | null; lastIgnitionOffUtc?: string | null; }
export interface AssignmentDetail {
  brief: AssignmentBrief; daysOverdue: number; createdBy: string; createdUtc: string; purpose?: string | null; vehicleModel: string;
  vehicleState: string; driverInitials?: string | null; driverLicense?: string | null; driverNote?: string | null; conflict?: string | null;
  conflictingAssignment?: AssignmentBrief | null; lifecycle: LifecycleStep[]; pickup?: string | null; dropoff?: string | null;
  odometerOutKm?: number | null; odometerInKm?: number | null; fuelOut: FuelLevel; fuelIn: FuelLevel; conditionIn?: VehicleCondition | null;
  returnNote?: string | null; gps?: GpsUsage | null; suggestedReturnUtc?: string | null; activity: { atUtc: string; text: string }[]; canWrite: boolean;
}
export interface ReadinessCheck { key: string; state: CheckState; title: string; detail: string; }
export interface Readiness { checks: ReadinessCheck[]; blocked: boolean; warnings: number; summary: string; willClose: string[]; }
export interface DriverCandidate { id: number; name: string; initials: string; note: string; tag: 'Available' | 'Busy' | 'Blocked'; safetyScore: number; selectable: boolean; }
export interface VehicleCandidate { id: number; plate: string; model: string; status: LiveStatus; address?: string | null; note: string; assignable: boolean; }
export interface CreateAssignment {
  vehicleId: number; driverId?: number | null; type: AssignmentType; startUtc: string; expectedReturnUtc?: string | null; purpose?: string | null;
  odometerOutKm?: number | null; fuelOut: FuelLevel; requireHandoverPhotos: boolean; notifyDriverWhatsApp: boolean; saveAsDraft?: boolean;
}
export interface CreateAssignmentResult { id: number; number: string; closed: string[]; readiness: Readiness; }
export interface BulkAssignResult { items: { vehicleId: number; driverId?: number | null; created: boolean; number?: string | null; error?: string | null }[]; }
