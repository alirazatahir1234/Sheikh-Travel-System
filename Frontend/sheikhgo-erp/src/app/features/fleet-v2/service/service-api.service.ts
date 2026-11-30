import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, throwError } from 'rxjs';
import { environment } from '../../../../environments/environment';
import * as S from './service.models';

/**
 * The ERP's ApiEnvelopeInterceptor unwraps `{ success, data }` to `data` and turns `success: false` into an
 * HttpErrorResponse whose `error` is this envelope.
 */
interface FailedEnvelope { success: false; message?: string; errors?: string[] | null; code?: string | null; }

/** A work order move: the new board, or what the stage gate is missing. */
export type MoveResult = { ok: true; board: S.WorkOrderBoard } | { ok: false; refusal: S.GateRefusal };

/**
 * Data layer of Fleet v2 · Service (maintenance redesign). Tenant comes from the JWT through the ERP interceptor;
 * nothing here sends a company id.
 */
@Injectable({ providedIn: 'root' })
export class ServiceApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/maintenance`;

  commandCenter(): Observable<S.CommandCenter> { return this.get<S.CommandCenter>('/command-center'); }

  board(id: number): Observable<S.WorkOrderBoard> { return this.get<S.WorkOrderBoard>(`/work-orders/${id}/board`); }
  advance(id: number): Observable<MoveResult> { return this.move(this.http.post<S.WorkOrderBoard>(`${this.base}/work-orders/${id}/advance`, {})); }
  back(id: number, reason?: string): Observable<MoveResult> { return this.move(this.http.post<S.WorkOrderBoard>(`${this.base}/work-orders/${id}/back`, { reason: reason ?? null })); }
  cancel(id: number, reason: string): Observable<MoveResult> { return this.move(this.http.post<S.WorkOrderBoard>(`${this.base}/work-orders/${id}/cancel`, { reason })); }
  approve(id: number): Observable<MoveResult> { return this.move(this.http.post<S.WorkOrderBoard>(`${this.base}/work-orders/${id}/approve`, {})); }
  savePlan(id: number, patch: S.WorkOrderPlanPatch): Observable<MoveResult> { return this.move(this.http.put<S.WorkOrderBoard>(`${this.base}/work-orders/${id}/plan`, patch)); }
  addLine(id: number, line: S.NewWorkOrderLine): Observable<MoveResult> { return this.move(this.http.post<S.WorkOrderBoard>(`${this.base}/work-orders/${id}/lines`, line)); }
  removeLine(id: number, lineId: number): Observable<MoveResult> { return this.move(this.http.delete<S.WorkOrderBoard>(`${this.base}/work-orders/${id}/lines/${lineId}`)); }
  uploadFile(id: number, kind: S.WorkOrderFileKind, file: File): Observable<MoveResult> {
    const form = new FormData();
    form.append('kind', kind);
    form.append('file', file, file.name);
    return this.move(this.http.post<S.WorkOrderBoard>(`${this.base}/work-orders/${id}/files`, form));
  }
  /** A work order for a due task (Schedule) or an inspection with defects; returns the work order id. */
  createFor(linkType: 'Schedule' | 'Inspection', refId: number): Observable<number> {
    return this.unwrap(this.http.post<number>(`${this.base}/work-orders/for`, { linkType, refId }));
  }

  workOrders(q: { stage?: S.WorkOrderStage | null; stages?: S.WorkOrderStage[]; vehicleId?: number | null; search?: string; page?: number; pageSize?: number }): Observable<S.Paged<S.WorkOrderListItem>> {
    let p = new HttpParams().set('page', q.page ?? 1).set('pageSize', q.pageSize ?? 50);
    if (q.stage) p = p.set('status', q.stage);
    if (q.stages?.length) p = p.set('statuses', q.stages.join(','));
    if (q.vehicleId) p = p.set('vehicleId', q.vehicleId);
    if (q.search?.trim()) p = p.set('search', q.search.trim());
    return this.unwrap(this.http.get<S.Paged<S.WorkOrderListItem>>(`${environment.apiUrl}/workorders`, { params: p }));
  }

  requests(q: { status?: S.RequestStatus | null; vehicleId?: number | null; search?: string; page?: number; pageSize?: number }): Observable<S.Paged<S.MaintenanceRequestItem>> {
    let p = new HttpParams().set('page', q.page ?? 1).set('pageSize', q.pageSize ?? 50);
    if (q.status) p = p.set('status', q.status);
    if (q.vehicleId) p = p.set('vehicleId', q.vehicleId);
    if (q.search?.trim()) p = p.set('search', q.search.trim());
    return this.unwrap(this.http.get<S.Paged<S.MaintenanceRequestItem>>(`${this.base}/requests`, { params: p }));
  }
  approveRequest(id: number): Observable<boolean> { return this.unwrap(this.http.post<boolean>(`${this.base}/requests/${id}/approve`, {})); }
  rejectRequest(id: number, reason: string): Observable<boolean> { return this.unwrap(this.http.post<boolean>(`${this.base}/requests/${id}/reject`, { reason })); }
  /** Approved requests only; returns the new work order id. */
  convertRequest(id: number): Observable<number> {
    return this.unwrap(this.http.post<number>(`${this.base}/requests/${id}/convert`, {
      workshopId: null, technicianId: null, serviceTypeId: null, serviceTypeName: null, startDate: null, estimatedCompletionDate: null,
    }));
  }
  createRequest(body: { vehicleId: number; driverId?: number | null; requestType: string; priority: string; issueCategory: string; description: string; odometerKm?: number | null; driverRemarks?: string | null }): Observable<number> {
    return this.unwrap(this.http.post<number>(`${this.base}/requests`, body));
  }

  settings(): Observable<S.MaintenanceSettings> { return this.get<S.MaintenanceSettings>('/settings'); }
  saveSettings(s: { approvalLimit: number | null; monthlyBudget: number | null; autoDraftWorkOrders: boolean }): Observable<S.MaintenanceSettings> {
    return this.unwrap(this.http.put<S.MaintenanceSettings>(`${this.base}/settings`, s));
  }

  programs(): Observable<S.ProgramSummary[]> { return this.get<S.ProgramSummary[]>('/programs'); }
  program(id: number): Observable<S.ProgramDetail> { return this.get<S.ProgramDetail>(`/programs/${id}`); }
  createProgram(p: S.SaveProgram): Observable<number> { return this.unwrap(this.http.post<number>(`${this.base}/programs`, p)); }
  updateProgram(id: number, p: S.SaveProgram): Observable<boolean> { return this.unwrap(this.http.put<boolean>(`${this.base}/programs/${id}`, p)); }
  deleteProgram(id: number): Observable<boolean> { return this.unwrap(this.http.delete<boolean>(`${this.base}/programs/${id}`)); }
  attachVehicles(id: number, vehicleIds: number[]): Observable<number> { return this.unwrap(this.http.post<number>(`${this.base}/programs/${id}/vehicles`, { vehicleIds })); }
  detachVehicle(id: number, vehicleId: number): Observable<boolean> { return this.unwrap(this.http.delete<boolean>(`${this.base}/programs/${id}/vehicles/${vehicleId}`)); }

  predictions(): Observable<S.FleetPredictions> { return this.get<S.FleetPredictions>('/ai/predictions'); }
  predictionFeedback(vehicleId: number, component: S.PredictionComponent, verdict: S.FeedbackVerdict, note?: string): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/ai/predictions/feedback`, { vehicleId, component, verdict, note: note ?? null });
  }
  vehicleHealth(vehicleId: number): Observable<S.VehicleHealth> { return this.get<S.VehicleHealth>(`/vehicles/${vehicleId}/health`); }
  saveVehicleProfile(vehicleId: number, p: S.VehicleProfile): Observable<boolean> { return this.http.put<boolean>(`${this.base}/vehicles/${vehicleId}/profile`, p); }

  vehicles(): Observable<S.VehicleOption[]> { return this.get<S.VehicleOption[]>('/schedules/vehicles'); }
  workshops(): Observable<S.WorkshopOption[]> { return this.unwrap(this.http.get<S.WorkshopOption[]>(`${environment.apiUrl}/workshops`)); }
  technicians(workshopId?: number | null): Observable<S.TechnicianOption[]> {
    const params = workshopId ? new HttpParams().set('workshopId', workshopId) : undefined;
    return this.unwrap(this.http.get<S.TechnicianOption[]>(`${environment.apiUrl}/workorders/technicians`, { params }));
  }
  parts(search?: string): Observable<S.PartOption[]> {
    const params = search?.trim() ? new HttpParams().set('search', search.trim()) : undefined;
    return this.unwrap(this.http.get<S.PartOption[]>(`${this.base}/parts`, { params }));
  }

  private get<T>(path: string): Observable<T> { return this.http.get<T>(`${this.base}${path}`); }

  private unwrap<T>(obs: Observable<T>): Observable<T> { return obs; }

  /** A gate refusal is an answer, not an error: the screen shows what is missing. Other failures stay errors. */
  private move(obs: Observable<S.WorkOrderBoard>): Observable<MoveResult> {
    return obs.pipe(
      map((board): MoveResult => ({ ok: true, board })),
      catchError((e: unknown) => {
        const body = e instanceof HttpErrorResponse ? (e.error as FailedEnvelope | null) : null;
        if (body && body.success === false)
          return of<MoveResult>({ ok: false, refusal: { message: body.message || 'This change is not allowed.', missing: body.errors ?? [] } });
        return throwError(() => e);
      }));
  }
}
