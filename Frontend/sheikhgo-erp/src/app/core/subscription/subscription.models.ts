/**
 * Wire types of Subscription Management. Each union mirrors a backend enum that is sent as its
 * name (Backend/…/Features/Subscriptions/Rules/SubscriptionStatus.cs and SubscriptionDtos.cs).
 * Change one side, change the other.
 */
import type { AddOnPrice } from '../models/platform.model';

export type SubscriptionStatus =
  | 'Pending' | 'Trial' | 'Active' | 'PastDue' | 'Restricted'
  | 'Suspended' | 'Cancelled' | 'Expired' | 'Terminated';

export const SUBSCRIPTION_STATUSES: readonly SubscriptionStatus[] = [
  'Pending', 'Trial', 'Active', 'PastDue', 'Restricted', 'Suspended', 'Cancelled', 'Expired', 'Terminated'
];

export type AccessLevel = 'Full' | 'ReadOnly' | 'BillingOnly' | 'None';

export type SubscriptionBillingCycle = 'Monthly' | 'Quarterly' | 'Yearly';

export const SUBSCRIPTION_BILLING_CYCLES: readonly SubscriptionBillingCycle[] = ['Monthly', 'Quarterly', 'Yearly'];

export type ExtensionType = 'Grace' | 'Complimentary';

export type PublishApplyMode = 'NextRenewal' | 'Now' | 'NewOnly';

/** The `code` of a 402 problem+json answer. */
export type SubscriptionBlockCode =
  | 'SUBSCRIPTION_READ_ONLY' | 'SUBSCRIPTION_SUSPENDED' | 'MODULE_NOT_LICENSED'
  | 'LIMIT_REACHED' | 'DEVICE_LICENCE_SUSPENDED' | 'BILLING_SCOPE_ONLY';

export const SUBSCRIPTION_BLOCK_CODES: readonly SubscriptionBlockCode[] = [
  'SUBSCRIPTION_READ_ONLY', 'SUBSCRIPTION_SUSPENDED', 'MODULE_NOT_LICENSED',
  'LIMIT_REACHED', 'DEVICE_LICENCE_SUSPENDED', 'BILLING_SCOPE_ONLY'
];

/** Action codes the API lists per status; the page shows the first as the primary button. */
export type SubscriptionActionCode =
  | 'StartTrial' | 'Activate' | 'Suspend' | 'Reactivate' | 'Extend' | 'ChangePlan'
  | 'Cancel' | 'UndoCancel' | 'Terminate' | 'RecordPayment';

export type OverrideKind = 'AddModule' | 'RemoveModule' | 'Limit' | 'Rule';
export type OverrideStatus = 'Pending' | 'Active' | 'Expired' | 'Removed' | 'Rejected';
export type DeviceLicenceStatus = 'Active' | 'Suspended' | 'Deactivated';
export type InvoiceStatus = 'Draft' | 'Open' | 'PartiallyPaid' | 'Paid' | 'Void';
export type PlanVersionStatus = 'Draft' | 'Published' | 'Archived';
export type PricingModel = 'PerUnit' | 'Flat';
export type PreviewTone = 'neutral' | 'good' | 'warn' | 'bad';

export interface CurrencyAmount { currencyCode: string; amount: number; }

// ── S1 ────────────────────────────────────────────────────────────────────────────────────

export interface SubscriptionListRow {
  tenantId: number;
  tenantName: string;
  tenantCode?: string | null;
  planCode: string;
  planName: string;
  planVersion: number;
  billingCycle: SubscriptionBillingCycle;
  autoRenew: boolean;
  status: SubscriptionStatus;
  isManualHold: boolean;
  holdReason?: string | null;
  unitsUsed: number;
  licensedUnits: number;
  keyDateLabel: string;
  keyDate?: string | null;
  keyDateHint?: string | null;
  keyDateUrgent: boolean;
  outstanding: number;
  mrr: number;
  currencyCode: string;
  suspendsOn?: string | null;
  overLimit: boolean;
  needsAction: boolean;
  primaryAction?: string | null;
}

