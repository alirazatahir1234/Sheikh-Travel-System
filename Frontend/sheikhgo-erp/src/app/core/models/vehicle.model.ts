import { normalizePlateNumber } from '../utils/plate-number.util';

/**
 * Vehicle-related DTOs that mirror SheikhTravelSystem.Application.Features.Vehicles.DTOs.
 * Naming, casing, and numeric enum values must match the backend exactly.
 */

export enum FuelType {
  Petrol = 1,
  Diesel = 2,
  CNG = 3
}

export enum VehicleStatus {
  Available = 1,
  OnTrip = 2,
  Maintenance = 3,
  Retired = 4,
  Draft = 5
}

export enum MaintenanceStatus {
  Scheduled = 1,
  InProgress = 2,
  Completed = 3
}

export interface VehicleListItem {
  id: number;
  name: string;
  registrationNumber: string;
  vehicleCode?: string | null;
  make?: string | null;
  model?: string | null;
  year?: number | null;
  vehicleType?: string | null;
  seatingCapacity: number;
  fuelAverage: number;
  fuelType: FuelType;
  currentMileage: number;
  insuranceExpiryDate?: string | null;
  status: VehicleStatus;
  branchId?: number | null;
  departmentId?: number | null;
  createdAt: string;
  driverName?: string | null;
  driverId?: number | null;
  /** Present on detail DTO; list API may omit — keep optional for GPS legacy join. */
  driverPhone?: string | null;
  gpsImei?: string | null;
  gpsSim?: string | null;
  engineIgnition?: boolean | null;
  locationLatitude?: number | null;
  locationLongitude?: number | null;
  locationLastUpdate?: string | null;
  gpsLastSeenAt?: string | null;
  gpsOnline?: boolean;
  hasGpsDevice?: boolean;
  nextServiceDue?: string | null;
  nextDueMileage?: number | null;
  serviceAlert?: string | null;
  vin?: string | null;
  imageUrl?: string | null;
}

/** Full vehicle detail (drawer / profile / edit). */
export interface Vehicle {
  id: number;
  name: string;
  registrationNumber: string;
  vehicleCode?: string | null;
  vin?: string | null;
  make?: string | null;
  model?: string | null;
  year?: number | null;
  color?: string | null;
  vehicleType?: string | null;
  seatingCapacity: number;
  fuelAverage: number;
  fuelType: FuelType;
  engineNo?: string | null;
  chassisNo?: string | null;
  currentMileage: number;
  insuranceExpiryDate?: string | null;
  gpsDeviceId?: number | null;
  purchaseDate?: string | null;
  purchasePrice?: number | null;
  purchaseCurrencyCode?: string | null;
  branchId?: number | null;
  departmentId?: number | null;
  status: VehicleStatus;
  isActive?: boolean;
  createdAt: string;
  updatedAt?: string | null;
  /** Most weight it may carry, in kg; loading cargo checks it. */
  payloadKg?: number | null;
  /** Profile enrichment from GetVehicleById */
  driverName?: string | null;
  driverId?: number | null;
  driverPhone?: string | null;
  driverLicenseNumber?: string | null;
  gpsImei?: string | null;
  gpsSim?: string | null;
  engineIgnition?: boolean | null;
  gpsLastSeenAt?: string | null;
  gpsOnline?: boolean;
  hasGpsDevice?: boolean;
  locationLatitude?: number | null;
  locationLongitude?: number | null;
  locationLastUpdate?: string | null;
  locationSpeed?: number | null;
  totalDistanceKm?: number | null;
  batteryLevel?: number | null;
  gsmSignal?: number | null;
  address?: string | null;
  imageUrl?: string | null;
  trackerName?: string | null;
  trackerModel?: string | null;
  trackerBrand?: string | null;
  trackerInstallationDate?: string | null;
  nextServiceDue?: string | null;
  nextDueMileage?: number | null;
  serviceAlert?: string | null;
  companyId?: number | null;
  companyName?: string | null;
}

/** Inner DTO — POST body sends `{ "vehicle": CreateVehicleDto }`. */
export interface CreateVehicleDto {
  name: string;
  registrationNumber: string;
  model?: string | null;
  year?: number | null;
  seatingCapacity: number;
  fuelAverage: number;
  fuelType: FuelType;
  currentMileage: number;
  insuranceExpiryDate?: string | null;
  vehicleCode?: string | null;
  vin?: string | null;
  make?: string | null;
  color?: string | null;
  vehicleType?: string | null;
  engineNo?: string | null;
  chassisNo?: string | null;
  purchaseDate?: string | null;
  purchasePrice?: number | null;
  purchaseCurrencyCode?: string | null;
  branchId?: number | null;
  departmentId?: number | null;
  /** Left empty on an update, the API keeps the stored weight. */
  payloadKg?: number | null;
}

