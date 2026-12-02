import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  FuelDashboard, VehicleFuelStatus, FuelReading, FuelSensor, FuelConfig,
  FuelRefillEvent, FuelTheftAlert, FuelConsumptionRecord,
  RegisterFuelSensorRequest, UpdateFuelSensorRequest,
  UpdateFuelConfigRequest, ResolveFuelTheftAlertRequest
} from '../models/fuel-management.model';

@Injectable({ providedIn: 'root' })
export class FuelManagementService {
  private readonly base = `${environment.apiUrl}/fuel`;

  constructor(private http: HttpClient) {}

  // ── Dashboard & Monitoring ──────────────────────────────────────────

  getDashboard(): Observable<FuelDashboard> {
    return this.http.get<FuelDashboard>(`${this.base}/dashboard`);
  }

  getFleetFuelStatus(): Observable<VehicleFuelStatus[]> {
    return this.http.get<VehicleFuelStatus[]>(`${this.base}/fleet-status`);
  }

  getVehicleFuelCurrent(vehicleId: number): Observable<VehicleFuelStatus> {
    return this.http.get<VehicleFuelStatus>(`${this.base}/vehicles/${vehicleId}/current`);
  }

  getVehicleFuelHistory(vehicleId: number, fromDate?: string, toDate?: string, page = 1, pageSize = 100): Observable<FuelReading[]> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (fromDate) params = params.set('fromDate', fromDate);
    if (toDate) params = params.set('toDate', toDate);
    return this.http.get<FuelReading[]>(`${this.base}/vehicles/${vehicleId}/history`, { params });
  }

  // ── Sensors ────────────────────────────────────────────────────────

  getSensors(vehicleId?: number, activeOnly = true): Observable<FuelSensor[]> {
    let params = new HttpParams().set('activeOnly', activeOnly);
    if (vehicleId) params = params.set('vehicleId', vehicleId);
    return this.http.get<FuelSensor[]>(`${this.base}/sensors`, { params });
  }

  registerSensor(request: RegisterFuelSensorRequest): Observable<number> {
    return this.http.post<number>(`${this.base}/sensors`, request);
  }

  updateSensor(id: number, request: UpdateFuelSensorRequest): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/sensors/${id}`, request);
  }

  // ── Events ─────────────────────────────────────────────────────────

  getRefillEvents(vehicleId?: number, fromDate?: string, toDate?: string, page = 1, pageSize = 50): Observable<FuelRefillEvent[]> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (vehicleId) params = params.set('vehicleId', vehicleId);
    if (fromDate) params = params.set('fromDate', fromDate);
    if (toDate) params = params.set('toDate', toDate);
    return this.http.get<FuelRefillEvent[]>(`${this.base}/refill-events`, { params });
  }

  getTheftAlerts(vehicleId?: number, status?: string, fromDate?: string, toDate?: string, page = 1, pageSize = 50): Observable<FuelTheftAlert[]> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (vehicleId) params = params.set('vehicleId', vehicleId);
    if (status) params = params.set('status', status);
    if (fromDate) params = params.set('fromDate', fromDate);
    if (toDate) params = params.set('toDate', toDate);
    return this.http.get<FuelTheftAlert[]>(`${this.base}/alerts`, { params });
  }

  resolveTheftAlert(id: number, request: ResolveFuelTheftAlertRequest): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/alerts/${id}/resolve`, request);
  }

  // ── Reports ────────────────────────────────────────────────────────

  getConsumptionReport(vehicleId?: number, driverId?: number, periodType = 'Daily', fromDate?: string, toDate?: string, page = 1, pageSize = 50): Observable<FuelConsumptionRecord[]> {
    let params = new HttpParams().set('periodType', periodType).set('page', page).set('pageSize', pageSize);
    if (vehicleId) params = params.set('vehicleId', vehicleId);
    if (driverId) params = params.set('driverId', driverId);
    if (fromDate) params = params.set('fromDate', fromDate);
    if (toDate) params = params.set('toDate', toDate);
    return this.http.get<FuelConsumptionRecord[]>(`${this.base}/reports/consumption`, { params });
  }

  // ── Config ─────────────────────────────────────────────────────────

  getConfig(): Observable<FuelConfig> {
    return this.http.get<FuelConfig>(`${this.base}/config`);
  }

  updateConfig(request: UpdateFuelConfigRequest): Observable<FuelConfig> {
    return this.http.put<FuelConfig>(`${this.base}/config`, request);
  }
}