export interface SubscriptionKpis {
  total: number;
  pending: number;
  trial: number;
  active: number;
  pastDue: number;
  restricted: number;
  suspended: number;
  cancelled: number;
  expired: number;
  terminated: number;
  trialsEndingWithin7Days: number;
  manualHolds: number;
  expiredRetentionDaysLeft?: number | null;
  pastDueOutstanding: CurrencyAmount[];
  restrictedOutstanding: CurrencyAmount[];
  mrr: CurrencyAmount[];
  outstanding: CurrencyAmount[];
  tenantsWithOutstanding: number;
  suspendingWithin7Days: number;
  overLimit: number;
  lastLifecycleRunUtc?: string | null;
  lifecycleRunOverdue: boolean;
  /** Annual recurring revenue: the yearly value of the subscriptions counted in MRR (SG-47). */
  arr?: CurrencyAmount[];
  /** Completed payments received this calendar month, Pakistan time. */
  collectedThisMonth?: CurrencyAmount[];
  /** Completed payments received, all time. */
  collectedAllTime?: CurrencyAmount[];
}

export interface NeedsActionItem {
  kind: string;
  tenantId: number;
  tenantName: string;
  status?: SubscriptionStatus | null;
  line: string;
  actions: string[];
  referenceId?: number | null;
}

export interface SubscriptionsPage {
  kpis: SubscriptionKpis;
  needsAction: NeedsActionItem[];
  rows: SubscriptionListRow[];
}

// ── S4 ────────────────────────────────────────────────────────────────────────────────────

export interface PlanSummary {
  planVersionId?: number | null;
  planCode: string;
  planName: string;
  planVersion: number;
  pricingModel: PricingModel;
  unitPrice: number;
  licensedUnits: number;
  minUnits: number;
  billingCycle: SubscriptionBillingCycle;
  currencyCode: string;
  recurringAmount: number;
  monthlyRecurring: number;
  autoRenew: boolean;
  cancelAtPeriodEnd: boolean;
}

export interface SubscriptionDates {
  today: string;
  timeZoneId: string;
  currentPeriodStart: string;
  currentPeriodEnd: string;
  paidThrough?: string | null;
  trialEndsOn?: string | null;
  oldestUnpaidDueOn?: string | null;
  graceEndsOn?: string | null;
  readOnlyFrom?: string | null;
  suspendsOn?: string | null;
  ingestStopsOn?: string | null;
  terminationEligibleOn?: string | null;
  nextInvoiceOn?: string | null;
  nextInvoicePeriodStart?: string | null;
  nextInvoicePeriodEnd?: string | null;
  graceExtendedUntil?: string | null;
  statusSince: string;
  /** When the service paid for ends: the trial end in a trial, otherwise the end of the current period. */
  expiresOn?: string | null;
  /** First day of the next period when the subscription renews by itself; null when it will not. */
  renewsOn?: string | null;
}

/** Where a company stands with its invoices (SG-47). */
export type SubscriptionPaymentStatus = 'Paid' | 'NothingDue' | 'Due' | 'PartiallyPaid' | 'Overdue';

export interface SubscriptionBalance {
  outstanding: number;
  openInvoiceCount: number;
  currencyCode: string;
  oldestOpenInvoiceNumber?: string | null;
  oldestOpenInvoiceId?: number | null;
  lastPaymentAmount?: number | null;
  lastPaymentOn?: string | null;
  lastPaymentMethod?: string | null;
  lastPaymentReference?: string | null;
  remindersSent: number;
  lastReminderAtUtc?: string | null;
  paymentStatus?: SubscriptionPaymentStatus;
  /** Completed payments received from this company, all time, in its billing currency. */
  paidToDate?: number;
}

export interface TenantExperience {
  loginAllowed: boolean;
  login: string;
  modules: string;
  writesAllowed: boolean;
  writes: string;
  gpsIntakeOn: boolean;
  gpsData: string;
  safetyAlertsDelivered: boolean;
  safetyAlerts: string;
}

