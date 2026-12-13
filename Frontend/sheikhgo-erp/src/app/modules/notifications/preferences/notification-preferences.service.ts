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
 * Known notification event codes we expose in the settings grid. A code must be the name the
 * alert is raised under (NotificationDecisionRequest.EventType), or its switches do nothing:
 * overspeed is raised as speed_exceeded, GPS loss as gps_lost, low tracker battery as low_battery. Adding a code here just means the grid shows a row for it; the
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
  { code: 'gps_lost', label: 'GPS Signal Loss', category: 'Security' },
  { code: 'low_battery', label: 'Low Tracker Battery', category: 'Security' },
  // Driving
  { code: 'speed_exceeded', label: 'Overspeeding', category: 'Driving' },
  { code: 'road_speed_exceeded', label: 'Road Speed Exceeded', category: 'Driving' },
  { code: 'harsh_braking', label: 'Harsh Braking', category: 'Driving' },
  { code: 'harsh_acceleration', label: 'Harsh Acceleration', category: 'Driving' },
  { code: 'driver_fatigue', label: 'Driver Fatigue', category: 'Driving' },
  { code: 'low_fuel', label: 'Low Fuel', category: 'Vehicle' },
  // Geofence
  { code: 'geofence_enter', label: 'Geofence Entry', category: 'Geofence' },
  { code: 'geofence_exit', label: 'Geofence Exit', category: 'Geofence' },
  { code: 'geofence_dwell', label: 'Overstay in Geofence', category: 'Geofence' },
  { code: 'geofence_overspeed', label: 'Speed Inside Geofence', category: 'Geofence' },
  { code: 'geofence_idle', label: 'Idling Inside Geofence', category: 'Geofence' },
  { code: 'geofence_after_hours_exit', label: 'Left Geofence After Hours', category: 'Geofence', critical: true },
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
