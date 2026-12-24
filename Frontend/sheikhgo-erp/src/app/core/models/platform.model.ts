import { STATUS_TOKENS, StatusToken, isSubscriptionStatus } from '../subscription/subscription.util';
import { currencyLabel } from '../utils/currency-label';

export type SwitchableTenantStatus = 'Active' | 'Suspended' | 'Expired' | 'Deactivated';

// ── X1 Company Lifecycle ─────────────────────────────────────────
export type TenantDeletionState = 'Archived' | 'Deleting' | 'Failed' | 'Deleted';

export const TENANT_DELETION_TOKENS: Record<TenantDeletionState, { label: string; icon: string; color: string }> = {
  Archived:  { label: 'Archived',   icon: 'archive',       color: '#92400E' },
  Deleting:  { label: 'Deleting…',  icon: 'delete_sweep',  color: '#B91C1C' },
  Failed:    { label: 'Delete failed', icon: 'error',       color: '#B91C1C' },
  Deleted:   { label: 'Deleted',    icon: 'delete_forever', color: '#6B7280' },
};

export interface TenantDeletionStatus {
  id: number;
  name: string;
  deletedAt?: string | null;
  purgeRequestedAt?: string | null;
  purgedAt?: string | null;
  purgeError?: string | null;
  state?: TenantDeletionState | null;
  isArchived: boolean;
}

export interface TenantPurgeTableRow {
  table: string;
  rows: number;
}

export interface TenantPurgePreview {
  tenantId: number;
  name: string;
  state?: string | null;
  rowsToDelete: number;
  deleted: TenantPurgeTableRow[];
  kept: TenantPurgeTableRow[];
  linksCleared: TenantPurgeTableRow[];
  blockers: string[];
  protectedReason?: string | null;
  purgeError?: string | null;
}

/**
 * What a user of a company switched off by SheikhGo staff reads when the server sends
 * `tenant_deactivated` without a message. Same text as the API's SubscriptionLoginGate.SwitchedOffMessage.
 */
export const TENANT_SWITCHED_OFF_MESSAGE =
  'This company has been switched off by SheikhGo. Contact SheikhGo support to switch it back on.';

/**
 * What "Switched off" means for a company (Tenants.IsActive = 0, wire status `Deactivated`), in
 * the words of the Companies screen's switch-off dialog. On the API: its users are refused at
 * sign-in (SubscriptionLoginGate) and on every request with 403 `tenant_deactivated`
 * (TenantSubscriptionAccessMiddleware). SheikhGo staff can still open the company.
 */
export const TENANT_SWITCHED_OFF_EXPLANATION =
  "Its users can't sign in, and every request from them is refused, until it is switched on again.";

export interface Tenant {
  id: number;
  name: string;
  slug: string;
  code?: string | null;
  tenantType?: string | null;
  country?: string | null;
  subscriptionPlan?: string | null;
  isActive: boolean;
  branchCount: number;
  departmentCount: number;
  roleCount: number;
  location?: string | null;
  createdAt: string;
  activeUserCount: number;
  maxUsers?: number | null;
  activeVehicleCount: number;
  activeDriverCount?: number;
  maxVehicles?: number | null;
  moduleCodes?: string | null;
  subscriptionEndDate?: string | null;
  subscriptionStatus?: string | null;
  /** Present on /platform/tenants/switchable (SG-11). */
  status?: SwitchableTenantStatus | string | null;
  /** L5: active tracker licences. */
  activeLicenceCount?: number;
  /** L5: licensed units (floored at 1 by billing); null when there is no subscription. */
  licensedUnits?: number | null;
  /** L5: billing units in use = max(vehicles, licences). */
  unitsInUse?: number;
  /** X1: present on the archived list. */
  deletionState?: TenantDeletionState | null;
  purgeError?: string | null;
}

/** Platform act-as list including suspended/expired/deactivated (SG-11). */
export interface SwitchableTenant {
  id: number;
  name: string;
  slug: string;
  code?: string | null;
  status: SwitchableTenantStatus | string;
  isActive: boolean;
  subscriptionStatus?: string | null;
}

/** SheikhGo's own company (the platform operator). It can never be switched off. */
export const PLATFORM_TENANT_ID = 1;

/**
 * What the Health column shows: "Switched off" when SheikhGo staff switched the company off,
 * otherwise the subscription status in the same words and colours as the Subscriptions pages
 * ("Healthy" for Active). Never derived from the legacy subscription end date.
 */
export type TenantHealth = StatusToken;

/** How SheikhGo staff reset a company administrator's password. */
export type TenantAdminPasswordResetMode = 'Link' | 'TemporaryPassword';

export interface TenantAdminPasswordResetResult {
  mode: TenantAdminPasswordResetMode;
  adminEmail: string;
  emailSent: boolean;
  /** Only for TemporaryPassword; shown once and never stored. */
  temporaryPassword?: string | null;
}

export interface TenantAdminInfo {
  id: number;
  fullName: string;
  email: string;
  phone?: string | null;
  isActive: boolean;
  status: string;
  lastSignInAt?: string | null;
}

export interface TenantDetail extends Omit<Tenant, 'moduleCodes'> {
  tenantType?: string | null;
  industryType?: string | null;
  storageModel: string;
  status: string;
  dataRegion?: string | null;
  updatedAt?: string | null;
  maxUsers?: number | null;
  maxVehicles?: number | null;
  maxDrivers?: number | null;
  maxBranches?: number | null;
  maxGpsDevices?: number | null;
  moduleCodes: string[];
  website?: string | null;
  supportEmail?: string | null;
  country?: string | null;
  currencyCode?: string | null;
  timeZone?: string | null;
  adminInfo?: TenantAdminInfo | null;
  /** The company record: only platform staff receive these. */
  legalName?: string | null;
  tradeLicenseNumber?: string | null;
  /** The company's own "Phone" setting (Settings → General), which its administrators can also change. */
  companyPhone?: string | null;
  /** Notes of platform staff. Never shown to the company. */
  internalNotes?: string | null;
  /** Billing details from TenantBilling — platform staff only. */
  billingContactName?: string | null;
  billingEmail?: string | null;
  billingAddress?: string | null;
  companyTRN?: string | null;
  /** Company aliases (optional; API may omit — id/name remain canonical). */
  companyId?: number;
  companyName?: string;
}

export interface CompanyFeature {
  featureKey: string;
  moduleKey: string;
  moduleCode?: string;
  name: string;
  displayName?: string | null;
  description?: string | null;
  category?: string | null;
  icon?: string | null;
  route?: string | null;
  status?: string | null;
  isEnabled: boolean;
  sortOrder: number;
  isMobileSupported?: boolean;
  isAISupported?: boolean;
  isGPSSupported?: boolean;
  visible?: boolean;
  canToggle?: boolean;
  isModuleInstalled?: boolean;
  /** True for TenantFeatures add-ons (e.g. GPS geofencing / speed-alerts / route-playback). */
  isAddOn?: boolean;
}

