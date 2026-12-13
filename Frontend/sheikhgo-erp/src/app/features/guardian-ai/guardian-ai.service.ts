import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { AppConfigService } from '../../core/services/app-config.service';

export interface GuardianVehicleSummary {
  vehicleId: number;
  tenantId: number;
  vehicleName: string;
  plateNumber: string;
  companyName?: string | null;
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
  armingMode: 'Automatic' | 'ManualArmed' | 'ManualDisarmed' | string;
  autoArmDelayMinutes: number;
  autoArmAt?: string | null;
  securityStatus: 'Protected' | 'Warning' | 'Critical' | 'Driving' | string;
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
  openTheftIncidents: number;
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

export type GuardianArmingMode = 'Automatic' | 'ManualArmed' | 'ManualDisarmed';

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
  parkingGeofenceEnabled?: boolean;
  parkingRadiusMeters?: number;
  armedLatitude?: number | null;
  armedLongitude?: number | null;
  armedAt?: string | null;
  armingMode: GuardianArmingMode;
  autoArmDelayMinutes: number;
  autoArmAt?: string | null;
  lastAuthorizedDriverId?: number | null;
  lastAuthorizedAt?: string | null;
}

export interface VehicleSecurityOwner {
  vehicleId: number;
  ownerUserId?: number | null;
  ownerName?: string | null;
  ownerPhone?: string | null;
}

export interface GuardianNotificationPreference {
  id: number;
  tenantId: number;
  userId?: number | null;
  vehicleId?: number | null;
  allowPush: boolean;
  allowSms: boolean;
  allowWhatsApp: boolean;
  allowVoiceCall: boolean;
  quietHoursStartHour?: number | null;
  quietHoursEndHour?: number | null;
  bypassQuietHoursForCritical: boolean;
  preferredLanguage: string;
  voiceCallConsentGranted: boolean;
  voiceCallConsentAt?: string | null;
  voiceCallConsentSource?: string | null;
}

export interface GuardianAiSettings {
  tenantId: number;
  autoArmEnabled: boolean;
  defaultAutoArmDelayMinutes: number;
  updatedAt: string;
  updatedBy?: string | null;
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
  configJson?: string | null;
}

export interface SecurityAlert {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  companyName?: string | null;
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
  eventCount?: number;
  lastEventAt?: string | null;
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
  companyName?: string | null;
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

export interface PublicSharedIncident {
  incidentNumber: string;
  vehicleName: string;
  plateNumber: string;
  status: string;
  reportedAt: string;
  lastKnownLatitude?: number | null;
  lastKnownLongitude?: number | null;
  lastKnownAddress?: string | null;
  liveShareExpiresAt?: string | null;
}

export interface IncidentLocation {
  id: number;
  theftIncidentId: number;
  latitude: number;
  longitude: number;
  speed?: number | null;
  heading?: number | null;
  ignition?: boolean | null;
  recordedAt: string;
}

export interface SecurityAuditLog {
  id: number;
  tenantId: number;
  vehicleId?: number | null;
  theftIncidentId?: number | null;
  securityAlertId?: number | null;
  action: string;
  actor: string;
  details?: string | null;
  createdAt: string;
}

export interface TheftIncidentReport {
  incident: TheftIncident;
  timeline: SecurityAuditLog[];
  locations: IncidentLocation[];
  generatedAtUtc: string;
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
  approvedAt?: string | null;
  deviceResultText?: string | null;
}

export interface UnknownAlarmLog {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  gpsDeviceId?: number | null;
  deviceImei?: string | null;
  deviceModel?: string | null;
  rawAlarm: string;
  rawEventType?: string | null;
  occurrenceCount: number;
  firstSeenAt: string;
  lastSeenAt: string;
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

  getEntitlement(tenantId?: number): Observable<GuardianPackageTier> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<GuardianPackageTier>(`${this.baseUrl}/entitlement`, { params });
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

  getUnknownAlarms(tenantId?: number): Observable<UnknownAlarmLog[]> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<UnknownAlarmLog[]>(`${this.baseUrl}/unknown-alarms`, { params });
  }