/** Inner DTO — PUT body sends `{ "id": number, "vehicle": UpdateVehicleDto }`. */
export interface UpdateVehicleDto extends CreateVehicleDto {
  status: VehicleStatus;
  /** Super Admin may move the vehicle to another company. */
  companyId?: number | null;
}

export interface CreateVehicleRequest {
  vehicle: CreateVehicleDto;
  saveAsDraft?: boolean;
}

export interface UpdateVehicleRequest {
  id: number;
  vehicle: UpdateVehicleDto;
}

export interface VehicleDocument {
  id: number;
  vehicleId: number;
  documentType: string;
  fileUrl?: string;
  expiryDate?: string;
  notes?: string;
}

export interface VehicleMaintenance {
  id: number;
  vehicleId: number;
  description: string;
  cost: number;
  maintenanceDate: string;
  nextDueDate?: string | null;
  status: MaintenanceStatus;
  serviceProvider?: string | null;
  createdAt: string;
}

export interface VehicleFuelLog {
  id: number;
  vehicleId: number;
  driverId?: number | null;
  liters: number;
  pricePerLiter: number;
  totalCost: number;
  odometerReading: number;
  fuelType: FuelType;
  fuelDate: string;
  station?: string | null;
  createdAt: string;
}

export interface VehicleFuelSummary {
  items: VehicleFuelLog[];
  totalLiters: number;
  totalCost: number;
  totalCount: number;
}

export interface VehicleGps {
  gpsDeviceId?: number | null;
  deviceName?: string | null;
  uniqueId?: string | null;
  isActive?: boolean | null;
  lastSeenAt?: string | null;
  lastIgnition?: boolean | null;
  latitude?: number | null;
  longitude?: number | null;
  speed?: number | null;
  lastUpdate?: string | null;
  simNumber?: string | null;
  modelName?: string | null;
  brandName?: string | null;
  installationDate?: string | null;
  totalDistanceKm?: number | null;
  batteryLevel?: number | null;
  gsmSignal?: number | null;
  address?: string | null;
  gpsOnline?: boolean;
  heading?: number | null;
  fuelLevel?: number | null;
}

export interface ChangeVehicleStatusRequest {
  status: VehicleStatus;
  reason?: string | null;
}

export interface AssignVehicleDriverRequest {
  driverId: number;
  bookingId?: number | null;
  assignmentType?: string | null;
}

export interface AssignVehicleGpsRequest {
  gpsDeviceId: number;
}

export interface UploadVehicleDocumentResult {
  documentId: number;
  fileUrl: string;
  documentType: string;
}
export const VehicleStatusLabels: Record<VehicleStatus, string> = {
  [VehicleStatus.Available]:   'Available',
  [VehicleStatus.OnTrip]:      'On Trip',
  [VehicleStatus.Maintenance]: 'Maintenance',
  [VehicleStatus.Retired]:     'Retired',
  [VehicleStatus.Draft]:       'Draft'
};

export const FuelTypeLabels: Record<FuelType, string> = {
  [FuelType.Petrol]: 'Petrol',
  [FuelType.Diesel]: 'Diesel',
  [FuelType.CNG]:    'CNG'
};

export function normalizeFuelType(value: unknown, fallback: FuelType = FuelType.Petrol): FuelType {
  if (typeof value === 'number' && Number.isFinite(value)) {
    return value as FuelType;
  }
  if (typeof value === 'string') {
    const trimmed = value.trim();
    if (!trimmed) return fallback;
    const asNumber = Number(trimmed);
    if (Number.isFinite(asNumber)) return asNumber as FuelType;
    const byLabel = (Object.entries(FuelTypeLabels) as [string, string][])
      .find(([, label]) => label.toLowerCase() === trimmed.toLowerCase());
    if (byLabel) return Number(byLabel[0]) as FuelType;
    if (trimmed in FuelType) return FuelType[trimmed as keyof typeof FuelType];
  }
  return fallback;
}

export function normalizeVehicleStatus(
  value: unknown,
  fallback: VehicleStatus = VehicleStatus.Available
): VehicleStatus {
  if (typeof value === 'number' && Number.isFinite(value)) {
    return value as VehicleStatus;
  }
  if (typeof value === 'string') {
    const trimmed = value.trim();
    if (!trimmed) return fallback;
    const asNumber = Number(trimmed);
    if (Number.isFinite(asNumber)) return asNumber as VehicleStatus;
    const byLabel = (Object.entries(VehicleStatusLabels) as [string, string][])
      .find(([, label]) => label.toLowerCase() === trimmed.toLowerCase());
    if (byLabel) return Number(byLabel[0]) as VehicleStatus;
    const normalized = trimmed.replace(/\s+/g, '');
    if (normalized in VehicleStatus) return VehicleStatus[normalized as keyof typeof VehicleStatus];
  }
  return fallback;
}