export interface CompanyHierarchyCounts {
  branchCount: number;
  departmentCount: number;
  userCount: number;
  driverCount: number;
  vehicleCount: number;
  moduleCount: number;
  featureCount: number;
}

/** Optional billing input on the company record. When absent the stored values stay. */
export interface TenantBillingInput {
  billingContactName: string | null;
  billingEmail: string | null;
  billingAddress: string | null;
  companyTRN: string | null;
}

/** The company record (PUT /tenants/{id}/company-record). An empty value clears the field. */
export interface UpdateTenantCompanyRecordPayload {
  legalName: string | null;
  tradeLicenseNumber: string | null;
  companyPhone: string | null;
  internalNotes: string | null;
  billing?: TenantBillingInput;
}

export const COMPANY_BILLING_CONTACT_NAME_MAX = 200;
export const COMPANY_BILLING_EMAIL_MAX = 200;
export const COMPANY_BILLING_ADDRESS_MAX = 500;
export const COMPANY_TRN_MAX = 100;

export interface TenantSlugAvailability {
  slug: string;
  available: boolean;
}

/**
 * The rule of the company's own Settings → General "Phone" field. A number saved in another shape
 * would make that page refuse to save, so the platform forms hold to the same rule.
 */
export const COMPANY_PHONE_PATTERN = /^\d{7,20}$/;

/** Empty is allowed; spaces around the number are ignored, as they are trimmed before saving. */
export function isValidCompanyPhone(value: unknown): boolean {
  const phone = String(value ?? '').trim();
  return !phone || COMPANY_PHONE_PATTERN.test(phone);
}
export const COMPANY_LEGAL_NAME_MAX = 200;
export const COMPANY_TRADE_LICENSE_MAX = 100;
export const COMPANY_INTERNAL_NOTES_MAX = 2000;

export interface UpdateTenantPayload {
  name: string;
  moduleCodes?: string[];
}

export interface UpdateTenantBrandingPayload {
  website?: string | null;
  supportEmail?: string | null;
  country?: string | null;
  currencyCode?: string | null;
  timeZone?: string | null;
}

export interface TenantManagementStats {
  activeTenants: number;
  activeUsers: number;
  activeVehicles: number;
  expiringPlans: number;
  tenantsAddedThisMonth: number;
}

export interface TenantModuleDefinition {
  code: string;
  name: string;
  legacyKeys: string[];
  displayName?: string | null;
  description?: string | null;
  category?: string | null;
  version?: string | null;
  icon?: string | null;
  route?: string | null;
  sortOrder?: number;
  dependencies?: string[] | null;
  visible?: boolean;
  isMobileSupported?: boolean;
  isAISupported?: boolean;
  isGPSSupported?: boolean;
  status?: string;
  documentationUrl?: string | null;
  isEnableable?: boolean;
  id?: number | null;
}

export interface ModuleRegistryEntry {
  code: string;
  name: string;
  displayName: string;
  description?: string | null;
  category?: string | null;
  version: string;
  icon?: string | null;
  route?: string | null;
  sortOrder: number;
  dependencies: string[];
  visible: boolean;
  isMobileSupported: boolean;
  isAISupported: boolean;
  isGPSSupported: boolean;
  status: string;
  documentationUrl?: string | null;
  legacyKeys: string[];
  isEnableable: boolean;
  id?: number | null;
  isInstalled?: boolean;
  isLicensed?: boolean;
}

/** Defaults for new companies — Bookings & Trips, Road Speed Alerts, and SheikhGo AI Assistant are opt-in (not listed). */
export const DEFAULT_TENANT_MODULE_CODES = [
  'DASHBOARD', 'FLEET', 'GPS', 'TRAVEL', 'CRM', 'FINANCE', 'ANALYTICS', 'ACCESS'
] as const;

/** Mirrors backend AlertModuleCatalog.DefaultModuleCodes (ALERTS parent + basic default-on children). */
export const DEFAULT_ALERT_MODULE_CODES = [
  'ALERTS', 'ALERT_SOS', 'ALERT_POWER_CUT', 'ALERT_OFFLINE', 'ALERT_ONLINE',
  'ALERT_IGNITION_ON', 'ALERT_IGNITION_OFF', 'ALERT_LOW_BATTERY',
  'ALERT_FUEL_STATION_STOP', 'ALERT_FUEL_FRAUD'
] as const;

/** Premium opt-in alert modules — never in plan defaults. */
export const PREMIUM_ALERT_MODULE_CODES = ['ALERT_GPS_LOST', 'ALERT_LOW_FUEL'] as const;

/** The module that switches fleet alerts on; every alert type (ALERT_*) depends on it. */
export const ALERTS_MODULE_CODE = 'ALERTS';

/** An alert type under the Fleet Alerts module, e.g. ALERT_SOS. */
export function isAlertTypeModule(code: string | null | undefined): boolean {
  return (code || '').toUpperCase().startsWith('ALERT_');
}

/**
 * The foundation every company has, whatever it buys (mirrors backend TenantModuleCatalog.CoreModuleCodes).
 * GPS is not in here: GPS & Fleet, TravelNexus and Cargo are sold separately.
 */
export const ALWAYS_ON_MODULE_CODES = ['DASHBOARD', 'ACCESS'] as const;

/** GPS and Rental bring Fleet along (mirrors backend TenantModuleCatalog.WithProductRules). */
export function isFleetIncluded(selectedCodes: readonly string[]): boolean {
  return selectedCodes.some(c => ['GPS', 'RENTAL'].includes((c || '').toUpperCase()));
}

/** Fleet Alerts and every alert type mean nothing without GPS. */
export function isAlertModule(code: string | null | undefined): boolean {
  return (code || '').toUpperCase() === ALERTS_MODULE_CODE || isAlertTypeModule(code);
}

/** What a chosen module list comes to: the foundation is always there, Fleet follows GPS and Rental, alerts need GPS. */
export function withProductRules(codes: readonly string[]): string[] {
  const next = [...codes];
  const has = (code: string): boolean => next.some(c => c.toUpperCase() === code);
  for (const code of ALWAYS_ON_MODULE_CODES) {
    if (!has(code)) next.push(code);
  }
  if (isFleetIncluded(next) && !has('FLEET')) next.push('FLEET');
  return has('GPS') ? next : next.filter(c => !isAlertModule(c));
}

/** What SheikhGo sells, each on its own. The code is the module that makes a company a customer of the product. */
export type CompanyProductCode = 'GPS' | 'TRAVEL_AGENCY' | 'CARGO_CLEARANCE';

export interface CompanyProduct {
  code: CompanyProductCode;
  name: string;
  description: string;
}