export interface UsageLimit {
  key: string;
  label: string;
  used?: number | null;
  limit?: number | null;
  planLimit?: number | null;
  source: 'Plan' | 'Override' | 'SubscriptionUnits';
  isHard: boolean;
  near: boolean;
  over: boolean;
}

export interface ActivityEntry {
  id: number;
  occurredAtUtc: string;
  category: string;
  eventType: string;
  actorType: string;
  actorName?: string | null;
  summary: string;
  reason?: string | null;
  fromStatus?: SubscriptionStatus | null;
  toStatus?: SubscriptionStatus | null;
}

export interface TimelinePoint { code: string; label: string; date: string; }

export interface PendingPlanChange {
  planVersionId: number;
  planName: string;
  planVersion: number;
  billingCycle: SubscriptionBillingCycle;
  units: number;
  effectiveOn: string;
}

export interface PendingTermination {
  requestedByUserId: number;
  requestedByName?: string | null;
  requestedAtUtc: string;
  reason?: string | null;
}

export interface TenantSubscription {
  tenantId: number;
  tenantName: string;
  tenantCode?: string | null;
  customerSinceUtc?: string | null;
  status: SubscriptionStatus;
  access: AccessLevel;
  isManualHold: boolean;
  manualHoldReason?: string | null;
  statusSentence: string;
  plan: PlanSummary;
  dates: SubscriptionDates;
  balance: SubscriptionBalance;
  experience: TenantExperience;
  usage: UsageLimit[];
  recentActivity: ActivityEntry[];
  timeline: TimelinePoint[];
  actions: string[];
  pendingChange?: PendingPlanChange | null;
  pendingTermination?: PendingTermination | null;
  deviceLicenceCount: number;
  rowVersion: string;
}

// ── S5 ────────────────────────────────────────────────────────────────────────────────────

export interface EntitlementFeature { code: string; name: string; licensed: boolean; }

export interface EntitlementModule {
  code: string;
  name: string;
  group: string;
  source: 'Plan' | 'PlanCore' | 'Always' | 'Override' | 'AddOn' | 'NotInPlan' | 'ComingSoon';
  now: 'Available' | 'ReadOnly' | 'Delivering' | 'Restricted' | 'Suspended' | 'Pending' | 'Off';
  licensed: boolean;
  inPlan: boolean;
  isAddOn: boolean;
  overrideId?: number | null;
  overrideNote?: string | null;
  features: EntitlementFeature[];
}

export interface SubscriptionOverride {
  id: number;
  kind: OverrideKind;
  key: string;
  label: string;
  value?: number | null;
  planValue?: number | null;
  startsOn: string;
  expiresOn?: string | null;
  status: OverrideStatus;
  reason: string;
  requestedByUserId?: number | null;
  requestedByName?: string | null;
  requestedAtUtc: string;
  approvedByName?: string | null;
  approvedAtUtc?: string | null;
}

export interface EntitlementsPage {
  status: SubscriptionStatus;
  planName: string;
  planVersion: number;
  modules: EntitlementModule[];
  limits: UsageLimit[];
  overrides: SubscriptionOverride[];
  rowVersion: string;
  /** Modules the company pays for next to its plan. */
  paidModules?: PaidModule[];
  /** Modules its plan has a price for, that it does not have. */
  paidModuleOffers?: PaidModuleOffer[];
}

/** A module paid for next to the plan. `periodAmount` is for one billing cycle. */
export interface PaidModule {
  moduleCode: string;
  name: string;
  periodAmount: number;
  billingCycle: SubscriptionBillingCycle;
  currencyCode: string;
  startsOn: string;
  /** The last day, once it has been ended. */
  endsOn?: string | null;
}

export interface PaidModuleOffer {
  moduleCode: string;
  name: string;
  periodAmount: number;
  billingCycle: SubscriptionBillingCycle;
  currencyCode: string;
  priceIsPlaceholder: boolean;
}

// ── S6 ────────────────────────────────────────────────────────────────────────────────────

