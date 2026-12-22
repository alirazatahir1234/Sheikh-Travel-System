import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { AppConfigService } from './app-config.service';

export interface DeviceSimStatusItem {
  gpsDeviceId: number;
  vehicleId?: number | null;
  vehicleName?: string | null;
  plateNumber?: string | null;
  deviceName: string;
  uniqueId: string;
  catalogKey?: string | null;
  brandName: string;
  modelName: string;
  simNumber?: string | null;
  simOperator?: string | null;
  isOnline: boolean;
  isTraccarLinked: boolean;
  lastSeenAt?: string | null;
  supportsDirectTrackerSms: boolean;
  supportsDirectTrackerVoiceCall: boolean;
  firmwareVerificationStatus: 'Verified' | 'PendingConfirmation' | 'ServerFallbackOnly' | string;
  syncedContactsCount: number;
  /** False when no capability profile matches the tracker's model: Sync via GPRS then sends nothing. */
  hasCapabilityProfile: boolean;
}

export interface SimAlertDeliveryDashboard {
  totalSmsSent: number;
  trackerSimSmsCount: number;
  serverSmsCount: number;
  smsDelivered: number;
  smsFailed: number;
  smsPending: number;
  totalCalls: number;
  callsAnswered: number;
  callsUnanswered: number;
  callsFailed: number;
  totalFleetDevices: number;
  onlineDeviceSims: number;
  offlineDeviceSims: number;
  syncedSimDevices: number;
  pendingFirmwareVerificationDevices: number;
  deviceSimStatuses: DeviceSimStatusItem[];
  trackerCommandsSent: number;
  trackerCommandsFailed: number;
}

export interface DeviceAlertCapability {
  id: number;
  tenantId?: number | null;
  gpsDeviceId?: number | null;
  catalogKey: string;
  brandName: string;
  modelName: string;
  commandProtocolFamily: string;
  supportsDirectTrackerSms: boolean;
  supportsDirectTrackerVoiceCall: boolean;
  supportsPerEventSmsToggle: boolean;
  supportsDeviceSideGeofence: boolean;
  maxAuthorizedNumbers: number;
  firmwareVerificationStatus: 'Verified' | 'PendingConfirmation' | 'ServerFallbackOnly';
  supportedEvents: string[];
  notes?: string | null;
  updatedAt: string;
}

export interface CustomerAlertContact {
  id: number;
  vehicleId?: number | null;
  vehicleName?: string | null;
  plateNumber?: string | null;
  gpsDeviceId?: number | null;
  contactName: string;
  phoneNumber: string;
  mobileOperator: string;
  slotIndex: number;
  preferredLanguage: 'en' | 'ur';
  receiveDirectTrackerSms: boolean;
  receiveServerSmsFallback: boolean;
  receiveAutoVoiceCall: boolean;
  receivePush: boolean;
  subscribedEvents?: string[] | null;
  isActive: boolean;
  isSyncedToTracker: boolean;
  lastSyncedAt?: string | null;
  /** Trackers holding this number (SOS,A sent) out of the trackers its scope covers. */
  syncedTrackerCount: number;
  targetTrackerCount: number;
}

export interface UpsertCustomerAlertContactPayload {
  id?: number | null;
  vehicleId?: number | null;
  gpsDeviceId?: number | null;
  contactName: string;
  phoneNumber: string;
  mobileOperator?: string | null;
  slotIndex: number;
  preferredLanguage: 'en' | 'ur';
  receiveDirectTrackerSms: boolean;
  receiveServerSmsFallback: boolean;
  receiveAutoVoiceCall: boolean;
  receivePush: boolean;
  subscribedEvents?: string[] | null;
  isActive: boolean;
}

export interface SimNotificationRule {
  id: number;
  vehicleId?: number | null;
  eventType: string;
  eventLabel: string;
  eventSummary: string;
  priority: 'Normal' | 'Medium' | 'High' | 'Critical';
  isEnabled: boolean;
  trackerSimSmsEnabled: boolean;
  serverSmsFallbackEnabled: boolean;
  autoCallMode: 'Off' | 'TrackerSim' | 'ServerVoice' | 'TrackerThenServerFallback';
  pushEnabled: boolean;
  geofenceEvaluationMode: 'ServerSide' | 'DeviceSide' | 'HybridBoth';
  cooldownSeconds: number;
  speedThresholdKmh?: number | null;
  language: 'en' | 'ur';
  supportsAutoCall: boolean;
}