export const COMPANY_PRODUCTS: readonly CompanyProduct[] = [
  { code: 'GPS', name: 'GPS & Fleet', description: 'Live tracking, vehicles, drivers, fuel, maintenance and alerts' },
  { code: 'TRAVEL_AGENCY', name: 'TravelNexus', description: 'Travel agency: enquiries, visas, Umrah, bookings and accounts' },
  { code: 'CARGO_CLEARANCE', name: 'Cargo & Customs', description: 'Importers, shipments, customs clearance and warehouse' }
];

export const TENANT_PLAN_TIERS = ['Enterprise', 'Pro', 'Starter'] as const;

export type BillingCycle = 'Monthly' | 'Yearly';
/** Platform admins may set Monthly or Yearly; default for new provisions is Monthly. */
export const BILLING_CYCLES: readonly BillingCycle[] = ['Monthly', 'Yearly'];
/** New companies are billed once a year (SG-47); Monthly when the plan offers no yearly cycle. */
export const DEFAULT_BILLING_CYCLE: BillingCycle = 'Yearly';

export function billingCycleMonths(cycle: string | null | undefined): number {
  return (cycle ?? '').trim().toLowerCase() === 'yearly' ? 12 : 1;
}

/** Local yyyy-MM-dd for a Date (avoids UTC day-shift from toISOString). */
export function toIsoDate(date: Date): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

/** Subscription period end for a yyyy-MM-dd start date (mirrors backend AddMonths, clamping month-end). */
export function subscriptionPeriodEnd(startIso: string | null | undefined, cycle: string | null | undefined): string | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(startIso ?? '');
  if (!match) return null;
  const [y, m, d] = [Number(match[1]), Number(match[2]) - 1, Number(match[3])];
  const target = new Date(y, m + billingCycleMonths(cycle), 1);
  const lastDay = new Date(target.getFullYear(), target.getMonth() + 1, 0).getDate();
  target.setDate(Math.min(d, lastDay));
  // The last day of the period, both ends included, as the API counts it: 12 Nov yearly ends 11 Nov.
  target.setDate(target.getDate() - 1);
  return toIsoDate(target);
}

export interface PlanQuotas {
  maxUsers: number | null;
  maxVehicles: number | null;
  maxDrivers: number | null;
  maxBranches: number | null;
  maxGpsDevices: number | null;
}

/** Default FX for Pakistan display (mirrors SubscriptionBilling:UsdToPkr). */
export const USD_TO_PKR_DEFAULT = 280;
export const ANNUAL_DISCOUNT_PERCENT = 15;
export const PRO_PLATFORM_FEE_MONTHLY_USD = 25;

export interface PlanDefinition {
  quotas: PlanQuotas;
  moduleCodes: string[];
  description: string;
  bestFor: string;
  /** USD list price per licensed vehicle / month (mirrors backend SubscriptionPlanPricing). */
  monthlyPricePerVehicleUsd: number;
  /** Yearly prepaid USD per vehicle after 15% annual discount. */
  yearlyPricePerVehicleUsd: number;
  /** @deprecated Use yearlyPricePerVehicleUsd — kept as alias for older templates. */
  yearlyPricePerDevice: number;
  /** Pro-only monthly platform fee (USD); waived on annual. */
  platformFeeMonthlyUsd: number;
}

function yearlyFromMonthly(monthlyUsd: number): number {
  return Math.round(monthlyUsd * 12 * (1 - ANNUAL_DISCOUNT_PERCENT / 100) * 100) / 100;
}

export const PLAN_DEFINITIONS: Record<string, PlanDefinition> = {
  Starter: {
    description: 'Starter (Track) — live GPS & theft protection',
    bestFor: 'Small fleets (1–10 vehicles)',
    monthlyPricePerVehicleUsd: 6,
    yearlyPricePerVehicleUsd: yearlyFromMonthly(6),
    yearlyPricePerDevice: yearlyFromMonthly(6),
    platformFeeMonthlyUsd: 0,
    quotas: { maxUsers: 3, maxVehicles: 10, maxDrivers: 10, maxBranches: 1, maxGpsDevices: 1 },
    moduleCodes: ['DASHBOARD', 'FLEET', 'GPS', ...DEFAULT_ALERT_MODULE_CODES, 'ACCESS']
  },
  Pro: {
    description: 'Pro (Optimize) — ops suite + platform fee on monthly',
    bestFor: 'Growing logistics & service fleets (10–50)',
    monthlyPricePerVehicleUsd: 12,
    yearlyPricePerVehicleUsd: yearlyFromMonthly(12),
    yearlyPricePerDevice: yearlyFromMonthly(12),
    platformFeeMonthlyUsd: PRO_PLATFORM_FEE_MONTHLY_USD,
    quotas: { maxUsers: 10, maxVehicles: 50, maxDrivers: 50, maxBranches: 5, maxGpsDevices: 1 },
    moduleCodes: ['DASHBOARD', 'FLEET', 'GPS', ...DEFAULT_ALERT_MODULE_CODES, 'RENTAL', 'CRM', 'FINANCE', 'ANALYTICS', 'ACCESS']
  },
  Enterprise: {
    description: 'Enterprise (ERP) — full RBAC & ERP modules',
    bestFor: 'Large transport & corporate fleets (50+)',
    monthlyPricePerVehicleUsd: 20,
    yearlyPricePerVehicleUsd: yearlyFromMonthly(20),
    yearlyPricePerDevice: yearlyFromMonthly(20),
    platformFeeMonthlyUsd: 0,
    quotas: { maxUsers: null, maxVehicles: null, maxDrivers: null, maxBranches: null, maxGpsDevices: 1 },
    // Routes (TRAVEL) included; Bookings & Trips + Road Speed Alerts + SheikhGo AI Assistant stay manual opt-in.
    moduleCodes: ['DASHBOARD', 'FLEET', 'GPS', ...DEFAULT_ALERT_MODULE_CODES, 'RENTAL', 'TRAVEL', 'CRM', 'FINANCE', 'ANALYTICS', 'ACCESS']
  }
};

export function applyPlanDefaults(planName: string): PlanDefinition {
  return PLAN_DEFINITIONS[planName] ?? PLAN_DEFINITIONS['Enterprise'];
}

export function planMonthlyAmountUsd(
  planName: string | null | undefined,
  devices: number | null | undefined,
  billingCycle: 'Monthly' | 'Yearly' = 'Monthly'
): number {
  const def = applyPlanDefaults(planName ?? 'Enterprise');
  const seats = Math.max(1, Math.floor(devices ?? 1));
  const vehicles = def.monthlyPricePerVehicleUsd * seats;
  const fee = billingCycle === 'Yearly' ? 0 : def.platformFeeMonthlyUsd;
  return Math.round((vehicles + fee) * 100) / 100;
}