export interface DeviceLicence {
  id: number;
  gpsDeviceId: number;
  imeiMasked: string;
  model?: string | null;
  vehiclePlate?: string | null;
  status: DeviceLicenceStatus;
  reason?: string | null;
  note?: string | null;
  activatedOn: string;
  resumeOn?: string | null;
  stopBilling: boolean;
  validTo: 'FollowsSubscription' | 'None' | 'Released';
  validToDate?: string | null;
  lastDataAtUtc?: string | null;
  traccar: 'Enabled' | 'Disabled' | 'Removed' | 'NotLinked';
}

export interface DeviceLicencesPage {
  active: number;
  suspended: number;
  deactivated: number;
  licensedUnits: number;
  available: number;
  offlineOver24h: number;
  rows: DeviceLicence[];
}

// ── S7 ────────────────────────────────────────────────────────────────────────────────────

export interface InvoiceLine { description: string; quantity: number; unitPrice: number; amount: number; }

export interface SubscriptionInvoice {
  id: number;
  number: string;
  legacyNumber?: string | null;
  kind: 'Invoice' | 'CreditNote';
  source: string;
  planName?: string | null;
  periodStart?: string | null;
  periodEnd?: string | null;
  total: number;
  paid: number;
  balance: number;
  currencyCode: string;
  issuedOn: string;
  dueOn: string;
  status: InvoiceStatus;
  isOverdue: boolean;
  overdueDays: number;
  lines: InvoiceLine[];
  notes?: string | null;
  emailSentAtUtc?: string | null;
  actions: string[];
}

export interface SubscriptionPayment {
  id: number;
  receivedOn: string;
  amount: number;
  currencyCode: string;
  method?: string | null;
  reference?: string | null;
  invoiceId?: number | null;
  invoiceNumber?: string | null;
  proofFileName?: string | null;
  hasProof: boolean;
  recordedByName?: string | null;
  /** Payment.Status of the backend: Pending | Completed | Failed | Refunded. */
  status: 'Pending' | 'Completed' | 'Failed' | 'Refunded';
}

export interface BillingPage {
  invoices: SubscriptionInvoice[];
  payments: SubscriptionPayment[];
  reconciliation: string[];
  outstanding: number;
  currencyCode: string;
}

// ── S8 ────────────────────────────────────────────────────────────────────────────────────

export interface PreviewLine { label: string; before?: string | null; after: string; tone: PreviewTone; strong: boolean; }

export interface ConsequencePreview { title: string; lines: PreviewLine[]; notes: string[]; }

export interface SubscriptionActionResult {
  status: SubscriptionStatus;
  rowVersion: string;
  message: string;
  preview?: ConsequencePreview | null;
  invoiceNumbers?: string[] | null;
}

/** Body of every lifecycle action; only the fields an action uses are sent. */
export interface SubscriptionActionBody {
  reason?: string;
  rowVersion?: string;
  trialDays?: number;
  effectiveOn?: string;
  keepIngestDays?: number;
  confirmCode?: string;
  extensionType?: ExtensionType;
  until?: string;
  planVersionId?: number;
  billingCycle?: SubscriptionBillingCycle;
  units?: number;
  immediately?: boolean;
  autoRenew?: boolean;
  moduleCode?: string;
}

// ── S2 / S3 ───────────────────────────────────────────────────────────────────────────────

export interface PlanLimit { key: string; label: string; value?: number | null; isHard: boolean; note?: string | null; }

