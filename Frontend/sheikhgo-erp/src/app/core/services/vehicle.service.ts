import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  Vehicle,
  VehicleListItem,
  VehicleStatus,
  CreateVehicleRequest,
  CreateVehicleDto,
  UpdateVehicleRequest,
  VehicleDocument,
  VehicleMaintenance,
  VehicleFuelSummary,
  VehicleGps,
  ChangeVehicleStatusRequest,
  AssignVehicleDriverRequest,
  AssignVehicleGpsRequest,
  UploadVehicleDocumentResult,
  sanitizeCreateVehicleDto,
  sanitizeUpdateVehicleDto,
  normalizeVehicle,
  normalizeVehicleListItem,
  normalizeVehicleStatus,
  VehicleSummary
} from '../models/vehicle.model';
import { PagedResult, normalizePagedResult } from '../models/common.model';

@Injectable({ providedIn: 'root' })
export class VehicleService {
  private readonly base = `${environment.apiUrl}/vehicles`;

  constructor(private http: HttpClient) {}

  getAll(
    page = 1,
    pageSize = 10,
    includeDrafts = false,
    tenantId?: number | null
  ): Observable<PagedResult<VehicleListItem>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (includeDrafts) {
      params = params.set('includeDrafts', 'true');
    }
    if (tenantId != null) {
      params = params.set('tenantId', tenantId);
    }
    return this.http.get<PagedResult<VehicleListItem>>(this.base, { params }).pipe(
      map(result => {
        const page = normalizePagedResult(result);
        return {
          ...page,
          items: page.items.map(normalizeVehicleListItem).filter(v => v.id > 0)
        };
      })
    );
  }

  /** Register KPIs computed server-side over the whole tenant fleet. */
  getSummary(tenantId?: number | null): Observable<VehicleSummary> {
    let params = new HttpParams();
    if (tenantId != null) {
      params = params.set('tenantId', tenantId);
    }
    return this.http.get<VehicleSummary>(`${this.base}/summary`, { params });
  }

  getById(id: number): Observable<Vehicle> {
    return this.http.get<Vehicle>(`${this.base}/${id}`).pipe(
      map(vehicle => normalizeVehicle(vehicle))
    );
  }

  create(request: CreateVehicleRequest): Observable<number> {
    return this.http.post<number>(this.base, {
      ...request,
      vehicle: sanitizeCreateVehicleDto(request.vehicle)
    });
  }

  bulkCreate(request: {
    vehicles: CreateVehicleDto[];
    options?: { dryRun?: boolean; skipDuplicates?: boolean };
  }): Observable<{
    succeeded: number;
    failed: number;
    skipped: number;
    dryRun: boolean;
    created: { row: number; registrationNumber?: string; vehicleId?: number; dryRun?: boolean }[];
    errors: { row: number; registrationNumber?: string; error: string }[];
    skippedRows: { row: number; registrationNumber?: string; reason: string }[];
  }> {
    return this.http.post<any>(`${this.base}/bulk`, {
      vehicles: request.vehicles.map(sanitizeCreateVehicleDto),
      options: {
        dryRun: request.options?.dryRun ?? false,
        skipDuplicates: request.options?.skipDuplicates ?? true
      }
    });
  }

  createDraft(vehicle: CreateVehicleDto): Observable<number> {
    return this.http.post<number>(this.base, {
      vehicle: sanitizeCreateVehicleDto(vehicle),
      saveAsDraft: true
    });
  }

  publish(id: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/${id}/publish`, {});
  }

  uploadDocument(
    vehicleId: number,
    file: File,
    documentType: string,
    expiryDate?: string,
    notes?: string
  ): Observable<UploadVehicleDocumentResult> {
    const formData = new FormData();
    formData.append('file', file);
    formData.append('documentType', documentType);
    if (expiryDate) formData.append('expiryDate', expiryDate);
    if (notes) formData.append('notes', notes);
    return this.http.post<UploadVehicleDocumentResult>(
      `${this.base}/${vehicleId}/documents/upload`,
      formData
    );
  }

  update(request: UpdateVehicleRequest): Observable<boolean> {
    const body: UpdateVehicleRequest = {
      id: request.id,
      vehicle: sanitizeUpdateVehicleDto(request.vehicle)
    };
    return this.http.put<boolean>(`${this.base}/${request.id}`, body);
  }

  delete(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/${id}`);
  }

  toggleStatus(id: number): Observable<boolean> {
    return this.http.patch<boolean>(`${this.base}/${id}/toggle-status`, {});
  }

  changeStatus(id: number, body: ChangeVehicleStatusRequest): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/${id}/change-status`, {
      ...body,
      status: normalizeVehicleStatus(body.status)
    });
  }

  assignDriver(id: number, body: AssignVehicleDriverRequest): Observable<number> {
    return this.http.post<number>(`${this.base}/${id}/assign-driver`, body);
  }

  assignGps(id: number, body: AssignVehicleGpsRequest): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/${id}/assign-gps`, body);
  }

  getDocuments(vehicleId: number): Observable<VehicleDocument[]> {
    return this.http.get<VehicleDocument[]>(`${this.base}/${vehicleId}/documents`);
  }

  addDocument(
    vehicleId: number,
    body: { documentType: string; fileUrl?: string; expiryDate?: string; notes?: string }
  ): Observable<number> {
    return this.http.post<number>(`${this.base}/${vehicleId}/documents`, body);
  }

  getMaintenance(vehicleId: number, page = 1, pageSize = 20): Observable<PagedResult<VehicleMaintenance>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<PagedResult<VehicleMaintenance>>(`${this.base}/${vehicleId}/maintenance`, { params });
  }

  getFuel(vehicleId: number, page = 1, pageSize = 20): Observable<VehicleFuelSummary> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<VehicleFuelSummary>(`${this.base}/${vehicleId}/fuel`, { params });
  }

  getGps(vehicleId: number): Observable<VehicleGps> {
    return this.http.get<VehicleGps>(`${this.base}/${vehicleId}/gps`);
  }

  setPrimaryVehicleImage(vehicleId: number, documentId: number): Observable<boolean> {
    return this.http.post<boolean>(
      `${this.base}/${vehicleId}/documents/${documentId}/set-primary-image`,
      {}
    );
  }
}