/** Yearly prepaid USD package = yearly per-vehicle × seats (platform fee waived). */
export function planYearlyAmount(planName: string | null | undefined, devices: number | null | undefined): number {
  const per = applyPlanDefaults(planName ?? 'Enterprise').yearlyPricePerVehicleUsd;
  return Math.round(per * Math.max(1, Math.floor(devices ?? 1)) * 100) / 100;
}

export function usdToPkr(usd: number, rate = USD_TO_PKR_DEFAULT): number {
  return Math.round(usd * rate * 100) / 100;
}

export const TENANT_TYPES = [
  'Travel Agency',
  'Logistics Company',
  'Fleet Operator',
  'Corporate Transport'
] as const;

export const INDUSTRY_TYPES = [
  'Logistics & Transport',
  'Travel & Tourism',
  'Corporate Mobility',
  'Public Transit'
] as const;

export const STORAGE_MODELS = [
  { value: 'SharedDatabase', label: 'Shared Database (Default)' },
  { value: 'DedicatedDatabase', label: 'Dedicated Database' }
] as const;

export const GPS_PROVIDERS = ['Teltonika', 'Queclink', 'Concox', 'Ruptela', 'Other'] as const;

export const MODULE_ICONS: Record<string, string> = {
  DASHBOARD: 'dashboard',
  FLEET: 'local_shipping',
  GPS: 'my_location',
  RENTAL: 'car_rental',
  TRAVEL_AGENCY: 'flight_takeoff',
  CARGO_CLEARANCE: 'inventory_2',
  /** Roads / route catalog — independent of Bookings & Trips. */
  TRAVEL: 'alt_route',
  /** Opt-in bookings + trips (not in DEFAULT_TENANT_MODULE_CODES). */
  BOOKINGS: 'event_note',
  CRM: 'groups',
  FINANCE: 'account_balance_wallet',
  HR: 'badge',
  ANALYTICS: 'bar_chart',
  ACCESS: 'admin_panel_settings',
  /** Premium SheikhGo AI Assistant — opt-in only; not in DEFAULT_TENANT_MODULE_CODES or plan defaults. */
  AI: 'smart_toy',
  /** Mirrors backend AlertModuleCatalog icons (API `icon` takes precedence). */
  ALERTS: 'notifications_active',
  ALERT_SOS: 'emergency',
  ALERT_POWER_CUT: 'power_off',
  ALERT_OFFLINE: 'cloud_off',
  ALERT_ONLINE: 'cloud_done',
  ALERT_IGNITION_ON: 'toggle_on',
  ALERT_IGNITION_OFF: 'toggle_off',
  ALERT_LOW_BATTERY: 'battery_alert',
  ALERT_GPS_LOST: 'gps_off',
  ALERT_LOW_FUEL: 'local_gas_station',
  ALERT_FUEL_STATION_STOP: 'local_gas_station',
  ALERT_FUEL_FRAUD: 'gpp_bad'
};

/** `POST /tenants/provision`: the new company and what happened to the administrator's invitation. */
export interface ProvisionTenantResult {
  tenantId: number;
  /** Failed: the company exists, but the email did not go out and the administrator has no way in yet. */
  adminInvitation: 'Sent' | 'Failed' | 'NotRequested';
}

/** A published plan available for Add Company, from GET /tenants/published-plans. */
export interface PublishedPlan {
  planCode: string;
  planName: string;
  currencyCode: string;
  unitPriceMonthly: number;
  priceYearly?: number;
  yearlyDiscountPct: number;
  minUnits: number;
  trialDays: number;
  offerMonthly: boolean;
  offerYearly: boolean;
  invoiceLeadDays: number;
  defaultModuleCodes: string[];
  /** Flat = one price per company; PerUnit = per vehicle. */
  pricingModel?: 'PerUnit' | 'Flat';
  /** The plan's price is a dummy one, not agreed yet. */
  priceIsPlaceholder?: boolean;
  /** Modules sold next to this plan for their own price. */
  addOnPrices?: AddOnPrice[];
}

/** The price of a module sold next to a plan, per company. */
export interface AddOnPrice {
  moduleCode: string;
  priceMonthly: number;
  /** Exact price of a whole year; null = twelve months less the plan's yearly discount. */
  priceYearly?: number | null;
  priceIsPlaceholder?: boolean;
}

export interface ProvisionTenantRequest {
  name: string;
  slug: string;
  adminEmail: string;
  /** Typed by the operator. Left out when the administrator is invited by email. */
  adminPassword?: string;
  /** Email the administrator a link to set their own password instead. */
  sendAdminInvitation?: boolean;
  adminFullName: string;
  code?: string;
  legalName?: string;
  tradeLicenseNumber?: string;
  companyPhone?: string;
  /** Notes of platform staff. Never shown to the company. */
  internalNotes?: string;
  tenantType?: string;
  industryType?: string;
  storageModel?: string;
  status?: string;
  dataRegion?: string;
  planName?: string;
  /** Plan code from the published plans list. Takes precedence over planName. */
  planCode?: string;
  maxUsers?: number;
  maxVehicles?: number;
  maxDrivers?: number;
  maxBranches?: number;
  maxGpsDevices?: number;
  moduleCodes?: string[];
  /** Monthly | Yearly (backend default: Yearly). */
  billingCycle?: BillingCycle;
  /** ISO date (yyyy-MM-dd). Backend default: today. */
  subscriptionStartDate?: string;
  /** ISO date (yyyy-MM-dd). Backend default: start + one billing cycle. */
  subscriptionEndDate?: string;
  adminMobile?: string;
  country?: string;
  currencyCode?: string;
  timeZone?: string;
  website?: string;
  supportEmail?: string;
  isMfaRequired?: boolean;
  passwordExpiryDays?: number;
  sessionTimeoutMinutes?: number;
  isGdprEnabled?: boolean;
  isAuditLoggingEnabled?: boolean;
  isVatEnabled?: boolean;
  generateOrganizationStructure?: boolean;
  headOfficeName?: string;
  defaultBranchName?: string;
  defaultDepartments?: string;
  billingContactName?: string;
  billingEmail?: string;
  billingAddress?: string;
  companyTRN?: string;
  gpsProviderName?: string;
}

export type TenantPlanTier = 'Enterprise' | 'Pro' | 'Starter' | string;

export interface TenantPlanMeta {
  label: string;
  cssClass: string;
  icon: string;
}

export function tenantPlanMeta(plan?: string | null): TenantPlanMeta {
  const normalized = (plan ?? 'Starter').toLowerCase();
  if (normalized.includes('enterprise')) {
    return { label: 'Enterprise', cssClass: 'plan-enterprise', icon: 'workspace_premium' };
  }
  if (normalized.includes('pro')) {
    return { label: 'Pro', cssClass: 'plan-pro', icon: 'bolt' };
  }
  return { label: plan?.trim() || 'Starter', cssClass: 'plan-starter', icon: 'shuffle' };
}

