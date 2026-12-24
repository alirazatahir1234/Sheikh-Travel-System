export type CargoTransportMode = 'Air' | 'Sea' | 'Road';

export type CargoShipmentStatus =
  | 'Draft'
  | 'BookingConfirmed'
  | 'DocumentsPending'
  | 'DocumentsVerified'
  | 'InTransit'
  | 'Arrived'
  | 'UnderAssessment'
  | 'DutyPending'
  | 'Examination'
  | 'CustomsApproved'
  | 'CargoReleased'
  | 'DeliveryPending'
  | 'OutForDelivery'
  | 'Delivered'
  | 'OnHold'
  | 'Cancelled';

export type CargoTaskPriority = 'Low' | 'Medium' | 'High' | 'Urgent';
export type CargoTaskStatus = 'Open' | 'InProgress' | 'Completed' | 'Cancelled';

/** The plan module the Cargo API requires (TenantModuleCatalog.CargoClearanceModuleCode). */
export const CARGO_MODULE_CODE = 'CARGO_CLEARANCE';

export const CARGO_PERMISSIONS = {
  view: 'Cargo.View',
  manage: 'Cargo.Manage',
  documentsManage: 'Cargo.Documents.Manage',
  customsManage: 'Cargo.Customs.Manage',
  financeView: 'Cargo.Finance.View',
  financeManage: 'Cargo.Finance.Manage',
  piiView: 'Cargo.Pii.View',
} as const;

export interface CargoDashboardSummary {
  totalShipments: number;
  pendingClearance: number;
  releasedCargo: number;
  inTransitCount: number;
  openFollowUpTasks: number;
  activeImporters: number;
  windowLabel: string;
}

export interface CargoImporter {
  id: number;
  importerCode: string;
  companyName: string;
  contactPerson?: string | null;
  ntn?: string | null;
  strn?: string | null;
  maskedCnic?: string | null;
  email?: string | null;
  mobile?: string | null;
  whatsApp?: string | null;
  address?: string | null;
  city?: string | null;
  country: string;
  customerType: 'Individual' | 'Company';
  creditLimit: number | null;
  currencyCode: string;
  paymentTermsDays: number;
  isActive: boolean;
  createdAt: string;
}

export interface CreateCargoImporterRequest {
  importerCode: string;
  companyName: string;
  contactPerson?: string | null;
  ntn?: string | null;
  strn?: string | null;
  cnic?: string | null;
  email?: string | null;
  mobile?: string | null;
  whatsApp?: string | null;
  address?: string | null;
  city?: string | null;
  country: string;
  customerType: 'Individual' | 'Company';
  creditLimit: number;
  currencyCode: string;
  paymentTermsDays: number;
}

export interface CargoShipmentListItem {
  id: number;
  shipmentNo: string;
  importerId: number;
  importerName: string;
  transportMode: CargoTransportMode;
  originCity?: string | null;
  originCountry?: string | null;
  destinationCity: string;
  awbNumber?: string | null;
  blNumber?: string | null;
  roadConsignmentNo?: string | null;
  packageCount: number;
  grossWeight?: number | null;
  bookingDate: string;
  estimatedArrival?: string | null;
  status: CargoShipmentStatus;
  currencyCode: string;
  createdAt: string;
}

export interface CargoPackage {
  id: number;
  packageType: string;
  quantity: number;
  weightKg?: number | null;
  volumeCbm?: number | null;
  marksAndNumbers?: string | null;
  description?: string | null;
}

export interface CargoTrackingEvent {
  id: number;
  previousStatus?: string | null;
  newStatus: CargoShipmentStatus;
  remarks?: string | null;
  location?: string | null;
  source: string;
  eventDate: string;
  updatedBy?: number | null;
}

export interface CargoDocument {
  id: number;
  documentType: string;
  fileName: string;
  mimeType?: string | null;
  sizeBytes: number;
  verificationStatus: string;
  rejectionRemarks?: string | null;
  expiryDate?: string | null;
  createdAt: string;
}

export interface CargoFollowUpTask {
  id: number;
  shipmentId: number;
  shipmentNo?: string | null;
  taskTitle: string;
  targetParty: string;
  assignedToUserId?: number | null;
  priority: CargoTaskPriority;
  dueDate?: string | null;
  status: CargoTaskStatus;
  remarks?: string | null;
  createdAt: string;
}