  getRules(tenantId?: number): Observable<SecurityRule[]> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', String(tenantId));
    return this.http.get<SecurityRule[]>(`${this.baseUrl}/rules`, { params });
  }

  updateRule(
    ruleId: number,
    body: { riskPoints: number; cooldownMinutes: number; isEnabled: boolean; configJson?: string | null }
  ): Observable<SecurityRule> {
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
      parkingGeofenceEnabled?: boolean;
      parkingRadiusMeters?: number;
      armingMode?: GuardianArmingMode;
      autoArmDelayMinutes?: number;
    }
  ): Observable<VehicleSecurityProfile> {
    return this.http.put<VehicleSecurityProfile>(`${this.baseUrl}/vehicles/${vehicleId}/profile`, body);
  }

  getVehicleOwner(vehicleId: number): Observable<VehicleSecurityOwner> {
    return this.http.get<VehicleSecurityOwner>(`${this.baseUrl}/vehicles/${vehicleId}/owner`);
  }

  setVehicleOwner(vehicleId: number, body: { ownerUserId?: number | null; ownerPhone?: string | null }): Observable<VehicleSecurityOwner> {
    return this.http.put<VehicleSecurityOwner>(`${this.baseUrl}/vehicles/${vehicleId}/owner`, body);
  }

  getPreferences(vehicleId?: number): Observable<GuardianNotificationPreference> {
    let params = new HttpParams();
    if (vehicleId) params = params.set('vehicleId', String(vehicleId));
    return this.http.get<GuardianNotificationPreference>(`${this.baseUrl}/preferences`, { params });
  }

  updatePreferences(body: Partial<GuardianNotificationPreference>): Observable<GuardianNotificationPreference> {
    return this.http.put<GuardianNotificationPreference>(`${this.baseUrl}/preferences`, body);
  }

  getSettings(): Observable<GuardianAiSettings> {
    return this.http.get<GuardianAiSettings>(`${this.baseUrl}/settings`);
  }

  updateSettings(body: { autoArmEnabled: boolean; defaultAutoArmDelayMinutes: number }): Observable<GuardianAiSettings> {
    return this.http.put<GuardianAiSettings>(`${this.baseUrl}/settings`, body);
  }

  getIncidents(status?: string): Observable<TheftIncident[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    return this.http.get<TheftIncident[]>(`${this.baseUrl}/incidents`, { params });
  }

  reportVehicleStolen(body: {
    vehicleId: number;
    notes?: string;
    policeReportReference?: string;
    liveShareTtlHours?: number;
  }): Observable<TheftIncident> {
    return this.http.post<TheftIncident>(`${this.baseUrl}/incidents/report-stolen`, body);
  }

  updateIncident(
    id: number,
    body: { status: string; assignedOperatorName?: string; policeReportReference?: string; recoveryNotes?: string }
  ): Observable<TheftIncident> {
    return this.http.patch<TheftIncident>(`${this.baseUrl}/incidents/${id}`, body);
  }

  getIncidentReport(id: number): Observable<TheftIncidentReport> {
    return this.http.get<TheftIncidentReport>(`${this.baseUrl}/incidents/${id}/report`);
  }

  downloadIncidentReportCsv(id: number): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/incidents/${id}/report`, {
      params: new HttpParams().set('format', 'csv'),
      responseType: 'blob'
    });
  }

  revokeLiveShare(incidentId: number): Observable<{ revoked: boolean }> {
    return this.http.post<{ revoked: boolean }>(`${this.baseUrl}/incidents/${incidentId}/share/revoke`, {});
  }

  enableHighFrequencyTracking(incidentId: number, intervalSeconds = 10): Observable<{ dispatched: boolean; intervalSeconds: number }> {
    return this.http.post<{ dispatched: boolean; intervalSeconds: number }>(
      `${this.baseUrl}/incidents/${incidentId}/high-frequency-tracking`,
      {},
      { params: new HttpParams().set('intervalSeconds', String(intervalSeconds)) }
    );
  }

  getDeliveries(): Observable<NotificationDelivery[]> {
    return this.http.get<NotificationDelivery[]>(`${this.baseUrl}/deliveries`);
  }

  getEmergencyContacts(vehicleId: number): Observable<EmergencyContact[]> {
    return this.http.get<EmergencyContact[]>(`${this.baseUrl}/vehicles/${vehicleId}/emergency-contacts`);
  }

  addEmergencyContact(
    vehicleId: number,
    body: {
      name: string;
      relationship?: string;
      phoneNumber: string;
      whatsAppNumber?: string;
      priorityOrder?: number;
      receiveSms?: boolean;
      receiveWhatsApp?: boolean;
      receiveVoiceCall?: boolean;
    }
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

  approveImmobilization(commandId: number): Observable<ImmobilizationCommand> {
    return this.http.post<ImmobilizationCommand>(`${this.baseUrl}/immobilization/${commandId}/approve`, {});
  }

  getEventBusStatus(): Observable<GuardianEventBusStatus> {
    return this.http.get<GuardianEventBusStatus>(`${this.baseUrl}/event-bus/status`);
  }

  getBehaviorBaselines(vehicleId?: number): Observable<VehicleBehaviorBaseline[]> {
    let params = new HttpParams();
    if (vehicleId) params = params.set('vehicleId', String(vehicleId));
    return this.http.get<VehicleBehaviorBaseline[]>(`${this.baseUrl}/baselines`, { params });
  }

  retrainBehaviorBaseline(vehicleId: number, lookbackDays = 30): Observable<VehicleBehaviorBaseline> {
    return this.http.post<VehicleBehaviorBaseline>(
      `${this.baseUrl}/baselines/${vehicleId}/retrain`,
      {},
      { params: new HttpParams().set('lookbackDays', String(lookbackDays)) }
    );
  }

  getBackupTrackers(vehicleId?: number): Observable<VehicleBackupTracker[]> {
    let params = new HttpParams();
    if (vehicleId) params = params.set('vehicleId', String(vehicleId));
    return this.http.get<VehicleBackupTracker[]>(`${this.baseUrl}/backup-trackers`, { params });
  }

  upsertBackupTracker(
    vehicleId: number,
    body: { backupImei: string; backupDeviceModel?: string; failoverThresholdMinutes?: number; isActive?: boolean }
  ): Observable<VehicleBackupTracker> {
    return this.http.put<VehicleBackupTracker>(`${this.baseUrl}/vehicles/${vehicleId}/backup-tracker`, body);
  }

  getTrackerFailoverLogs(vehicleId?: number): Observable<TrackerFailoverLog[]> {
    let params = new HttpParams();
    if (vehicleId) params = params.set('vehicleId', String(vehicleId));
    return this.http.get<TrackerFailoverLog[]>(`${this.baseUrl}/backup-trackers/failover-logs`, { params });
  }
}

export interface GuardianEventBusStatus {
  configuredProvider: string;
  activeProvider: string;
  asyncDecouplingEnabled: boolean;
  rabbitMqConfigured: boolean;
  rabbitMqHealthy: boolean;
  exchangeName: string;
  queueName: string;
  pendingChannelCount: number;
  publishedCount: number;
  processedCount: number;
  retriedCount: number;
  deadLetterCount: number;
  lastPublishedAtUtc?: string | null;
  lastProcessedAtUtc?: string | null;
  lastError?: string | null;
}

export interface VehicleBehaviorBaseline {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  sampleCount: number;
  isMature: boolean;
  hourlyActivityShare: number[];
  usualParkLatitude?: number | null;
  usualParkLongitude?: number | null;
  usualParkRadiusMeters: number;
  avgSpeedKmh: number;
  stdDevSpeedKmh: number;
  maxObservedSpeedKmh: number;
  avgDailyDistanceKm: number;
  stdDevDailyDistanceKm: number;
  lastTrainedAt: string;
}

export interface VehicleBackupTracker {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  primaryImei?: string | null;
  primaryLastSeenAt?: string | null;
  backupImei: string;
  backupDeviceModel?: string | null;
  backupGpsDeviceId?: number | null;
  isActive: boolean;
  failoverThresholdMinutes: number;
  failoverState: string;
  lastHeartbeatAt?: string | null;
  lastLatitude?: number | null;
  lastLongitude?: number | null;
  lastBatteryPercent?: number | null;
  lastGsmSignal?: number | null;
  updatedAt: string;
}

export interface TrackerFailoverLog {
  id: number;
  tenantId: number;
  vehicleId: number;
  vehicleName: string;
  plateNumber: string;
  primaryImei?: string | null;
  backupImei: string;
  eventType: string;
  details: string;
  backupLatitude?: number | null;
  backupLongitude?: number | null;
  occurredAt: string;
}