export function tenantDisplayCode(tenant: Pick<Tenant, 'id' | 'code'>): string {
  return tenant.code?.trim() || `SK-${String(tenant.id).padStart(4, '0')}`;
}

export function tenantModuleList(tenant: Pick<Tenant, 'moduleCodes'>): string[] {
  return (tenant.moduleCodes ?? '')
    .split(',')
    .map(c => c.trim())
    .filter(Boolean);
}

/** A company without Fleet pays a flat price: vehicles it wrote down for its cargo are not counted against its units. */
function countsVehicles(tenant: Pick<Tenant, 'moduleCodes'>): boolean {
  const modules = tenantModuleList(tenant);
  return !modules.length || modules.includes('FLEET');
}

export function tenantUsageLabel(tenant: Tenant): string {
  const used = tenant.unitsInUse ?? tenant.activeVehicleCount ?? 0;
  const max = tenant.licensedUnits;
  return max && max > 0 && countsVehicles(tenant) ? `${used} / ${max} units` : `${used} units`;
}

export function tenantUsagePercent(tenant: Tenant): number {
  const max = tenant.licensedUnits;
  if (!max || max <= 0 || !countsVehicles(tenant)) return 0;
  const used = tenant.unitsInUse ?? tenant.activeVehicleCount ?? 0;
  return Math.min(100, Math.round((used / max) * 100));
}

export function tenantOverLimit(tenant: Tenant): boolean {
  const max = tenant.licensedUnits;
  if (!max || max <= 0 || !countsVehicles(tenant)) return false;
  const used = tenant.unitsInUse ?? tenant.activeVehicleCount ?? 0;
  return used > max;
}

const SWITCHED_OFF: TenantHealth = { label: 'Switched off', text: '#991B1B', background: '#FEE2E2', dot: '#B91C1C' };
const NO_SUBSCRIPTION: TenantHealth = { label: 'No subscription', text: '#475569', background: '#F8FAFC', dot: '#94A3B8' };

export function tenantHealth(tenant: Pick<Tenant, 'isActive' | 'subscriptionStatus'>): TenantHealth {
  if (!tenant.isActive) return SWITCHED_OFF;
  const status = tenant.subscriptionStatus?.trim();
  if (!status) return NO_SUBSCRIPTION;
  if (!isSubscriptionStatus(status)) return { ...NO_SUBSCRIPTION, label: status };
  const token = STATUS_TOKENS[status];
  return status === 'Active' ? { ...token, label: 'Healthy' } : token;
}

/** The Health label alone (CSV export, search). */
export function tenantHealthStatus(tenant: Pick<Tenant, 'isActive' | 'subscriptionStatus'>): string {
  return tenantHealth(tenant).label;
}

export function formatModuleBadge(code: string): string {
  const map: Record<string, string> = {
    DASHBOARD: 'Dashboard',
    FLEET: 'Fleet',
    GPS: 'GPS',
    TRAVEL: 'Routes',
    BOOKINGS: 'Bookings & Trips',
    CRM: 'CRM',
    FINANCE: 'Finance',
    ANALYTICS: 'Analytics',
    ACCESS: 'Access',
    HR: 'HR',
    RENTAL: 'Rental',
    AI: 'SheikhGo AI Assistant'
  };
  return map[code] ?? code;
}

export enum BranchStatus {
  Active = 1,
  Inactive = 2,
  Maintenance = 3,
  Closed = 4
}

export interface Branch {
  id: number;
  tenantId: number;
  parentBranchId?: number | null;
  branchCode: string;
  name: string;
  branchType?: string | null;
  branchManagerUserId?: number | null;
  branchManagerName?: string | null;
  phone?: string | null;
  email?: string | null;
  address?: string | null;
  city?: string | null;
  country?: string | null;
  timeZone?: string | null;
  currencyCode?: string | null;
  status: BranchStatus;
  isGpsEnabled: boolean;
  isActive: boolean;
}

export interface BranchPayload {
  branchCode: string;
  name: string;
  branchType?: string | null;
  parentBranchId?: number | null;
  branchManagerUserId?: number | null;
  phone?: string | null;
  email?: string | null;
  address?: string | null;
  city?: string | null;
  country?: string | null;
  timeZone?: string | null;
  currencyCode?: string | null;
  status: BranchStatus;
  isGpsEnabled: boolean;
}

export interface Department {
  id: number;
  tenantId: number;
  /** Present when assigned via Hierarchy; null/omitted = unassigned. */
  branchId?: number | null;
  name: string;
  departmentHeadUserId?: number | null;
  departmentHeadName?: string | null;
  staffCount: number;
  isActive: boolean;
  createdAt: string;
}

export interface DepartmentPayload {
  name: string;
  departmentHeadUserId?: number | null;
}

export interface PlatformRole {
  id: number;
  tenantId: number;
  name: string;
  code: string;
  isSystem: boolean;
  isActive: boolean;
  permissions: string[];
}

export interface Permission {
  id: number;
  moduleName: string;
  permissionCode: string;
  description?: string | null;
  displayName?: string | null;
  category?: string | null;
  sortOrder?: number;
  visible?: boolean;
  action?: string | null;
  moduleKey?: string | null;
}

export interface EffectivePermission {
  code: string;
  displayName: string;
  category?: string | null;
  moduleKey?: string | null;
  action?: string;
  sourceRoleCodes?: string[] | null;
}

export interface MenuCatalogItem {
  id: number;
  moduleId: number;
  name: string;
  displayName: string;
  description?: string | null;
  category?: string | null;
  route?: string | null;
  icon?: string | null;
  permissionCode?: string | null;
  sortOrder: number;
  isActive: boolean;
  visible: boolean;
  featureKey?: string | null;
  moduleKey?: string | null;
  isMobileSupported: boolean;
  parentId?: number | null;
}

export interface MenuCatalogModule {
  id: number;
  moduleKey: string;
  name: string;
  displayName: string;
  description?: string | null;
  icon?: string | null;
  sortOrder: number;
  isCollapsible: boolean;
  visible: boolean;
  items: MenuCatalogItem[];
}

export interface MenuCatalog {
  modules: MenuCatalogModule[];
}

export interface UpdateMenuModulePayload {
  displayName?: string | null;
  icon?: string | null;
  sortOrder: number;
  visible: boolean;
  isCollapsible: boolean;
}

export interface UpdateMenuItemPayload {
  displayName?: string | null;
  description?: string | null;
  category?: string | null;
  route?: string | null;
  icon?: string | null;
  permissionCode?: string | null;
  sortOrder: number;
  isActive: boolean;
  visible: boolean;
  featureKey?: string | null;
  moduleKey?: string | null;
  isMobileSupported: boolean;
}

export interface CreateMenuItemPayload {
  moduleId: number;
  name: string;
  displayName?: string | null;
  description?: string | null;
  category?: string | null;
  route?: string | null;
  icon?: string | null;
  permissionCode?: string | null;
  sortOrder: number;
  visible?: boolean;
  featureKey?: string | null;
  moduleKey?: string | null;
  isMobileSupported?: boolean;
}