export interface CargoShipmentDetail {
  summary: CargoShipmentListItem;
  cargoDescription?: string | null;
  freightPartnerName?: string | null;
  netWeight?: number | null;
  volumeCbm?: number | null;
  actualArrival?: string | null;
  branchId?: number | null;
  assignedAgentUserId?: number | null;
  notes?: string | null;
  packages: CargoPackage[];
  trackingHistory: CargoTrackingEvent[];
  documents: CargoDocument[];
  followUpTasks: CargoFollowUpTask[];
}

export interface CreateCargoShipmentRequest {
  importerId: number;
  branchId?: number | null;
  transportMode: CargoTransportMode;
  cargoDescription?: string | null;
  originCountry?: string | null;
  originCity?: string | null;
  destinationCity: string;
  awbNumber?: string | null;
  blNumber?: string | null;
  roadConsignmentNo?: string | null;
  freightPartnerName?: string | null;
  grossWeight?: number | null;
  netWeight?: number | null;
  volumeCbm?: number | null;
  packageCount: number;
  bookingDate: string;
  estimatedArrival?: string | null;
  currencyCode: string;
  notes?: string | null;
}

export type CustomsChannel = 'Green' | 'Yellow' | 'Red';
export type CustomsPaymentStatus = 'Pending' | 'Completed' | 'Failed' | 'Refunded';

export interface CustomsAssessmentLine {
  id: number;
  taxType: string;
  ratePercent: number;
  taxableBase: number;
  amount: number;
  currencyCode: string;
}

export interface CustomsPayment {
  id: number;
  assessmentId: number;
  amount: number;
  currencyCode: string;
  exchangeRate: number;
  paymentDate: string;
  paymentMethod: string;
  paymentReference?: string | null;
  status: CustomsPaymentStatus;
}

export interface CustomsAssessment {
  id: number;
  declarationId: number;
  assessmentReference?: string | null;
  assessmentDate: string;
  totalAssessedAmount: number;
  currencyCode: string;
  isEstimated: boolean;
  status: string;
  notes?: string | null;
  lines: CustomsAssessmentLine[];
  payments: CustomsPayment[];
}

export interface CustomsRelease {
  id: number;
  declarationId: number;
  shipmentId: number;
  releaseReference: string;
  gatePassNo?: string | null;
  releaseDate: string;
  remarks?: string | null;
}

export interface CustomsDeclarationDetail {
  id: number;
  shipmentId: number;
  declarationType: string;
  gdNumber: string;
  gdDate: string;
  customsStation: string;
  collectorate?: string | null;
  customsChannel: CustomsChannel;
  pswReference?: string | null;
  status: string;
  remarks?: string | null;
  assessments: CustomsAssessment[];
  release?: CustomsRelease | null;
}

export interface CargoInvoiceLine {
  id: number;
  lineType: string;
  description: string;
  quantity: number;
  unitPrice: number;
  amount: number;
  currencyCode: string;
  isPassThrough: boolean;
}

export interface CargoCustomerPayment {
  id: number;
  invoiceId: number;
  amount: number;
  currencyCode: string;
  exchangeRate: number;
  paymentDate: string;
  paymentMethod: string;
  referenceNo?: string | null;
  status: string;
}

export interface CargoInvoice {
  id: number;
  invoiceNo: string;
  shipmentId: number;
  importerId: number;
  invoiceType: string;
  invoiceDate: string;
  dueDate?: string | null;
  currencyCode: string;
  exchangeRate: number;
  subTotal: number;
  taxAmount: number;
  discountAmount: number;
  totalAmount: number;
  paidAmount: number;
  balanceAmount: number;
  status: string;
  notes?: string | null;
  lines: CargoInvoiceLine[];
  payments: CargoCustomerPayment[];
}

export interface CargoShipmentCharge {
  id: number;
  shipmentId: number;
  partnerId?: number | null;
  chargeCategory: string;
  description: string;
  costAmount: number;
  billableAmount: number;
  currencyCode: string;
  exchangeRate: number;
  isPassThrough: boolean;
}

export interface CargoShipmentProfitability {
  shipmentId: number;
  currencyCode: string;
  totalPassThroughCost: number;
  totalOperatingCost: number;
  totalServiceRevenue: number;
  grossProfit: number;
  charges: CargoShipmentCharge[];
}