export interface PlanVersion {
  id: number;
  planCode: string;
  planName: string;
  planDescription?: string | null;
  version: number;
  status: PlanVersionStatus;
  pricingModel: PricingModel;
  currencyCode: string;
  unitPriceMonthly: number;
  /** Exact price of a whole year per vehicle, or per company on a flat plan (SG-47). Null = monthly × 12 less the yearly discount. */
  priceYearly?: number | null;
  /** What one year costs per unit, whichever way it is priced (sent by the API). */
  yearlyUnitPrice?: number;
  quarterlyDiscountPct: number;
  yearlyDiscountPct: number;
  offerMonthly: boolean;
  offerQuarterly: boolean;
  offerYearly: boolean;
  minUnits: number;
  setupFee: number;
  trialDays: number;
  invoiceLeadDays: number;
  paymentTermsDays: number;
  graceDays: number;
  restrictDays: number;
  suspendedIngestDays: number;
  retentionDays: number;
  reminderDays: number[];
  planGroup: string;
  allowSelfUpgrade: boolean;
  allowSelfDowngrade: boolean;
  changeNotes?: string | null;
  modules: string[];
  addOnModules: string[];
  /** Prices of the add-on modules, per company. An add-on without one is not sold; staff can only grant it. */
  addOnPrices?: AddOnPrice[];
  /** The plan's price is a dummy one, not agreed yet. */
  priceIsPlaceholder?: boolean;
  limits: PlanLimit[];
  tenantCount: number;
  publishedAtUtc?: string | null;
  updatedAtUtc?: string | null;
  updatedByName?: string | null;
}

/** What `PUT /platform/plans/versions/{id}` accepts: the editable part of a draft. */
export type PlanVersionDraft = Pick<PlanVersion,
  'pricingModel' | 'currencyCode' | 'unitPriceMonthly' | 'priceYearly' | 'quarterlyDiscountPct' | 'yearlyDiscountPct'
  | 'offerMonthly' | 'offerQuarterly' | 'offerYearly' | 'minUnits' | 'setupFee' | 'trialDays'
  | 'invoiceLeadDays' | 'paymentTermsDays' | 'graceDays' | 'restrictDays' | 'suspendedIngestDays'
  | 'retentionDays' | 'reminderDays' | 'planGroup' | 'allowSelfUpgrade' | 'allowSelfDowngrade'
  | 'changeNotes' | 'modules' | 'addOnModules' | 'addOnPrices' | 'priceIsPlaceholder' | 'limits'> & {
  planName?: string | null;
  planDescription?: string | null;
  // MULTI_VERTICAL_BACKEND_PENDING(B.4): wire-only; the server ignores these until the
  // entitlement wiring lands. Kept on the DTO so the ERP stops carrying them in an `any` cast.
  verticalCode?: string | null;
  includedVerticals?: readonly string[] | null;
};

export const BILLING_CURRENCIES: readonly { code: string; name: string }[] = [
  { code: 'PKR', name: 'Pakistani Rupee' },
  { code: 'USD', name: 'US Dollar' },
  { code: 'AED', name: 'UAE Dirham' },
  { code: 'SAR', name: 'Saudi Riyal' },
  { code: 'GBP', name: 'British Pound' },
  { code: 'EUR', name: 'Euro' },
  { code: 'QAR', name: 'Qatari Riyal' },
  { code: 'OMR', name: 'Omani Rial' },
  { code: 'KWD', name: 'Kuwaiti Dinar' },
  { code: 'BHD', name: 'Bahraini Dinar' }
];

export const PLAN_GROUPS: readonly { code: string; label: string }[] = [
  { code: 'Standard', label: 'Standard' },
  { code: 'Rental', label: 'Vehicle Rental' },
  { code: 'Fleet', label: 'Fleet & GPS' },
  { code: 'Travel', label: 'Travel & Dispatch' },
  { code: 'Enterprise', label: 'Enterprise' }
];

export interface PlanCard {
  planCode: string;
  planName: string;
  description?: string | null;
  isArchived: boolean;
  current?: PlanVersion | null;
  draftVersionId?: number | null;
  draftVersion?: number | null;
  versionCount: number;
  tenantCount: number;
  olderVersions: PlanVersion[];
}

export interface PlanMatrixCell { planCode: string; state: 'Included' | 'AddOn' | 'None'; }
export interface PlanMatrixRow { code: string; name: string; group: string; cells: PlanMatrixCell[]; }
export interface PlanModuleOption { code: string; name: string; group: string; }

export interface PlanCatalog {
  plans: PlanCard[];
  matrix: PlanMatrixRow[];
  moduleOptions: PlanModuleOption[];
  publishedCount: number;
  archivedCount: number;
}

