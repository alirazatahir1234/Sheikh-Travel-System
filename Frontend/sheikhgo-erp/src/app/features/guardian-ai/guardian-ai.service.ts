import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { AppConfigService } from '../../core/services/app-config.service';

export interface GuardianVehicleSummary {
  vehicleId: number;
  tenantId: number;
  vehicleName: string;
  plateNumber: string;
  trackerImei?: string | null;
  trackerModel?: string | null;
  isOnline: boolean;
  lastSeenAt?: string | null;
  ignition?: boolean | null;
  speed?: number | null;
  latitude?: number | null;
  longitude?: number | null;
  isArmed: boolean;
  armMode: string;
  securityStatus: 'Protected' | 'Warning' | 'Critical' | string;
  lastRiskScore: number;
  lastEvaluatedAt?: string | null;
  activeAlertCount: number;
}

export interface GuardianOverview {
  totalProtectedVehicles: number;
  armedVehicles: number;
  onlineDevices: number;
  offlineDevices: number;
  activeSecurityAlerts: number;
  criticalAlerts: number;
  tamperEvents24h: number;
  vehicles: GuardianVehicleSummary[];
}

export interface VehicleSecurityProfile {
  id: number;
  tenantId: number;
  vehicleId: number;
  isArmed: boolean;
  armMode: string;
  authorizedStartHour?: number | null;
  authorizedEndHour?: number | null;
  alertOnUnauthorizedIgnition: boolean;
  alertOnUnauthorizedMovement: boolean;
  alertOnPowerCut: boolean;
  alertOnGeofenceExit: boolean;
  alertOnOffline: boolean;
  alertOnTamper: boolean;
  currentSecurityStatus: string;
  lastRiskScore: number;
  lastEvaluatedAt?: string | null;
}

export interface SecurityAlert {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  securityEventId?: number | null;
  riskScore: number;
  riskLevel: string;
  title: string;
  message: string;
  status: string;
  createdAt: string;
  acknowledgedAt?: string | null;
  acknowledgedBy?: string | null;
  resolvedAt?: string | null;
  resolvedBy?: string | null;
}

export interface DeviceTamperEvent {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  gpsDeviceId?: number | null;
  tamperType: string;
  severity: string;
  details?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  occurredAt: string;
  resolvedAt?: string | null;
}

@Injectable({ providedIn: 'root' })
export class GuardianAiService {
  private readonly http = inject(HttpClient);
  private readonly appConfig = inject(AppConfigService);

  private get baseUrl(): string {
    return `${this.appConfig.apiUrl}/guardian-ai`;
  }

  getOverview(tenantId?: number): Observable<GuardianOverview> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<GuardianOverview>(`${this.baseUrl}/overview`, { params });
  }

  getAlerts(status?: string, tenantId?: number): Observable<SecurityAlert[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<SecurityAlert[]>(`${this.baseUrl}/alerts`, { params });
  }

  getTamperEvents(tenantId?: number): Observable<DeviceTamperEvent[]> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<DeviceTamperEvent[]>(`${this.baseUrl}/tamper-events`, { params });
  }

  acknowledgeAlert(id: number): Observable<{ acknowledged: boolean }> {
    return this.http.post<{ acknowledged: boolean }>(`${this.baseUrl}/alerts/${id}/acknowledge`, {});
  }

  resolveAlert(id: number): Observable<{ resolved: boolean }> {
    return this.http.post<{ resolved: boolean }>(`${this.baseUrl}/alerts/${id}/resolve`, {});
  }

  getVehicleProfile(vehicleId: number): Observable<VehicleSecurityProfile> {
    return this.http.get<VehicleSecurityProfile>(`${this.baseUrl}/vehicles/${vehicleId}/profile`);
  }

  updateVehicleProfile(
    vehicleId: number,
    body: {
      isArmed: boolean;
      armMode: string;
      authorizedStartHour?: number | null;
      authorizedEndHour?: number | null;
      alertOnUnauthorizedIgnition: boolean;
      alertOnUnauthorizedMovement: boolean;
      alertOnPowerCut: boolean;
      alertOnGeofenceExit: boolean;
      alertOnOffline: boolean;
      alertOnTamper: boolean;
    }
  ): Observable<VehicleSecurityProfile> {
    return this.http.put<VehicleSecurityProfile>(`${this.baseUrl}/vehicles/${vehicleId}/profile`, body);
  }
}