export interface CargoDelivery {
  id: number;
  shipmentId: number;
  deliveryAddress: string;
  city?: string | null;
  vehicleNo?: string | null;
  driverName?: string | null;
  driverPhone?: string | null;
  scheduledDate?: string | null;
  dispatchedAt?: string | null;
  deliveredAt?: string | null;
  receivedBy?: string | null;
  status: string;
  remarks?: string | null;
}

export interface CargoShipmentReportRow {
  shipmentId: number;
  shipmentNo: string;
  importerName: string;
  transportMode: string;
  destinationCity: string;
  bookingDate: string;
  status: string;
  currencyCode: string;
  totalInvoiced: number;
  totalPaid: number;
  balanceAmount: number;
}

export interface CargoOutstandingImporter {
  importerId: number;
  importerCode: string;
  companyName: string;
  openInvoices: number;
  currencyCode: string;
  totalBilled: number;
  totalPaid: number;
  outstandingBalance: number;
}

export interface CargoRevenueSummary {
  windowLabel: string;
  currencyCode: string;
  totalShipments: number;
  totalServiceRevenue: number;
  totalOperatingCost: number;
  totalPassThroughDuty: number;
  grossProfit: number;
}

export interface CargoPswAuthorization {
  id: number;
  importerId: number;
  importerName: string;
  pswTraderId: string;
  clearingAgentNtn?: string | null;
  authorizationRef: string;
  validFrom: string;
  validTo?: string | null;
  status: string;
  notes?: string | null;
}

export interface CargoNotificationRule {
  id: number;
  eventCode: string;
  channel: string;
  recipientRole: string;
  isEnabled: boolean;
  templateText?: string | null;
}

/** The company's own country and currency; null when the company has not set it. */
export interface CargoCompanyDefaults {
  country: string | null;
  currencyCode: string | null;
}

export interface CargoPartner {
  id: number;
  partnerCode: string;
  name: string;
  partnerType: string;
  contactPerson?: string | null;
  phone?: string | null;
  email?: string | null;
  city?: string | null;
  country: string;
  currencyCode: string;
  isActive: boolean;
}

export interface CargoVendorBill {
  id: number;
  partnerId: number;
  partnerName: string;
  shipmentId?: number | null;
  shipmentNo?: string | null;
  billNumber: string;
  billDate: string;
  dueDate?: string | null;
  currencyCode: string;
  exchangeRate: number;
  totalAmount: number;
  paidAmount: number;
  balanceAmount: number;
  status: string;
  notes?: string | null;
}

export interface CargoDemurrageRecord {
  id: number;
  shipmentId: number;
  shipmentNo: string;
  portOrAirport: string;
  freeDays: number;
  arrivedAt: string;
  freeDaysExpiry: string;
  dailyRate: number;
  currencyCode: string;
  accruedAmount: number;
  status: string;
  remarks?: string | null;
}

export interface CargoWarehouseReceipt {
  id: number;
  shipmentId: number;
  shipmentNo: string;
  warehouseName: string;
  storageLocation?: string | null;
  receivedPackages: number;
  damagedPackages: number;
  shortPackages: number;
  conditionNotes?: string | null;
  handedOverTo?: string | null;
  handedOverAt?: string | null;
  status: string;
  receivedAt: string;
}

export interface CargoPortalTracking {
  shipmentNo: string;
  importerName: string;
  transportMode: string;
  originCity?: string | null;
  destinationCity: string;
  status: string;
  estimatedArrival?: string | null;
  packageCount: number;
  grossWeight?: number | null;
  timeline: CargoTrackingEvent[];
}

export interface CargoExchangeRate {
  id: number;
  fromCurrency: string;
  toCurrency: string;
  rate: number;
  effectiveDate: string;
  isActive: boolean;
}

export interface CargoChargeCategory {
  id: number;
  categoryCode: string;
  categoryName: string;
  isPassThrough: boolean;
  defaultCurrencyCode: string;
  isActive: boolean;
}

export interface CargoBranchPerformance {
  destinationCity: string;
  totalShipments: number;
  releasedOrDelivered: number;
  currencyCode: string;
  totalInvoiced: number;
}