export interface CompanyNavSummary {
  moduleCount: number;
  itemCount: number;
  topModuleLabels: string[];
  mobileItemLabels: string[];
}

export interface CompanyDataScope {
  mode: string;
  isCompanyWide: boolean;
  branchIds: number[];
  departmentIds: number[];
  branchLabels: string[];
  departmentLabels: string[];
  source: string;
  homeBranchId?: number | null;
  homeDepartmentId?: number | null;
}

export interface ResolvedWorkspace {
  key: string;
  displayName: string;
  homeRoute: string;
  icon?: string | null;
  defaultDashboardKey?: string | null;
  source: string;
  moduleKeys: string[];
  isMobileSupported?: boolean;
}

export interface WorkspaceDefinition {
  workspaceKey: string;
  displayName: string;
  description?: string | null;
  category?: string | null;
  icon?: string | null;
  homeRoute: string;
  sortOrder: number;
  visible: boolean;
  isActive: boolean;
  isMobileSupported: boolean;
  moduleKeys: string[];
  featureKey?: string | null;
  defaultDashboardKey?: string | null;
  isEnabled?: boolean;
  canToggle?: boolean;
}

export interface CompanyWorkspace {
  workspaceKey: string;
  displayName: string;
  description?: string | null;
  category?: string | null;
  icon?: string | null;
  homeRoute: string;
  isEnabled: boolean;
  isMobileSupported: boolean;
  moduleKeys: string[];
  defaultDashboardKey?: string | null;
  canToggle: boolean;
}

export interface UpdateWorkspaceDefinitionPayload {
  displayName: string;
  description?: string | null;
  category?: string | null;
  icon?: string | null;
  homeRoute: string;
  sortOrder: number;
  visible: boolean;
  isActive: boolean;
  isMobileSupported: boolean;
  moduleKeys?: string[];
  featureKey?: string | null;
  defaultDashboardKey?: string | null;
}

export interface CreateWorkspaceDefinitionPayload {
  workspaceKey: string;
  displayName: string;
  description?: string | null;
  category?: string | null;
  icon?: string | null;
  homeRoute: string;
  sortOrder: number;
  visible: boolean;
  isMobileSupported: boolean;
  moduleKeys?: string[];
  featureKey?: string | null;
  defaultDashboardKey?: string | null;
}

export interface DashboardDefinition {
  dashboardKey: string;
  displayName: string;
  description?: string | null;
  audience: string;
  defaultWorkspaceKey?: string | null;
  category?: string | null;
  sortOrder: number;
  status: string;
  visible: boolean;
  isSystem: boolean;
  isActive: boolean;
  widgetCount?: number;
}

export interface DashboardWidgetDefinition {
  widgetKey: string;
  displayName: string;
  category?: string | null;
  icon?: string | null;
  permissionCode?: string | null;
  featureKey?: string | null;
  moduleKey?: string | null;
  supportsErp: boolean;
  supportsMobile: boolean;
  sortOrder: number;
  status: string;
  visible: boolean;
  isActive: boolean;
}

export interface DashboardLayoutItem {
  widgetKey: string;
  displayName: string;
  category?: string | null;
  icon?: string | null;
  sortOrder: number;
  isVisible: boolean;
  permissionCode?: string | null;
  featureKey?: string | null;
  moduleKey?: string | null;
  supportsErp?: boolean;
  supportsMobile?: boolean;
}

export interface DashboardDetail {
  definition: DashboardDefinition;
  layout: DashboardLayoutItem[];
}

export interface ResolvedDashboard {
  key: string;
  displayName: string;
  audience: string;
  source: string;
  widgetKeys: string[];
  widgets: DashboardLayoutItem[];
}

export interface CompanyDashboardSummary {
  key?: string | null;
  displayName?: string | null;
  widgetKeys: string[];
  source: string;
}

export interface UpdateDashboardDefinitionPayload {
  displayName: string;
  description?: string | null;
  audience: string;
  defaultWorkspaceKey?: string | null;
  category?: string | null;
  sortOrder: number;
  visible: boolean;
  isActive: boolean;
}

export interface UpdateDashboardLayoutItemPayload {
  widgetKey: string;
  sortOrder: number;
  isVisible?: boolean;
}

export interface UpdateDashboardLayoutPayload {
  items: UpdateDashboardLayoutItemPayload[];
}

export const BRANCH_TYPES = ['Hub', 'Office', 'Depot', 'Warehouse'] as const;

export const BRANCH_COUNTRIES = [
  'United Arab Emirates',
  'Pakistan',
  'Saudi Arabia',
  'Qatar',
  'Oman',
  'Bahrain',
  'Kuwait'
] as const;

export const BRANCH_TIMEZONES = [
  'Asia/Dubai',
  'Asia/Karachi',
  'Asia/Riyadh',
  'Asia/Qatar',
  'Asia/Muscat',
  'Asia/Bahrain',
  'Asia/Kuwait'
] as const;

export const DEFAULT_CURRENCY = 'PKR';
/** Default country of a new company; keep it the country whose currency is DEFAULT_CURRENCY. */
export const DEFAULT_COUNTRY = 'Pakistan';

export const BRANCH_CURRENCIES = ['PKR', 'AED', 'SAR', 'QAR', 'OMR', 'BHD', 'KWD', 'USD'] as const;

export function formatCurrency(amount?: number | null, currency = DEFAULT_CURRENCY): string {
  const value = Number(amount ?? 0);
  const label = currencyLabel(currency);
  if (!Number.isFinite(value)) return `${label} 0`;
  if (value >= 1_000_000) return `${label} ${(value / 1_000_000).toFixed(1)}M`;
  if (value >= 1000) return `${label} ${Math.round(value / 1000)}k`;
  return `${label} ${value.toLocaleString('en-PK')}`;
}

/** Normalizes API stats from current or legacy management-stats payloads. */
export function normalizeTenantManagementStats(raw: Record<string, unknown> | null | undefined): TenantManagementStats {
  const n = (key: string, fallback = 0) => {
    const v = raw?.[key];
    return typeof v === 'number' && Number.isFinite(v) ? v : fallback;
  };

  if (raw && 'activeTenants' in raw) {
    return {
      activeTenants: n('activeTenants'),
      activeUsers: n('activeUsers'),
      activeVehicles: n('activeVehicles'),
      expiringPlans: n('expiringPlans'),
      tenantsAddedThisMonth: n('tenantsAddedThisMonth')
    };
  }

  return {
    activeTenants: n('totalTenants'),
    activeUsers: 0,
    activeVehicles: 0,
    expiringPlans: 0,
    tenantsAddedThisMonth: n('tenantsAddedThisMonth')
  };
}

