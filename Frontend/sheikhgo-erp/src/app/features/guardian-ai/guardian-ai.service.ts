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

export interface GuardianKpis {
  activeProtectedVehicles: number;
  armedVehicles: number;
  deviceAvailabilityPercent: number;
  notificationSuccessRatePercent: number;
  averageAcknowledgeMinutes: number;
  totalAlerts30d: number;
  totalIncidents30d: number;
  recoveredIncidents30d: number;
}

export interface GuardianPackageTier {
  key: string;
  name: string;
  tagline: string;
  includesLiveTracking: boolean;
  includesGeofenceAndIgnitionAlerts: boolean;
  includesOfflineAlerts: boolean;
  includesAiRiskScoring: boolean;
  includesPowerCutAlerts: boolean;
  includesWhatsAppAndVoiceEscalation: boolean;
  includesEmergencyContacts: boolean;
  includesTheftIncidentManagement: boolean;
  includesSecurityOperationsCenter: boolean;
  includesBackupTrackerSupport: boolean;
  includesCustomSecurityRules: boolean;
  includesSafeRemoteImmobilization: boolean;
}

export interface SecurityOperator {
  id: number;
  tenantId: number;
  userId?: number | null;
  fullName: string;
  email?: string | null;
  phone?: string | null;
  isOnDuty: boolean;
  activeIncidentCount: number;
  createdAt: string;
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

export interface SecurityRule {
  id: number;
  tenantId?: number | null;
  vehicleId?: number | null;
  ruleKey: string;
  name: string;
  eventType: string;
  severity: string;
  riskPoints: number;
  cooldownMinutes: number;
  isEnabled: boolean;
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

export interface TheftIncident {
  id: number;
  tenantId: number;
  incidentNumber: string;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  reportedByName?: string | null;
  deviceImei?: string | null;
  lastKnownLatitude?: number | null;
  lastKnownLongitude?: number | null;
  lastKnownAddress?: string | null;
  reportedAt: string;
  status: string;
  assignedOperatorName?: string | null;
  liveShareToken?: string | null;
  liveShareExpiresAt?: string | null;
  policeReportReference?: string | null;
  recoveryNotes?: string | null;
  closedAt?: string | null;
}

export interface NotificationDelivery {
  id: number;
  tenantId: number;
  securityAlertId?: number | null;
  theftIncidentId?: number | null;
  channel: string;
  escalationLevel: number;
  recipient: string;
  status: string;
  attemptCount: number;
  providerReference?: string | null;
  lastAttemptAt?: string | null;
  createdAt: string;
}

export interface EmergencyContact {
  id: number;
  tenantId: number;
  vehicleId: number;
  name: string;
  relationship?: string | null;
  phoneNumber: string;
  whatsAppNumber?: string | null;
  email?: string | null;
  priorityOrder: number;
  receiveSms: boolean;
  receiveWhatsApp: boolean;
  receiveVoiceCall: boolean;
  isActive: boolean;
}

export interface DeviceHealthSnapshot {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  gpsDeviceId?: number | null;
  isOnline: boolean;
  gpsSignalValid: boolean;
  satelliteCount?: number | null;
  gsmSignal?: number | null;
  externalPowerConnected?: boolean | null;
  backupBatteryPercent?: number | null;
  recordedAt: string;
}

export interface ImmobilizationCommand {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  gpsDeviceId?: number | null;
  commandType: string;
  status: string;
  requestedBy: string;
  authorizedBy?: string | null;
  reason?: string | null;
  verifiedStationary: boolean;
  speedAtRequest?: number | null;
  ignitionAtRequest?: boolean | null;
  rejectionReason?: string | null;
  requestedAt: string;
  executedAt?: string | null;
  acknowledgedAt?: string | null;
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

  getKpis(tenantId?: number): Observable<GuardianKpis> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<GuardianKpis>(`${this.baseUrl}/kpis`, { params });
  }

  getPackages(): Observable<GuardianPackageTier[]> {
    return this.http.get<GuardianPackageTier[]>(`${this.baseUrl}/packages`);
  }

  getOperators(tenantId?: number): Observable<SecurityOperator[]> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<SecurityOperator[]>(`${this.baseUrl}/operators`, { params });
  }

