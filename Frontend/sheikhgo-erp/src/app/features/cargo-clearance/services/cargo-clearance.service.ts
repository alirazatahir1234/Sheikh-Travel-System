import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { AppConfigService } from '../../../core/services/app-config.service';
import {
  CargoDashboardSummary,
  CargoFollowUpTask,
  CargoImporter,
  CargoShipmentDetail,
  CargoShipmentListItem,
  CargoShipmentStatus,
  CargoTaskPriority,
  CargoTaskStatus,
  CreateCargoImporterRequest,
  CreateCargoShipmentRequest,
  CargoDelivery,
  CargoInvoice,
  CargoShipmentProfitability,
  CargoNotificationRule,
  CargoOutstandingImporter,
  CargoPswAuthorization,
  CargoRevenueSummary,
  CargoShipmentReportRow,
  CargoDemurrageRecord,
  CargoBranchPerformance,
  CargoCompanyDefaults,
  CargoChargeCategory,
  CargoExchangeRate,
  CargoPartner,
  CargoPortalTracking,
  CargoVendorBill,
  CargoWarehouseReceipt,
  CustomsChannel,
  CustomsDeclarationDetail,
} from '../models/cargo-clearance.models';

@Injectable({ providedIn: 'root' })
export class CargoClearanceService {
  private readonly http = inject(HttpClient);
  private readonly appConfig = inject(AppConfigService);

  private get baseUrl(): string {
    return `${this.appConfig.apiUrl}/cargo-clearance`;
  }

  getCompanyDefaults(): Observable<CargoCompanyDefaults> {
    return this.http.get<CargoCompanyDefaults>(`${this.baseUrl}/company-defaults`);
  }

  getDashboardSummary(): Observable<CargoDashboardSummary> {
    return this.http.get<CargoDashboardSummary>(`${this.baseUrl}/dashboard/summary`);
  }

  getImporters(search?: string, isActive?: boolean): Observable<CargoImporter[]> {
    let params = new HttpParams();
    if (search) params = params.set('search', search);
    if (isActive !== undefined) params = params.set('isActive', String(isActive));
    return this.http.get<CargoImporter[]>(`${this.baseUrl}/importers`, { params });
  }