export interface SimNotificationTemplate {
  id: number;
  tenantId?: number | null;
  eventType: string;
  eventLabel: string;
  language: 'en' | 'ur';
  channel: 'SMS' | 'VoiceCall';
  titleTemplate: string;
  bodyTemplate: string;
  isCustomTenantOverride: boolean;
  updatedAt: string;
}

export interface SimNotificationLogItem {
  id: number;
  vehicleId?: number | null;
  vehicleName?: string | null;
  plateNumber?: string | null;
  recipientName?: string | null;
  recipientPhone: string;
  eventType: string;
  deliveryChannel: string;
  senderSource: string;
  trackerSimNumber?: string | null;
  status: string;
  attemptNumber: number;
  providerName?: string | null;
  providerReference?: string | null;
  failureReason?: string | null;
  renderedMessage?: string | null;
  isTest: boolean;
  sentAtUtc: string;
  confirmedAtUtc?: string | null;
}

export interface TrackerProvisionCommandOutcome {
  purpose: string;
  eventType: string;
  payload: string;
  description: string;
  sentViaGprs: boolean;
  statusNote: string;
}

export interface TrackerProvisioningResult {
  gpsDeviceId: number;
  deviceName: string;
  simNumber?: string | null;
  firmwareVerificationStatus: string;
  traccarConnected: boolean;
  commandsCompiled: number;
  commandsSentViaGprs: number;
  commands: TrackerProvisionCommandOutcome[];
  jimiTechnicalInquiryEmail: string;
  /** UTC instant just before the first command left the server. */
  dispatchedAtUtc: string;
  /** Absent from APIs older than this release. */
  warnings?: string[];
}

/** A tracker's text answer to a GPRS command, e.g. "OK!" or "invalid command!". */
export interface TrackerProvisionAllResult {
  devicesAttempted: number;
  devicesSynced: number;
  commandsSentViaGprs: number;
  results: TrackerProvisioningResult[];
  skipped: string[];
}

export interface TrackerCommandReply {
  id: number;
  replyText: string;
  outcome: 'Accepted' | 'Rejected' | 'Info';
  receivedAtUtc: string;
}

export interface TestSimAlertPayload {
  vehicleId?: number | null;
  gpsDeviceId?: number | null;
  phoneNumber: string;
  eventType: string;
  language: 'en' | 'ur';
  mode: 'TrackerSim' | 'ServerSms' | 'ServerVoiceCall';
}

export interface TestSimAlertResult {
  success: boolean;
  mode: string;
  status: string;
  renderedMessage: string;
  trackerCommandPayload?: string | null;
  providerDetails?: string | null;
}

@Injectable({ providedIn: 'root' })
export class GpsSimAlertsService {
  private readonly http = inject(HttpClient);
  private readonly appConfig = inject(AppConfigService);

  private get baseUrl(): string {
    return `${this.appConfig.apiUrl}/gps/sim-alerts`;
  }

  getDashboard(): Observable<SimAlertDeliveryDashboard> {
    return this.http.get<SimAlertDeliveryDashboard>(`${this.baseUrl}/dashboard`);
  }

  getJimiInquiryEmail(vg03Count = 1): Observable<{ emailBody: string }> {
    return this.http.get<{ emailBody: string }>(`${this.baseUrl}/jimi-inquiry-email`, {
      params: new HttpParams().set('vg03Count', String(vg03Count))
    });
  }

  getCapabilities(): Observable<DeviceAlertCapability[]> {
    return this.http.get<DeviceAlertCapability[]>(`${this.baseUrl}/capabilities`);
  }

  upsertCapability(body: {
    catalogKey: string;
    gpsDeviceId?: number | null;
    supportsDirectTrackerSms: boolean;
    supportsDirectTrackerVoiceCall: boolean;
    supportsPerEventSmsToggle: boolean;
    supportsDeviceSideGeofence: boolean;
    maxAuthorizedNumbers: number;
    firmwareVerificationStatus: 'Verified' | 'PendingConfirmation' | 'ServerFallbackOnly';
    notes?: string | null;
  }): Observable<DeviceAlertCapability> {
    return this.http.put<DeviceAlertCapability>(`${this.baseUrl}/capabilities`, body);
  }

