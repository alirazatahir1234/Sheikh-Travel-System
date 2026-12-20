import { relabelCurrency } from '../../../core/utils/currency-label';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, Pipe, PipeTransform, inject, signal } from '@angular/core';
import { Observable, catchError, map, of, shareReplay, tap, throwError } from 'rxjs';
import { environment } from '../../../../environments/environment';
import {
  CreateMaintenanceRequestPayload, CreateWorkOrderPayload, MaintenanceRequest, MaintenanceSchedulableVehicle,
  MaintenanceScheduleListItem, Part, ServiceType, TechnicianListItem, WorkOrderDetail, WorkOrderListItem, Workshop,
} from '../../../core/models/maintenance.model';
import { PagedResult } from '../../../core/models/common.model';
import { AuthService } from '../../../core/services/auth.service';
import { MaintenanceService } from '../../../core/services/maintenance.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { ToastService } from '../core/toast.service';
import * as M from './maintenance-models';

/**
 * Data layer for the Fleet v2 "Service" screens. New SG-25 endpoints are called here; the classic ones
 * (requests, work orders, schedules, workshops) go through the ERP's MaintenanceService so both UIs share
 * one contract. Tenant comes from the JWT / X-Tenant-Id interceptor; nothing here sends a tenant id.
 * Errors are shown as a toast and re-thrown so the caller can reset its busy state.
 */
@Injectable({ providedIn: 'root' })
export class MaintenanceApi {
  private readonly http = inject(HttpClient);
  private readonly classic = inject(MaintenanceService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly base = `${environment.apiUrl}/maintenance`;

  private vehiclesCache?: Observable<MaintenanceSchedulableVehicle[]>;
  private serviceTypesCache?: Observable<ServiceType[]>;
  private workshopsCache?: Observable<Workshop[]>;
  private currencyAsked = false;

  /** Tenant currency as the maintenance API reports it (PlatformSettings → TenantBranding). Null until known. */
  readonly currency = signal<string | null>(null);

  /* ---------- permissions (the API enforces them too; this only hides buttons) ---------- */
  can(p: 'manage' | 'workOrder' | 'approve' | 'request'): boolean {
    const name = { manage: 'Maintenance.Manage', workOrder: 'Maintenance.WorkOrder.Manage', approve: 'Maintenance.Request.Approve', request: 'Maintenance.Request.Create' }[p];
    return this.auth.hasPermission(name);
  }

  /** Call after a company switch so cached look-ups are re-read for the new tenant. */
  resetCaches(): void {
    this.vehiclesCache = this.serviceTypesCache = this.workshopsCache = undefined;
    this.currencyAsked = false;
    this.currency.set(null);
  }

  /** Lists without a currency field (work orders) call this once; the overview response carries the code. */
  ensureCurrency(): void {
    if (this.currencyAsked || this.currency()) return;
    this.currencyAsked = true;
    this.http.get<M.MaintenanceOverview>(`${this.base}/overview`).pipe(catchError(() => of(null)))
      .subscribe((d) => { if (d?.currencyCode) this.currency.set(d.currencyCode); });
  }

  private remember(d: { currencyCode: string | null }): void { if (d.currencyCode) this.currency.set(d.currencyCode); }

  /* ---------- SG-25 endpoints ---------- */
  overview(fromUtc?: string, toUtc?: string): Observable<M.MaintenanceOverview> {
    let params = new HttpParams();
    if (fromUtc && toUtc) params = params.set('from', fromUtc).set('to', toUtc);
    return this.http.get<M.MaintenanceOverview>(`${this.base}/overview`, { params }).pipe(tap((d) => this.remember(d)), this.fail('Could not load the maintenance overview'));
  }

  predictions(): Observable<M.MaintenancePredictions> {
    return this.http.get<M.MaintenancePredictions>(`${this.base}/predictions`).pipe(this.fail('Could not load predictions'));
  }

  vehicleProfile(vehicleId: number): Observable<M.VehicleMaintenanceProfile> {
    return this.http.get<M.VehicleMaintenanceProfile>(`${this.base}/vehicles/${vehicleId}/profile`).pipe(tap((d) => this.remember(d)), this.fail('Could not load the vehicle'));
  }

  workflow(workOrderId: number): Observable<M.WorkOrderWorkflow> {
    return this.http.get<M.WorkOrderWorkflow>(`${this.base}/work-orders/${workOrderId}/workflow`).pipe(tap((d) => this.remember(d)), this.fail('Could not load the work order'));
  }

  approveWorkOrder(id: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/work-orders/${id}/approve`, {}).pipe(this.fail('Approval failed'));
  }

  updateWorkflow(id: number, body: M.UpdateWorkOrderWorkflow): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/work-orders/${id}/workflow`, body).pipe(this.fail('Could not save'));
  }

