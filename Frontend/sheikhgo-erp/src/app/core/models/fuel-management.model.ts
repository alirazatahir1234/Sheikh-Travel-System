// ── Fuel Sensor ─────────────────────────────────────────────────────────────

export type FuelSensorType = 'Analog' | 'DigitalRS232' | 'CanObd' | 'ManualOnly';

export interface FuelSensor {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName?: string | null;
  vehicleRegistration?: string | null;
  sensorType: FuelSensorType;
  sensorModel?: string | null;
  tankCapacityLiters: number;
  calibrationJson?: string | null;
  minVoltage?: number | null;
  maxVoltage?: number | null;
  isActive: boolean;
  installedAt?: string | null;
  createdAt: string;
  updatedAt?: string | null;
  latestFuelLiters?: number | null;
  latestFuelPercentage?: number | null;
  latestReadingAt?: string | null;
}

export interface RegisterFuelSensorRequest {
  vehicleId: number;
  sensorType: FuelSensorType;
  sensorModel?: string | null;
  tankCapacityLiters: number;
  calibrationJson?: string | null;
  minVoltage?: number | null;
  maxVoltage?: number | null;
  installedAt?: string | null;
}

export interface UpdateFuelSensorRequest {
  sensorType?: FuelSensorType | null;
  sensorModel?: string | null;
  tankCapacityLiters?: number | null;
  calibrationJson?: string | null;
  minVoltage?: number | null;
  maxVoltage?: number | null;
  isActive?: boolean | null;
  installedAt?: string | null;
}

// ── Fuel Config ─────────────────────────────────────────────────────────────

export interface FuelConfig {
  id: number;
  tenantId: number;
  refillThresholdLiters: number;
  refillStabilitySeconds: number;
  theftDropThresholdLiters: number;
  theftIgnitionOffOnly: boolean;
  sensorNoiseToleranceLiters: number;
  readingRetentionDays: number;
  smoothingWindowSize: number;
  createdAt: string;
  updatedAt?: string | null;
}

export interface UpdateFuelConfigRequest {
  refillThresholdLiters?: number | null;
  refillStabilitySeconds?: number | null;
  theftDropThresholdLiters?: number | null;
  theftIgnitionOffOnly?: boolean | null;
  sensorNoiseToleranceLiters?: number | null;
  readingRetentionDays?: number | null;
  smoothingWindowSize?: number | null;
}

// ── Dashboard ───────────────────────────────────────────────────────────────

export interface FuelDashboard {
  totalFuelAvailableLiters: number;
  todayConsumptionLiters: number;
  todayFuelExpensesPkr: number;
  refuelingEventsThisWeek: number;
  openTheftAlerts: number;
  averageKmPerLiter?: number | null;
  vehiclesWithSensors: number;
  totalVehicles: number;
}

export interface VehicleFuelStatus {
  vehicleId: number;
  vehicleName: string;
  vehicleRegistration?: string | null;
  driverId?: number | null;
  driverName?: string | null;
  currentFuelLiters?: number | null;
  fuelPercentage?: number | null;
  tankCapacityLiters: number;
  estimatedRangeKm?: number | null;
  lastFuelUpdate?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  ignitionStatus?: boolean | null;
  status: 'Normal' | 'LowFuel' | 'Alert' | 'NoSensor' | 'NoData';
}

// ── Fuel Reading ────────────────────────────────────────────────────────────

export interface FuelReading {
  id: number;
  vehicleId: number;
  vehicleName?: string | null;
  rawValue: number;
  calibratedLiters?: number | null;
  fuelPercentage?: number | null;
  latitude?: number | null;
  longitude?: number | null;
  ignitionStatus?: boolean | null;
  readingSource: string;
  deviceTimestamp: string;
}

// ── Refill Events ───────────────────────────────────────────────────────────

export interface FuelRefillEvent {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName?: string | null;
  vehicleRegistration?: string | null;
  driverId?: number | null;
  driverName?: string | null;
  previousLevelLiters: number;
  newLevelLiters: number;
  fuelAddedLiters: number;
  latitude?: number | null;
  longitude?: number | null;
  locationAddress?: string | null;
  detectionMethod: string;
  sensorReadingId?: number | null;
  fuelTransactionId?: number | null;
  verificationStatus: string;
  eventTime: string;
  createdAt: string;
}

// ── Theft Alerts ────────────────────────────────────────────────────────────

export type FuelAlertSeverity = 'Low' | 'Medium' | 'High' | 'Critical';
export type FuelAlertStatus = 'Open' | 'Investigating' | 'Resolved' | 'FalsePositive';

export interface FuelTheftAlert {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName?: string | null;
  vehicleRegistration?: string | null;
  previousLevelLiters: number;
  currentLevelLiters: number;
  fuelLostLiters: number;
  latitude?: number | null;
  longitude?: number | null;
  ignitionAtEvent?: boolean | null;
  vehicleMoving?: boolean | null;
  severity: FuelAlertSeverity;
  alertStatus: FuelAlertStatus;
  gpsAlertEventId?: number | null;
  eventTime: string;
  resolvedAt?: string | null;
  resolvedBy?: string | null;
  notes?: string | null;
  createdAt: string;
}

export interface ResolveFuelTheftAlertRequest {
  alertStatus: 'Resolved' | 'FalsePositive';
  notes?: string | null;
}

// ── Consumption Records ─────────────────────────────────────────────────────

export interface FuelConsumptionRecord {
  id: number;
  vehicleId: number;
  vehicleName?: string | null;
  vehicleRegistration?: string | null;
  driverId?: number | null;
  driverName?: string | null;
  tripId?: number | null;
  periodType: string;
  periodStart: string;
  periodEnd: string;
  startLevelLiters?: number | null;
  endLevelLiters?: number | null;
  fuelConsumedLiters?: number | null;
  distanceKm?: number | null;
  kmPerLiter?: number | null;
  litersPer100Km?: number | null;
  fuelAddedDuringPeriod: number;
  calculationMethod: string;
}