export interface PublishPreview {
  draftVersion: number;
  publishedVersion?: number | null;
  changes: string[];
  tenantsOnPublished: number;
  tenantNames: string[];
}

export interface PlanVersionEditor {
  version: PlanVersion;
  publish: PublishPreview;
  moduleOptions: PlanModuleOption[];
  allVersions: number[];
}

// ── Tenant side ───────────────────────────────────────────────────────────────────────────

export interface LimitUsage { used?: number | null; limit?: number | null; }

export interface MyBanner {
  level: 'info' | 'warning' | 'danger' | string;
  code: string;
  message: string;
  actionLabel: string;
  actionRoute: string;
  dismissible: boolean;
  suspendsOn?: string | null;
}

/** `GET /api/me/entitlements`: the only thing the client checks. */
export interface MyEntitlements {
  tenantId: number;
  status: SubscriptionStatus;
  accessLevel: AccessLevel;
  readOnly: boolean;
  modules: string[];
  limits: Record<string, LimitUsage>;
  banner?: MyBanner | null;
  isPlatformStaff: boolean;
  isBillingUser: boolean;
  planName: string;
  suspendsOn?: string | null;
  version: string;
}

export interface MySubscription {
  tenantName: string;
  status: SubscriptionStatus;
  accessLevel: AccessLevel;
  planName: string;
  licensedUnits: number;
  billingCycle: SubscriptionBillingCycle;
  recurringAmount: number;
  currencyCode: string;
  autoRenew: boolean;
  cancelAtPeriodEnd: boolean;
  currentPeriodEnd: string;
  renewsOn?: string | null;
  trialEndsOn?: string | null;
  outstanding: number;
  openInvoiceNumber?: string | null;
  openInvoiceId?: number | null;
  openInvoiceDueOn?: string | null;
  suspendsOn?: string | null;
  dataKeptUntil?: string | null;
  billingEmail?: string | null;
  usage: UsageLimit[];
  invoices: SubscriptionInvoice[];
  canManage: boolean;
  hasOpenChangeRequest: boolean;
}

export interface InvoiceDocument {
  invoice: SubscriptionInvoice;
  tenantName: string;
  tenantCode?: string | null;
  billingEmail?: string | null;
  payments: SubscriptionPayment[];
  /** Billing party from TenantBilling. */
  legalName?: string | null;
  companyTRN?: string | null;
  billingAddress?: string | null;
  billingContactName?: string | null;
}

export interface MigrationReviewRow {
  tenantId: number;
  tenantName?: string | null;
  oldStatus?: string | null;
  oldTenantIsActive?: boolean | null;
  oldMonthlyAmount?: number | null;
  oldCurrencyCode?: string | null;
  newStatus: SubscriptionStatus;
  planCode?: string | null;
  planVersion?: number | null;
  billingCycle?: string | null;
  unitPrice?: number | null;
  licensedUnits?: number | null;
  recurringAmount?: number | null;
  currencyCode?: string | null;
  oldestUnpaidDueOn?: string | null;
  suspendsOn?: string | null;
  reason?: string | null;
  migratedAtUtc: string;
}

export interface LifecycleRunStats {
  evaluated: number;
  changed: number;
  invoicesIssued: number;
  noticesSent: number;
}

/** Permission codes of the design's matrix (page 9). */
export const SUBSCRIPTION_PERMISSIONS = {
  view: 'Platform.Subscriptions.View',
  extend: 'Platform.Subscriptions.Extend',
  extendLong: 'Platform.Subscriptions.ExtendLong',
  changePlan: 'Platform.Subscriptions.ChangePlan',
  override: 'Platform.Subscriptions.Override',
  suspend: 'Platform.Subscriptions.Suspend',
  terminate: 'Platform.Subscriptions.Terminate',
  plansManage: 'Platform.Plans.Manage',
  recordPayment: 'Platform.Billing.RecordPayment',
  deviceLicence: 'Platform.Devices.Licence',
  tenantBillingView: 'Tenant.Billing.View',
  tenantBillingManage: 'Tenant.Billing.Manage'
} as const;