function emptyToNull(value: string | null | undefined): string | null {
  const trimmed = value?.trim();
  return trimmed ? trimmed : null;
}

function toOptionalInt(value: unknown): number | null {
  if (value === '' || value === null || value === undefined) return null;
  const n = Number(value);
  return Number.isFinite(n) ? Math.trunc(n) : null;
}

function toOptionalNumber(value: unknown): number | null {
  const n = Number(value);
  return Number.isFinite(n) ? n : null;
}

function toOptionalIsoDate(value: string | null | undefined): string | null {
  if (value == null) return null;
  if (typeof value === 'string' && value.trim() === '') return null;
  const parsed = new Date(value.includes('T') ? value : `${value}T00:00:00`);
  return Number.isNaN(parsed.getTime()) ? null : parsed.toISOString();
}

export function sanitizeCreateVehicleDto(dto: CreateVehicleDto): CreateVehicleDto {
  return {
    name: dto.name?.trim() || 'Draft Vehicle',
    registrationNumber: normalizePlateNumber(dto.registrationNumber),
    vehicleCode: emptyToNull(dto.vehicleCode ?? undefined),
    vin: emptyToNull(dto.vin ?? undefined),
    make: emptyToNull(dto.make ?? undefined),
    model: emptyToNull(dto.model ?? undefined),
    year: toOptionalInt(dto.year),
    color: emptyToNull(dto.color ?? undefined),
    vehicleType: emptyToNull(dto.vehicleType ?? undefined),
    seatingCapacity: Math.max(1, Number(dto.seatingCapacity) || 1),
    fuelAverage: Math.max(0.1, Number(dto.fuelAverage) || 1),
    fuelType: normalizeFuelType(dto.fuelType),
    engineNo: emptyToNull(dto.engineNo ?? undefined),
    chassisNo: emptyToNull(dto.chassisNo ?? undefined),
    currentMileage: Math.max(0, Number(dto.currentMileage) || 0),
    insuranceExpiryDate: toOptionalIsoDate(dto.insuranceExpiryDate ?? undefined),
    purchaseDate: toOptionalIsoDate(dto.purchaseDate ?? undefined),
    purchasePrice: toOptionalNumber(dto.purchasePrice),
    purchaseCurrencyCode: emptyToNull(dto.purchaseCurrencyCode ?? undefined)?.toUpperCase() ?? null,
    branchId: toOptionalInt(dto.branchId),
    departmentId: toOptionalInt(dto.departmentId),
    payloadKg: dto.payloadKg == null ? null : toOptionalNumber(dto.payloadKg)
  };
}

export function sanitizeUpdateVehicleDto(dto: UpdateVehicleDto): UpdateVehicleDto {
  return {
    ...sanitizeCreateVehicleDto(dto),
    status: normalizeVehicleStatus(dto.status, VehicleStatus.Draft),
    companyId: toOptionalInt(dto.companyId)
  };
}

export function normalizeVehicle(vehicle: Vehicle): Vehicle {
  return {
    ...vehicle,
    fuelType: normalizeFuelType(vehicle.fuelType),
    status: normalizeVehicleStatus(vehicle.status)
  };
}

export function normalizeVehicleListItem(item: VehicleListItem & { Id?: number; Name?: string; RegistrationNumber?: string }): VehicleListItem {
  const raw = item as unknown as Record<string, unknown>;
  return {
    ...item,
    id: Number(item.id ?? raw['Id'] ?? 0),
    name: String(item.name ?? raw['Name'] ?? '').trim(),
    registrationNumber: String(item.registrationNumber ?? raw['RegistrationNumber'] ?? '').trim(),
    fuelType: normalizeFuelType(item.fuelType ?? raw['FuelType']),
    status: normalizeVehicleStatus(item.status ?? raw['Status'])
  };
}

export const MaintenanceStatusLabels: Record<MaintenanceStatus, string> = {
  [MaintenanceStatus.Scheduled]:  'Scheduled',
  [MaintenanceStatus.InProgress]: 'In Progress',
  [MaintenanceStatus.Completed]:  'Completed'
};

/** GET /api/vehicles/summary — register KPIs over the whole tenant fleet (Draft/Retired excluded). */
export interface VehicleSummary {
  totalFleet: number;
  onTrip: number;
  available: number;
  maintenanceDue: number;
  gpsOnline: number;
  gpsOffline: number;
  noTracker: number;
  insuranceExpired: number;
  insuranceExpiringSoon: number;
  insuranceWindowDays: number;
  gpsOnlineWindowMinutes: number;
  generatedAtUtc: string;
}