  createImporter(body: CreateCargoImporterRequest): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/importers`, body);
  }

  updateImporter(id: number, body: Omit<CreateCargoImporterRequest, 'importerCode'> & { isActive: boolean }): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/importers/${id}`, { id, ...body });
  }

  deleteImporter(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/importers/${id}`);
  }

  getShipments(filters?: {
    status?: string;
    transportMode?: string;
    importerId?: number;
    search?: string;
  }): Observable<CargoShipmentListItem[]> {
    let params = new HttpParams();
    if (filters?.status) params = params.set('status', filters.status);
    if (filters?.transportMode) params = params.set('transportMode', filters.transportMode);
    if (filters?.importerId) params = params.set('importerId', String(filters.importerId));
    if (filters?.search) params = params.set('search', filters.search);
    return this.http.get<CargoShipmentListItem[]>(`${this.baseUrl}/shipments`, { params });
  }

  getShipmentById(id: number): Observable<CargoShipmentDetail> {
    return this.http.get<CargoShipmentDetail>(`${this.baseUrl}/shipments/${id}`);
  }

  createShipment(body: CreateCargoShipmentRequest): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/shipments`, body);
  }

  addTrackingEvent(
    shipmentId: number,
    body: { newStatus: CargoShipmentStatus; remarks?: string; location?: string; source?: string }
  ): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/shipments/${shipmentId}/tracking`, {
      source: 'Web',
      ...body,
    });
  }

  getFollowUpTasks(shipmentId?: number, status?: string): Observable<CargoFollowUpTask[]> {
    let params = new HttpParams();
    if (shipmentId) params = params.set('shipmentId', String(shipmentId));
    if (status) params = params.set('status', status);
    return this.http.get<CargoFollowUpTask[]>(`${this.baseUrl}/follow-ups`, { params });
  }

  createFollowUpTask(body: {
    shipmentId: number;
    taskTitle: string;
    targetParty: string;
    priority: CargoTaskPriority;
    dueDate?: string;
    remarks?: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/follow-ups`, body);
  }

  updateFollowUpStatus(taskId: number, status: CargoTaskStatus, remarks?: string): Observable<void> {
    return this.http.patch<void>(`${this.baseUrl}/follow-ups/${taskId}/status`, { status, remarks });
  }

  // Phase 2: Customs, Duty & Tax, Release, and Documents
  getCustomsByShipment(shipmentId: number): Observable<CustomsDeclarationDetail[]> {
    return this.http.get<CustomsDeclarationDetail[]>(`${this.baseUrl}/shipments/${shipmentId}/customs`);
  }

  createDeclaration(body: {
    shipmentId: number;
    declarationType: string;
    gdNumber: string;
    gdDate: string;
    customsStation: string;
    customsChannel: CustomsChannel;
    pswReference?: string;
    remarks?: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/customs/declarations`, body);
  }

  addAssessment(body: {
    declarationId: number;
    assessmentReference?: string;
    assessmentDate: string;
    currencyCode: string;
    isEstimated: boolean;
    lines: { taxType: string; ratePercent: number; taxableBase: number; amount: number; currencyCode: string }[];
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/customs/assessments`, body);
  }

  recordCustomsPayment(body: {
    assessmentId: number;
    amount: number;
    currencyCode: string;
    exchangeRate: number;
    paymentDate: string;
    paymentMethod: string;
    paymentReference?: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/customs/payments`, body);
  }

  recordRelease(body: {
    declarationId: number;
    releaseReference: string;
    gatePassNo?: string;
    releaseDate: string;
    remarks?: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/customs/releases`, body);
  }

  verifyDocument(documentId: number, status: 'Verified' | 'Rejected', rejectionRemarks?: string): Observable<void> {
    return this.http.patch<void>(`${this.baseUrl}/documents/${documentId}/verify`, { status, rejectionRemarks });
  }

  // Phase 3: Billing, Profitability & Delivery
  getInvoicesByShipment(shipmentId: number): Observable<CargoInvoice[]> {
    return this.http.get<CargoInvoice[]>(`${this.baseUrl}/shipments/${shipmentId}/invoices`);
  }

  getProfitability(shipmentId: number): Observable<CargoShipmentProfitability> {
    return this.http.get<CargoShipmentProfitability>(`${this.baseUrl}/shipments/${shipmentId}/profitability`);
  }

  recordCustomerPayment(body: {
    invoiceId: number;
    amount: number;
    currencyCode: string;
    exchangeRate: number;
    paymentDate: string;
    paymentMethod: string;
    referenceNo?: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/payments`, body);
  }

  getDeliveriesByShipment(shipmentId: number): Observable<CargoDelivery[]> {
    return this.http.get<CargoDelivery[]>(`${this.baseUrl}/shipments/${shipmentId}/deliveries`);
  }

  scheduleDelivery(body: {
    shipmentId: number;
    deliveryAddress: string;
    city?: string;
    vehicleNo?: string;
    driverName?: string;
    driverPhone?: string;
    scheduledDate?: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/deliveries`, body);
  }

  completeDelivery(deliveryId: number, body: { receivedBy: string; remarks?: string }): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/deliveries/${deliveryId}/complete`, body);
  }

  // Phase 5: Reports, PSW Authorizations & Notification Rules
  getShipmentRegisterReport(fromDate?: string, toDate?: string): Observable<CargoShipmentReportRow[]> {
    let params = new HttpParams();
    if (fromDate) params = params.set('fromDate', fromDate);
    if (toDate) params = params.set('toDate', toDate);
    return this.http.get<CargoShipmentReportRow[]>(`${this.baseUrl}/reports/shipment-register`, { params });
  }

  getOutstandingReport(): Observable<CargoOutstandingImporter[]> {
    return this.http.get<CargoOutstandingImporter[]>(`${this.baseUrl}/reports/outstanding`);
  }

  getRevenueSummaryReport(fromDate?: string, toDate?: string): Observable<CargoRevenueSummary> {
    let params = new HttpParams();
    if (fromDate) params = params.set('fromDate', fromDate);
    if (toDate) params = params.set('toDate', toDate);
    return this.http.get<CargoRevenueSummary>(`${this.baseUrl}/reports/revenue-summary`, { params });
  }

  getPswAuthorizations(importerId?: number): Observable<CargoPswAuthorization[]> {
    let params = new HttpParams();
    if (importerId) params = params.set('importerId', String(importerId));
    return this.http.get<CargoPswAuthorization[]>(`${this.baseUrl}/psw-authorizations`, { params });
  }

  getNotificationRules(): Observable<CargoNotificationRule[]> {
    return this.http.get<CargoNotificationRule[]>(`${this.baseUrl}/notification-rules`);
  }

  // Phase 6: Partners, Vendor Bills & Demurrage
  getPartners(partnerType?: string): Observable<CargoPartner[]> {
    let params = new HttpParams();
    if (partnerType) params = params.set('partnerType', partnerType);
    return this.http.get<CargoPartner[]>(`${this.baseUrl}/partners`, { params });
  }

  createPartner(body: {
    partnerCode: string;
    name: string;
    partnerType: string;
    city?: string;
    country: string;
    currencyCode: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/partners`, body);
  }

  getVendorBills(partnerId?: number, status?: string): Observable<CargoVendorBill[]> {
    let params = new HttpParams();
    if (partnerId) params = params.set('partnerId', String(partnerId));
    if (status) params = params.set('status', status);
    return this.http.get<CargoVendorBill[]>(`${this.baseUrl}/vendor-bills`, { params });
  }

  getDemurrageRecords(status?: string): Observable<CargoDemurrageRecord[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    return this.http.get<CargoDemurrageRecord[]>(`${this.baseUrl}/demurrage`, { params });
  }

  createDemurrageRecord(body: {
    shipmentId: number;
    portOrAirport: string;
    freeDays: number;
    arrivedAt: string;
    dailyRate: number;
    currencyCode: string;
    remarks?: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/demurrage`, body);
  }

  // Phase 7: Warehouse & Self-Service Tracking
  getWarehouseReceipts(shipmentId?: number): Observable<CargoWarehouseReceipt[]> {
    let params = new HttpParams();
    if (shipmentId) params = params.set('shipmentId', String(shipmentId));
    return this.http.get<CargoWarehouseReceipt[]>(`${this.baseUrl}/warehouse`, { params });
  }

  createWarehouseReceipt(body: {
    shipmentId: number;
    warehouseName: string;
    storageLocation?: string;
    receivedPackages: number;
    damagedPackages: number;
    shortPackages: number;
    conditionNotes?: string;
  }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/warehouse`, body);
  }

  handoverWarehouseReceipt(receiptId: number, handedOverTo: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/warehouse/${receiptId}/handover`, { receiptId, handedOverTo });
  }

  trackByShipmentNo(shipmentNo: string): Observable<CargoPortalTracking> {
    return this.http.get<CargoPortalTracking>(`${this.baseUrl}/portal/track/${encodeURIComponent(shipmentNo)}`);
  }

  // Phase 8: Configuration & Branch Performance
  getExchangeRates(): Observable<CargoExchangeRate[]> {
    return this.http.get<CargoExchangeRate[]>(`${this.baseUrl}/settings/exchange-rates`);
  }

  createExchangeRate(body: { fromCurrency: string; toCurrency: string; rate: number; effectiveDate: string }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/settings/exchange-rates`, body);
  }

  getChargeCategories(): Observable<CargoChargeCategory[]> {
    return this.http.get<CargoChargeCategory[]>(`${this.baseUrl}/settings/charge-categories`);
  }

  createChargeCategory(body: { categoryCode: string; categoryName: string; isPassThrough: boolean; defaultCurrencyCode: string }): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/settings/charge-categories`, body);
  }

  getBranchPerformance(): Observable<CargoBranchPerformance[]> {
    return this.http.get<CargoBranchPerformance[]>(`${this.baseUrl}/reports/branch-performance`);
  }
}
