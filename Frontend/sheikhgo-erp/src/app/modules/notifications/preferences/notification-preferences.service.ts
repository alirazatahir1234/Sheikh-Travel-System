import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';

export interface NotificationPreference {
  tenantId: number;
  eventCode: string;
  smsEnabled: boolean;
  pushEnabled: boolean;
  webEnabled: boolean;
  quietHoursStartHour: number | null;
  quietHoursEndHour: number | null;
  criticalOverride: boolean;
  updatedAt: string;
  updatedBy: string | null;
}

export interface UpsertNotificationPreference {
  smsEnabled: boolean;
  pushEnabled: boolean;
  webEnabled: boolean;
  quietHoursStartHour: number | null;
  quietHoursEndHour: number | null;
  criticalOverride: boolean;
}

/**
 * Known notification event codes we expose in the settings grid. Matches the backend's
 * canonical event spellings (see TraccarAlertEventMapper.MapEventType and
 * GuardianEventBridge). Adding a code here just means the grid shows a row for it; the
 * backend accepts any code string. Priority 'critical' marks events that always honour
 * CriticalOverride regardless of other toggles.
 */
export const KNOWN_NOTIFICATION_EVENTS: {
  code: string;
  label: string;
  category: 'Vehicle' | 'Security' | 'Driving' | 'Geofence' | 'Maintenance' | 'Platform';
  critical?: boolean;
}[] = [
  // Vehicle activity
  { code: 'ignition_on', label: 'Ignition ON', category: 'Vehicle' },
  { code: 'ignition_off', label: 'Ignition OFF', category: 'Vehicle' },
  { code: 'vehicle_offline', label: 'Vehicle Offline', category: 'Vehicle' },
  // Security
  { code: 'sos', label: 'SOS / Panic Button', category: 'Security', critical: true },
  { code: 'unauthorized_ignition', label: 'Unauthorized Ignition', category: 'Security', critical: true },
  { code: 'unauthorized_movement', label: 'Unauthorized Movement', category: 'Security', critical: true },
  { code: 'tow', label: 'Vehicle Towing', category: 'Security', critical: true },
  { code: 'power_cut', label: 'Power Disconnected', category: 'Security', critical: true },
  { code: 'tamper', label: 'Device Tampering', category: 'Security', critical: true },
  { code: 'gps_signal_loss', label: 'GPS Signal Loss', category: 'Security' },
  { code: 'low_backup_battery', label: 'Low Backup Battery', category: 'Security' },
  // Driving
  { code: 'overspeed', label: 'Overspeeding', category: 'Driving' },
  { code: 'road_speed_exceeded', label: 'Road Speed Exceeded', category: 'Driving' },
  { code: 'harsh_braking', label: 'Harsh Braking', category: 'Driving' },
  { code: 'driver_fatigue', label: 'Driver Fatigue', category: 'Driving' },
  // Geofence
  { code: 'geofence_enter', label: 'Geofence Entry', category: 'Geofence' },
  { code: 'geofence_exit', label: 'Geofence Exit', category: 'Geofence' },
  { code: 'parking_geofence_exit', label: 'Parking Zone Exit', category: 'Security', critical: true },
  // Maintenance / platform
  { code: 'compliance_reminder', label: 'Compliance Reminder', category: 'Maintenance' },
  { code: 'vehicle_document_expiry', label: 'Document Expiry', category: 'Maintenance' },
  { code: 'fuel_fraud', label: 'Fuel Fraud', category: 'Platform', critical: true },
];

@Injectable({ providedIn: 'root' })
export class NotificationPreferencesService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/notifications/event-preferences`;

  list(): Observable<NotificationPreference[]> {
    return this.http.get<NotificationPreference[]>(this.base);
  }

  upsert(eventCode: string, body: UpsertNotificationPreference): Observable<NotificationPreference> {
    return this.http.put<NotificationPreference>(`${this.base}/${encodeURIComponent(eventCode)}`, body);
  }

  reset(eventCode: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${encodeURIComponent(eventCode)}`);
  }
}