  getContacts(vehicleId?: number | null): Observable<CustomerAlertContact[]> {
    let params = new HttpParams();
    if (vehicleId) params = params.set('vehicleId', String(vehicleId));
    return this.http.get<CustomerAlertContact[]>(`${this.baseUrl}/contacts`, { params });
  }

  upsertContact(body: UpsertCustomerAlertContactPayload): Observable<{ id: number }> {
    return this.http.post<{ id: number }>(`${this.baseUrl}/contacts`, body);
  }

  deleteContact(contactId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/contacts/${contactId}`);
  }

  getRules(vehicleId?: number | null): Observable<SimNotificationRule[]> {
    let params = new HttpParams();
    if (vehicleId) params = params.set('vehicleId', String(vehicleId));
    return this.http.get<SimNotificationRule[]>(`${this.baseUrl}/rules`, { params });
  }

  saveRules(vehicleId: number | null, rules: SimNotificationRule[]): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/rules`, {
      vehicleId,
      rules: rules.map(r => ({
        eventType: r.eventType,
        priority: r.priority,
        isEnabled: r.isEnabled,
        trackerSimSmsEnabled: r.trackerSimSmsEnabled,
        serverSmsFallbackEnabled: r.serverSmsFallbackEnabled,
        autoCallMode: r.autoCallMode,
        pushEnabled: r.pushEnabled,
        geofenceEvaluationMode: r.geofenceEvaluationMode,
        cooldownSeconds: r.cooldownSeconds,
        speedThresholdKmh: r.speedThresholdKmh,
        language: r.language
      }))
    });
  }

  getTemplates(language?: string): Observable<SimNotificationTemplate[]> {
    let params = new HttpParams();
    if (language) params = params.set('language', language);
    return this.http.get<SimNotificationTemplate[]>(`${this.baseUrl}/templates`, { params });
  }

  upsertTemplate(body: {
    eventType: string;
    language: 'en' | 'ur';
    channel: 'SMS' | 'VoiceCall';
    titleTemplate: string;
    bodyTemplate: string;
  }): Observable<{ id: number }> {
    return this.http.put<{ id: number }>(`${this.baseUrl}/templates`, body);
  }

  getLogs(filters?: { vehicleId?: number | null; channel?: string; status?: string; limit?: number }): Observable<SimNotificationLogItem[]> {
    let params = new HttpParams();
    if (filters?.vehicleId) params = params.set('vehicleId', String(filters.vehicleId));
    if (filters?.channel) params = params.set('channel', filters.channel);
    if (filters?.status) params = params.set('status', filters.status);
    if (filters?.limit) params = params.set('limit', String(filters.limit));
    return this.http.get<SimNotificationLogItem[]>(`${this.baseUrl}/logs`, { params });
  }

  retryQueue(): Observable<{ retried: number }> {
    return this.http.post<{ retried: number }>(`${this.baseUrl}/queue/retry`, {});
  }

  provisionDeviceSim(gpsDeviceId: number, sendViaGprs: boolean): Observable<TrackerProvisioningResult> {
    return this.http.post<TrackerProvisioningResult>(
      `${this.baseUrl}/devices/${gpsDeviceId}/provision`,
      {},
      { params: new HttpParams().set('sendViaGprs', String(sendViaGprs)) }
    );
  }

  provisionAllDevices(): Observable<TrackerProvisionAllResult> {
    return this.http.post<TrackerProvisionAllResult>(`${this.baseUrl}/devices/provision-all`, {});
  }

  getCommandReplies(gpsDeviceId: number, sinceUtc?: string | null): Observable<TrackerCommandReply[]> {
    let params = new HttpParams();
    if (sinceUtc) params = params.set('sinceUtc', sinceUtc);
    return this.http.get<TrackerCommandReply[]>(`${this.baseUrl}/devices/${gpsDeviceId}/command-replies`, { params });
  }

  testSms(body: TestSimAlertPayload): Observable<TestSimAlertResult> {
    return this.http.post<TestSimAlertResult>(`${this.baseUrl}/test-sms`, body);
  }

  testCall(body: TestSimAlertPayload): Observable<TestSimAlertResult> {
    return this.http.post<TestSimAlertResult>(`${this.baseUrl}/test-call`, body);
  }
}