  addOperator(body: { fullName: string; email?: string; phone?: string; isOnDuty?: boolean }): Observable<SecurityOperator> {
    return this.http.post<SecurityOperator>(`${this.baseUrl}/operators`, body);
  }

  setOperatorDuty(operatorId: number, isOnDuty: boolean): Observable<{ updated: boolean }> {
    return this.http.patch<{ updated: boolean }>(`${this.baseUrl}/operators/${operatorId}/duty`, { isOnDuty });
  }

  assignOperatorToIncident(incidentId: number, operatorId: number): Observable<TheftIncident> {
    return this.http.post<TheftIncident>(`${this.baseUrl}/incidents/${incidentId}/assign-operator`, { operatorId });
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

  getRules(tenantId?: number): Observable<SecurityRule[]> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<SecurityRule[]>(`${this.baseUrl}/rules`, { params });
  }

  updateRule(ruleId: number, body: { riskPoints: number; cooldownMinutes: number; isEnabled: boolean }): Observable<SecurityRule> {
    return this.http.put<SecurityRule>(`${this.baseUrl}/rules/${ruleId}`, body);
  }

  acknowledgeAlert(id: number): Observable<{ acknowledged: boolean }> {
    return this.http.post<{ acknowledged: boolean }>(`${this.baseUrl}/alerts/${id}/acknowledge`, {});
  }

  resolveAlert(id: number): Observable<{ resolved: boolean }> {
    return this.http.post<{ resolved: boolean }>(`${this.baseUrl}/alerts/${id}/resolve`, {});
  }

  escalateAlert(id: number, targetLevel = 5): Observable<NotificationDelivery[]> {
    return this.http.post<NotificationDelivery[]>(
      `${this.baseUrl}/alerts/${id}/escalate`,
      {},
      { params: new HttpParams().set('targetLevel', String(targetLevel)) }
    );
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

  getIncidents(status?: string): Observable<TheftIncident[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    return this.http.get<TheftIncident[]>(`${this.baseUrl}/incidents`, { params });
  }

  reportVehicleStolen(body: { vehicleId: number; notes?: string; policeReportReference?: string }): Observable<TheftIncident> {
    return this.http.post<TheftIncident>(`${this.baseUrl}/incidents/report-stolen`, body);
  }

  updateIncident(
    id: number,
    body: { status: string; assignedOperatorName?: string; policeReportReference?: string; recoveryNotes?: string }
  ): Observable<TheftIncident> {
    return this.http.patch<TheftIncident>(`${this.baseUrl}/incidents/${id}`, body);
  }

  getDeliveries(): Observable<NotificationDelivery[]> {
    return this.http.get<NotificationDelivery[]>(`${this.baseUrl}/deliveries`);
  }

  getEmergencyContacts(vehicleId: number): Observable<EmergencyContact[]> {
    return this.http.get<EmergencyContact[]>(`${this.baseUrl}/vehicles/${vehicleId}/emergency-contacts`);
  }

  addEmergencyContact(
    vehicleId: number,
    body: { name: string; relationship?: string; phoneNumber: string; whatsAppNumber?: string; priorityOrder?: number }
  ): Observable<EmergencyContact> {
    return this.http.post<EmergencyContact>(`${this.baseUrl}/vehicles/${vehicleId}/emergency-contacts`, body);
  }

  deleteEmergencyContact(contactId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/emergency-contacts/${contactId}`);
  }

  getDeviceHealth(): Observable<DeviceHealthSnapshot[]> {
    return this.http.get<DeviceHealthSnapshot[]>(`${this.baseUrl}/device-health`);
  }

  getImmobilizationCommands(): Observable<ImmobilizationCommand[]> {
    return this.http.get<ImmobilizationCommand[]>(`${this.baseUrl}/immobilization/commands`);
  }

  requestImmobilization(body: { vehicleId: number; commandType: 'engineStop' | 'engineResume'; reason: string }): Observable<ImmobilizationCommand> {
    return this.http.post<ImmobilizationCommand>(`${this.baseUrl}/immobilization/request`, body);
  }
}