  addItem(id: number, body: M.AddWorkOrderItem): Observable<number> {
    return this.http.post<number>(`${this.base}/work-orders/${id}/items`, body).pipe(this.fail('Could not add the line'));
  }

  deleteItem(id: number, itemId: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/work-orders/${id}/items/${itemId}`).pipe(this.fail('Could not remove the line'));
  }

  programs(): Observable<M.MaintenanceProgram[]> {
    return this.http.get<M.MaintenanceProgram[]>(`${this.base}/programs`).pipe(this.fail('Could not load service programs'));
  }

  program(id: number): Observable<M.MaintenanceProgramDetail> {
    return this.http.get<M.MaintenanceProgramDetail>(`${this.base}/programs/${id}`).pipe(this.fail('Could not load the program'));
  }

  createProgram(body: M.SaveMaintenanceProgram): Observable<number> {
    return this.http.post<number>(`${this.base}/programs`, body).pipe(this.fail('Could not create the program'));
  }

  updateProgram(id: number, body: M.SaveMaintenanceProgram): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/programs/${id}`, body).pipe(this.fail('Could not save the program'));
  }

  attachProgram(id: number, vehicleIds: number[]): Observable<M.AttachProgramResult> {
    return this.http.post<M.AttachProgramResult>(`${this.base}/programs/${id}/attach`, { vehicleIds }).pipe(this.fail('Could not attach vehicles'));
  }

  /* ---------- classic endpoints, shared with the ERP maintenance module ---------- */
  workOrders(page: number, pageSize: number, filters: { statuses?: string; search?: string; vehicleId?: number }): Observable<PagedResult<WorkOrderListItem>> {
    return this.classic.getWorkOrders(page, pageSize, filters).pipe(this.fail('Could not load work orders'));
  }

  workOrder(id: number): Observable<WorkOrderDetail> { return this.classic.getWorkOrderById(id).pipe(this.fail('Could not load the work order')); }

  createWorkOrder(body: CreateWorkOrderPayload): Observable<number> { return this.classic.createWorkOrder(body).pipe(this.fail('Could not create the work order')); }

  setStatus(id: number, status: string, notes?: string): Observable<boolean> {
    return this.classic.updateWorkOrderStatus(id, status, notes).pipe(this.fail('Status not changed'));
  }

  assign(id: number, workshopId: number | null, technicianId: number | null): Observable<boolean> {
    return this.classic.updateWorkOrder(id, { workshopId, technicianId }).pipe(this.fail('Could not save the workshop'));
  }

  requests(page: number, pageSize: number, status?: string, search?: string): Observable<PagedResult<MaintenanceRequest>> {
    return this.classic.getRequests(page, pageSize, status, search).pipe(this.fail('Could not load requests'));
  }

  request(id: number): Observable<MaintenanceRequest> { return this.classic.getRequestById(id).pipe(this.fail('Could not load the report')); }
  createRequest(body: CreateMaintenanceRequestPayload): Observable<number> { return this.classic.createRequest(body).pipe(this.fail('Could not report the issue')); }
  approveRequest(id: number): Observable<boolean> { return this.classic.approveRequest(id).pipe(this.fail('Approval failed')); }
  rejectRequest(id: number, reason: string): Observable<boolean> { return this.classic.rejectRequest(id, reason).pipe(this.fail('Rejection failed')); }
  convertRequest(id: number, body: Record<string, unknown> = {}): Observable<number> { return this.classic.convertRequest(id, body).pipe(this.fail('Could not create the work order')); }

  schedules(filters?: { vehicleId?: number; status?: string; search?: string }): Observable<MaintenanceScheduleListItem[]> {
    return this.classic.getSchedulesEnriched(filters).pipe(this.fail('Could not load schedules'));
  }

  workOrderFromSchedule(scheduleId: number): Observable<number> {
    return this.classic.createWorkOrderFromSchedule(scheduleId).pipe(this.fail('Could not create the work order'));
  }

  parts(search?: string): Observable<Part[]> {
    return this.classic.getParts(search).pipe(catchError(() => of([] as Part[])));
  }

  usePart(workOrderId: number, partId: number, quantity: number): Observable<boolean> {
    return this.classic.recordPartUsage(workOrderId, partId, quantity).pipe(this.fail('Could not issue the part'));
  }

  technicians(workshopId?: number): Observable<TechnicianListItem[]> {
    return this.classic.getTechnicians(workshopId).pipe(catchError(() => of([] as TechnicianListItem[])));
  }

  vehicles(): Observable<MaintenanceSchedulableVehicle[]> {
    return (this.vehiclesCache ??= this.classic.getSchedulableVehicles().pipe(catchError(() => of([])), shareReplay(1)));
  }

  serviceTypes(): Observable<ServiceType[]> {
    return (this.serviceTypesCache ??= this.classic.getServiceTypes().pipe(catchError(() => of([])), shareReplay(1)));
  }

  workshops(): Observable<Workshop[]> {
    return (this.workshopsCache ??= this.classic.getWorkshops().pipe(
      map((l) => (l ?? []).filter((w) => w.isActive !== false)),
      catchError(() => of([])), shareReplay(1)));
  }

  private fail<T>(what: string) {
    return (src: Observable<T>) => src.pipe(
      catchError((e: unknown) => { this.toast.error(`${what}: ${apiErrorMessage(e)}`); return throwError(() => e); }),
    );
  }
}