// Organization Designer Types
export interface OrganizationTree {
  tenantId: number;
  tenantName: string;
  branches: OrganizationBranch[];
  unassignedDepartments: OrganizationDepartment[];
}

export interface OrganizationBranch {
  id: number;
  parentBranchId?: number | null;
  branchCode: string;
  name: string;
  branchType?: string | null;
  city?: string | null;
  country?: string | null;
  isActive: boolean;
  status: number;
  departments: OrganizationDepartment[];
}

export interface OrganizationDepartment {
  id: number;
  branchId?: number | null;
  name: string;
  departmentHeadName?: string | null;
  staffCount: number;
  isActive: boolean;
}

export interface DepartmentPayloadWithBranch {
  name: string;
  departmentHeadUserId?: number | null;
  branchId?: number | null;
}

export interface RoleSummary {
  id: number;
  tenantId: number;
  name: string;
  code: string;
  isSystem: boolean;
  isActive: boolean;
  userCount: number;
  permissionCount: number;
  permissions: string[];
  displayName?: string | null;
  description?: string | null;
  category?: string | null;
  roleType?: string | null;
  sortOrder?: number;
  visible?: boolean;
}

export interface TenantSecuritySettings {
  isMfaRequired: boolean;
  passwordExpiryDays?: number | null;
  sessionTimeoutMinutes?: number | null;
  isGdprEnabled: boolean;
  isAuditLoggingEnabled: boolean;
  isVatEnabled: boolean;
}

/** Stage 13 Security Center — effective policy row for a company. */
export interface SecurityPolicyValue {
  policyKey: string;
  displayName: string;
  category: string;
  description?: string | null;
  valueType: string;
  defaultValue: string;
  effectiveValue: string;
  tenantValue?: string | null;
  updatedDate?: string | null;
  updatedBy?: number | null;
  isOverridden: boolean;
}

export interface SecurityPolicyDefinition {
  policyKey: string;
  displayName: string;
  category: string;
  description?: string | null;
  defaultValue: string;
  valueType: string;
  sortOrder: number;
  visible: boolean;
  isActive: boolean;
  isSystem: boolean;
}

export type AuditLevel = 'Always' | 'Errors' | 'Critical';
export const AUDIT_LEVELS: AuditLevel[] = ['Always', 'Errors', 'Critical'];

export interface UpdateSecurityCompanyPoliciesPayload {
  tenantId?: number | null;
  values: Record<string, string>;
}

/** Safe session summary — no IP lists or complexity rules. */
export interface SecurityCompanySummary {
  passwordExpiryDays?: number | null;
  idleTimeoutMinutes?: number | null;
  absoluteTimeoutMinutes?: number | null;
  auditLevel: string;
  lockoutEnabled: boolean;
  mfaRequired: boolean;
  passwordExpired?: boolean;
  passwordDaysRemaining?: number | null;
}

export interface AuditEventListItem {
  id: number;
  tenantId: number;
  /** Null = platform aggregate / no single target (SG-07). */
  targetTenantId?: number | null;
  companyName?: string | null;
  userId?: number | null;
  userName?: string | null;
  eventKey: string;
  displayName: string;
  category: string;
  severity: string;
  entityType?: string | null;
  entityId?: number | null;
  action?: string | null;
  success: boolean;
  message?: string | null;
  ipAddress?: string | null;
  createdOn: string;
}

export interface AuditEventDetail extends AuditEventListItem {
  oldValues?: string | null;
  newValues?: string | null;
  userAgent?: string | null;
  correlationId?: string | null;
}

export interface AuditEventDefinition {
  eventKey: string;
  displayName: string;
  category: string;
  severity: string;
  description?: string | null;
  sortOrder: number;
  visible: boolean;
  isActive: boolean;
  isSystem: boolean;
}

export interface AuditEventSearchFilter {
  page?: number;
  pageSize?: number;
  tenantId?: number | null;
  userId?: number | null;
  category?: string;
  eventKey?: string;
  entityType?: string;
  entityId?: number | null;
  severity?: string;
  success?: boolean | null;
  fromDate?: string;
  toDate?: string;
  search?: string;
}

// Stage 16 — GPS Device Control Center
export interface GpsControlDashboard {
  manufacturers: number;
  models: number;
  commands: number;
  templates: number;
  queued: number;
  failed: number;
  onlineDevices: number;
  offlineDevices: number;
}

export interface GpsManufacturer {
  id: number;
  name: string;
  vendorKey?: string | null;
  website?: string | null;
  description?: string | null;
  defaultProtocol?: string | null;
  supportsTraccar: boolean;
  supportsSms: boolean;
  isActive: boolean;
}

export interface GpsTrackerModel {
  id: number;
  trackerBrandId: number;
  brandName: string;
  name: string;
  catalogKey?: string | null;
  protocol: string;
  protocolLabel: string;
  defaultPort: number;
  firmwareHint?: string | null;
  supportsEngineCutOff: boolean;
  supportsRelay: boolean;
  isActive: boolean;
}

export interface GpsCapability {
  capabilityKey: string;
  displayName: string;
  category: string;
  description?: string | null;
  sortOrder: number;
  isActive: boolean;
}

export interface GpsCommandDefinition {
  commandKey: string;
  displayName: string;
  category: string;
  description?: string | null;
  requiredCapabilityKey?: string | null;
  dangerLevel: string;
  requiresApproval: boolean;
  requiresReason: boolean;
  sortOrder: number;
  isActive: boolean;
}

export interface GpsCommandParameter {
  id: number;
  commandKey: string;
  paramKey: string;
  displayName: string;
  dataType: string;
  isRequired: boolean;
  defaultValue?: string | null;
  minValue?: number | null;
  maxValue?: number | null;
  sortOrder: number;
}

export interface GpsCommandTemplate {
  id: number;
  trackerModelId: number;
  modelName?: string | null;
  commandKey: string;
  transport: string;
  payloadTemplate: string;
  traccarType?: string | null;
  parserKey?: string | null;
  firmwareMin?: string | null;
  firmwareMax?: string | null;
  templateVersion: number;
  isActive: boolean;
}

export interface GpsTranslateRequest {
  deviceId?: number | null;
  trackerModelId?: number | null;
  commandKey: string;
  parameters?: Record<string, string>;
  firmwareVersion?: string;
  useSimulator?: boolean;
}

export interface GpsTranslateResult {
  success: boolean;
  error?: string | null;
  commandKey: string;
  transport: string;
  renderedPayload: string;
  traccarType?: string | null;
  templateId?: number | null;
  parserKey?: string | null;
  requiresApproval: boolean;
  dangerLevel: string;
}

export interface GpsSimulateResult {
  translation: GpsTranslateResult;
  transport: { success: boolean; transport: string; responseText?: string | null; error?: string | null };
  parsed?: Record<string, string> | null;
}