/* ---------- money ---------- */

/** Formats an amount in the tenant currency the API returned. No code → plain number, never a guessed symbol. */
export function money(amount: number | null | undefined, code: string | null | undefined, compact = false, digits?: number): string {
  if (amount == null || Number.isNaN(amount)) return '—';
  if (code && /^[A-Z]{3}$/.test(code)) {
    try {
      return relabelCurrency(new Intl.NumberFormat('en-US', {
        style: 'currency', currency: code, currencyDisplay: 'code',
        notation: compact ? 'compact' : 'standard', minimumFractionDigits: digits ?? 0, maximumFractionDigits: digits ?? (compact ? 1 : 0),
      }).format(amount).replace(/ /g, ' '), code);
    } catch { /* unknown ISO code → fall through */ }
  }
  return new Intl.NumberFormat('en-US', { notation: compact ? 'compact' : 'standard', minimumFractionDigits: digits ?? 0, maximumFractionDigits: digits ?? (compact ? 1 : 0) }).format(amount);
}

@Pipe({ name: 'sgMoney' })
export class MoneyPipe implements PipeTransform {
  transform(v: number | null | undefined, code: string | null | undefined, compact = false, digits?: number): string { return money(v, code, compact, digits); }
}

/** "16,410 km" */
export function kmText(v: number | null | undefined): string { return v == null ? '—' : `${Math.round(v).toLocaleString('en-US')} km`; }

/** Days from today to an ISO date (negative = past). */
export function daysUntil(iso: string | null | undefined, now = Date.now()): number | null {
  if (!iso) return null;
  return Math.round((new Date(iso).getTime() - now) / 86_400_000);
}

/** "Overdue 410 km" / "in 640 km" / "in 3 days" / "Overdue 2 days" for a schedule-like row. */
export function dueText(r: { nextDueMileage?: number | null; currentMileage?: number | null; nextDueDate?: string | null }): string {
  const km = r.nextDueMileage != null && r.currentMileage != null ? r.nextDueMileage - r.currentMileage : null;
  const d = daysUntil(r.nextDueDate);
  if (km != null && (d == null || km <= 0 || km < (d ?? 0) * 60)) {
    return km <= 0 ? `Overdue ${Math.round(-km).toLocaleString('en-US')} km` : `in ${Math.round(km).toLocaleString('en-US')} km`;
  }
  if (d != null) return d < 0 ? `Overdue ${-d} day${d === -1 ? '' : 's'}` : d === 0 ? 'Due today' : `in ${d} day${d === 1 ? '' : 's'}`;
  return '—';
}