export interface AuditRetention {
  retentionDays: number;
  auditEnabled: boolean;
  auditLevel: string;
}

export interface RoleTemplate {
  code: string;
  name: string;
  permissionCount: number;
  permissions: string[];
  displayName?: string | null;
  description?: string | null;
  category?: string | null;
}

export interface ModuleStatus {
  code: string;
  name: string;
  isEnabled: boolean;
  displayName?: string | null;
  description?: string | null;
  category?: string | null;
  version?: string | null;
  icon?: string | null;
  route?: string | null;
  sortOrder?: number;
  dependencies?: string[] | null;
  visible?: boolean;
  isMobileSupported?: boolean;
  isAISupported?: boolean;
  isGPSSupported?: boolean;
  status?: string;
  documentationUrl?: string | null;
  isInstalled?: boolean;
  isLicensed?: boolean;
  canToggle?: boolean;
  /** Core always-on TenantModule (e.g. GPS) — not an opt-in toggle. */
  isCoreAlwaysOn?: boolean;
  isPremiumAddOn?: boolean;
}

export interface LicenseLimit {
  resource: string;
  used: number;
  limit?: number | null;
}

export interface TenantModuleOverview {
  tenantId: number;
  tenantName: string;
  planName?: string | null;
  modules: ModuleStatus[];
  licenseLimits: LicenseLimit[];
}

export interface LicenseSummary {
  subscriptionCode?: string | null;
  planName?: string | null;
  planDisplayName?: string | null;
  status: string;
  startDate?: string | null;
  endDate?: string | null;
  autoRenew: boolean;
  licensedModuleCodes?: string[];
  featuresLocked?: boolean;
  overdueAmount?: number;
  billingMessage?: string | null;
}

export interface CompanyLicense {
  companyId: number;
  tenantId: number;
  companyName: string;
  subscriptionCode?: string | null;
  planName?: string | null;
  planDisplayName?: string | null;
  status: string;
  startDate?: string | null;
  endDate?: string | null;
  autoRenew: boolean;
  licensedModules: string[];
  installedModules: string[];
  maxUsers?: number | null;
  maxDrivers?: number | null;
  maxVehicles?: number | null;
  maxBranches?: number | null;
  maxGpsDevices?: number | null;
  storageQuotaGb?: number | null;
  aiCredits?: number | null;
  gpsEnabled: boolean;
  usedUsers: number;
  usedDrivers: number;
  usedVehicles: number;
  usedBranches: number;
  usedGpsDevices: number;
}

export const BRANCH_STATUS_OPTIONS: { value: BranchStatus; label: string; hint: string }[] = [
  { value: BranchStatus.Active, label: 'Active', hint: 'Visible in all systems' },
  { value: BranchStatus.Inactive, label: 'Inactive', hint: 'Archived status' },
  { value: BranchStatus.Maintenance, label: 'Under Maintenance', hint: 'Temporarily unavailable' },
  { value: BranchStatus.Closed, label: 'Closed', hint: 'Permanently closed' }
];

/** Coerce API/form status (number, numeric string, or enum name) to BranchStatus. */
export function normalizeBranchStatus(
  value: unknown,
  fallback: BranchStatus = BranchStatus.Active
): BranchStatus {
  if (typeof value === 'string') {
    const trimmed = value.trim();
    if (!trimmed) return fallback;
    const byName = (BranchStatus as unknown as Record<string, BranchStatus | string>)[trimmed];
    if (typeof byName === 'number') return byName;
    const byLabel = BRANCH_STATUS_OPTIONS.find(
      o => o.label.toLowerCase() === trimmed.toLowerCase()
    );
    if (byLabel) return byLabel.value;
  }
  const n = Number(value);
  return (Object.values(BranchStatus) as Array<string | number>).includes(n)
    ? (n as BranchStatus)
    : fallback;
}

export function branchStatusLabel(status: BranchStatus | string | number | null | undefined): string {
  const normalized = normalizeBranchStatus(status);
  return BRANCH_STATUS_OPTIONS.find(o => o.value === normalized)?.label ?? 'Unknown';
}

export function normalizeBranch(branch: Branch): Branch {
  return { ...branch, status: normalizeBranchStatus(branch.status) };
}

// Stage 16 — GPS Device Control Center
export interface GpsControlDashboard {
  manufacturers: number;
  models: number;
  commands: number;
  templates: number;
  queued: number;
  failed: number;
  onlineDevices: number;
  offlineDevices: number;
}

export interface GpsManufacturer {
  id: number;
  name: string;
  vendorKey?: string | null;
  website?: string | null;
  description?: string | null;
  defaultProtocol?: string | null;
  supportsTraccar: boolean;
  supportsSms: boolean;
  isActive: boolean;
}

export interface GpsTrackerModel {
  id: number;
  trackerBrandId: number;
  brandName: string;
  name: string;
  catalogKey?: string | null;
  protocol: string;
  protocolLabel: string;
  defaultPort: number;
  firmwareHint?: string | null;
  supportsEngineCutOff: boolean;
  supportsRelay: boolean;
  isActive: boolean;
}

export interface GpsCapability {
  capabilityKey: string;
  displayName: string;
  category: string;
  description?: string | null;
  sortOrder: number;
  isActive: boolean;
}

export interface GpsCommandDefinition {
  commandKey: string;
  displayName: string;
  category: string;
  description?: string | null;
  requiredCapabilityKey?: string | null;
  dangerLevel: string;
  requiresApproval: boolean;
  requiresReason: boolean;
  sortOrder: number;
  isActive: boolean;
}

export interface GpsCommandParameter {
  id: number;
  commandKey: string;
  paramKey: string;
  displayName: string;
  dataType: string;
  isRequired: boolean;
  defaultValue?: string | null;
  minValue?: number | null;
  maxValue?: number | null;
  sortOrder: number;
}

export interface GpsCommandTemplate {
  id: number;
  trackerModelId: number;
  modelName?: string | null;
  commandKey: string;
  transport: string;
  payloadTemplate: string;
  traccarType?: string | null;
  parserKey?: string | null;
  firmwareMin?: string | null;
  firmwareMax?: string | null;
  templateVersion: number;
  isActive: boolean;
}

export interface GpsTranslateRequest {
  deviceId?: number | null;
  trackerModelId?: number | null;
  commandKey: string;
  parameters?: Record<string, string>;
  firmwareVersion?: string;
  useSimulator?: boolean;
}

export interface GpsTranslateResult {
  success: boolean;
  error?: string | null;
  commandKey: string;
  transport: string;
  renderedPayload: string;
  traccarType?: string | null;
  templateId?: number | null;
  parserKey?: string | null;
  requiresApproval: boolean;
  dangerLevel: string;
}

export interface GpsSimulateResult {
  translation: GpsTranslateResult;
  transport: { success: boolean; transport: string; responseText?: string | null; error?: string | null };
  parsed?: Record<string, string> | null;
}
