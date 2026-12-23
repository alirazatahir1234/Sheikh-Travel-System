export enum NotificationType {
  BookingCreated = 1,
  TripDelayed = 2,
  VehicleOffline = 3,
  PaymentReceived = 4,
  EngineCommandSent = 5,
  Sos = 6,
  TripDriverAssigned = 7,
  TripStarted = 8,
  TripCompleted = 9,
  TripCancelled = 10,
  TripUpdated = 11,
  TripDriverArriving = 12,
  TripCreated = 13,
  DriverFatigue = 14,
  TravelReminder = 15,
  CargoNotification = 16,
  DrivingAnomaly = 17,
  MaintenanceScheduled = 18,
  MaintenanceDue = 19,
  VehicleDocumentExpiring = 20,
  DriverLicenceExpiring = 21,
  AccidentRisk = 22,
  PowerCut = 23,
  LowBattery = 24
}

export type NotificationChannel = 'InApp' | 'Email' | 'Sms' | 'Push' | 'Browser' | 'WhatsApp';

export const NotificationTypeLabels: Record<number, string> = {
  [NotificationType.BookingCreated]: 'New Booking',
  [NotificationType.TripDelayed]: 'Trip Delayed',
  [NotificationType.VehicleOffline]: 'Vehicle Offline',
  [NotificationType.PaymentReceived]: 'Payment Received',
  [NotificationType.EngineCommandSent]: 'Engine Command',
  [NotificationType.Sos]: 'SOS Alert',
  [NotificationType.TripDriverAssigned]: 'Driver Assigned',
  [NotificationType.TripStarted]: 'Trip Started',
  [NotificationType.TripCompleted]: 'Trip Completed',
  [NotificationType.TripCancelled]: 'Trip Cancelled',
  [NotificationType.TripUpdated]: 'Trip Updated',
  [NotificationType.TripDriverArriving]: 'Driver Arriving',
  [NotificationType.TripCreated]: 'New Trip',
  [NotificationType.DriverFatigue]: 'Driver Fatigue',
  [NotificationType.TravelReminder]: 'Travel Reminder',
  [NotificationType.CargoNotification]: 'Cargo Update',
  [NotificationType.DrivingAnomaly]: 'Driving Anomaly',
  [NotificationType.MaintenanceScheduled]: 'Maintenance Scheduled',
  [NotificationType.MaintenanceDue]: 'Maintenance Due',
  [NotificationType.VehicleDocumentExpiring]: 'Vehicle Document Expiring',
  [NotificationType.DriverLicenceExpiring]: 'Driver Licence Expiring',
  [NotificationType.AccidentRisk]: 'Accident Risk',
  [NotificationType.PowerCut]: 'Tracker Power Cut',
  [NotificationType.LowBattery]: 'Tracker Low Battery'
};

export const NotificationTypeIcons: Record<number, string> = {
  [NotificationType.BookingCreated]: 'confirmation_number',
  [NotificationType.TripDelayed]: 'schedule',
  [NotificationType.VehicleOffline]: 'directions_bus',
  [NotificationType.PaymentReceived]: 'payments',
  [NotificationType.EngineCommandSent]: 'power_settings_new',
  [NotificationType.Sos]: 'sos',
  [NotificationType.TripDriverAssigned]: 'person_pin',
  [NotificationType.TripStarted]: 'play_circle',
  [NotificationType.TripCompleted]: 'check_circle',
  [NotificationType.TripCancelled]: 'cancel',
  [NotificationType.TripUpdated]: 'edit_road',
  [NotificationType.TripDriverArriving]: 'near_me',
  [NotificationType.TripCreated]: 'add_road',
  [NotificationType.DriverFatigue]: 'bedtime',
  [NotificationType.TravelReminder]: 'event',
  [NotificationType.CargoNotification]: 'inventory_2',
  [NotificationType.DrivingAnomaly]: 'alt_route',
  [NotificationType.MaintenanceScheduled]: 'build',
  [NotificationType.MaintenanceDue]: 'build_circle',
  [NotificationType.VehicleDocumentExpiring]: 'description',
  [NotificationType.DriverLicenceExpiring]: 'badge',
  [NotificationType.AccidentRisk]: 'car_crash',
  [NotificationType.PowerCut]: 'power_off',
  [NotificationType.LowBattery]: 'battery_alert'
};

export const NotificationTypeColors: Record<number, string> = {
  [NotificationType.BookingCreated]: '#3B82F6',
  [NotificationType.TripDelayed]: '#F59E0B',
  [NotificationType.VehicleOffline]: '#EF4444',
  [NotificationType.PaymentReceived]: '#10B981',
  [NotificationType.EngineCommandSent]: '#8B5CF6',
  [NotificationType.Sos]: '#DC2626',
  [NotificationType.TripDriverAssigned]: '#0F766E',
  [NotificationType.TripStarted]: '#2563EB',
  [NotificationType.TripCompleted]: '#059669',
  [NotificationType.TripCancelled]: '#DC2626',
  [NotificationType.TripUpdated]: '#6366F1',
  [NotificationType.TripDriverArriving]: '#EA580C',
  [NotificationType.TripCreated]: '#0F766E',
  [NotificationType.DriverFatigue]: '#7C3AED',
  [NotificationType.TravelReminder]: '#2563EB',
  [NotificationType.CargoNotification]: '#0F766E',
  [NotificationType.DrivingAnomaly]: '#F59E0B',
  [NotificationType.MaintenanceScheduled]: '#2563EB',
  [NotificationType.MaintenanceDue]: '#F59E0B',
  [NotificationType.VehicleDocumentExpiring]: '#F59E0B',
  [NotificationType.DriverLicenceExpiring]: '#F59E0B',
  [NotificationType.AccidentRisk]: '#DC2626',
  [NotificationType.PowerCut]: '#DC2626',
  [NotificationType.LowBattery]: '#F59E0B'
};

export const NotificationPriorityLabels: Record<number, string> = {
  1: 'Low',
  2: 'Normal',
  3: 'High',
  4: 'Critical'
};

export const NotificationModules = ['System', 'Fleet', 'Booking', 'Finance', 'Compliance'] as const;

export interface Notification {
  id: number;
  userId?: number | null;
  title: string;
  message: string;
  type: NotificationType;
  isRead: boolean;
  referenceId?: number | null;
  createdAt: string;
  priority?: number;
  channel?: NotificationChannel | string;
  recipientType?: string | null;
  isSent?: boolean;
  sentDate?: string | null;
  templateKey?: string | null;
  module?: string | null;
  readDate?: string | null;
  deliveryStatus?: string | null;
  isArchived?: boolean;
  isDeleted?: boolean;
  retentionCategory?: string | null;
  neverAutoDelete?: boolean;
}

export interface NotificationRetentionPolicy {
  readArchiveDays: number;
  archivedDeleteDays: number;
  failedDeleteDays: number;
  draftDeleteDays: number;
  operationalDeleteDays: number;
  maintenanceDeleteDays: number;
  complianceDeleteDays: number;
  criticalNeverDelete: boolean;
  securityDeleteDays: number;
}

export interface NotificationRetentionEstimate {
  eligibleAutoArchive: number;
  eligibleHardDelete: number;
  protectedCritical: number;
}

export interface NotificationStats {
  unread: number;
  total: number;
  email: number;
  sms: number;
  push: number;
  browser: number;
  whatsApp: number;
  failed: number;
}

export interface NotificationPreferences {
  emailEnabled: boolean;
  smsEnabled: boolean;
  pushEnabled: boolean;
  browserEnabled: boolean;
  whatsAppEnabled: boolean;
}

/** Why an alert SMS cannot reach the signed-in user right now (matches SmsBlockedReasons on the API). */
export type SmsBlockedReason =
  | 'gateway_off'
  | 'company_off'
  | 'user_off'
  | 'no_phone'
  | 'invalid_phone'
  | 'daily_limit';

/** GET notifications/sms/status — can alert SMS reach my own number, and if not, why. */
export interface SmsAlertStatus {
  gatewayReady: boolean;
  provider: string;
  companySmsEnabled: boolean;
  userSmsEnabled: boolean;
  /** Last three digits only, e.g. "***567". */
  phoneMasked: string | null;
  phoneValid: boolean;
  sentLast24Hours: number;
  dailyCap: number;
  blockedReason: SmsBlockedReason | null;
  blockedMessage: string | null;
  gatewayLastSeenUtc: string | null;
}

/** POST notifications/sms/test */
export interface SmsTestResult {
  sent: boolean;
  status: string;
  message: string;
  phoneMasked: string | null;
}

export interface NotificationTemplate {
  id: number;
  templateKey: string;
  templateName: string;
  subject: string;
  body: string;
  channel: string;
  isActive: boolean;
  language?: string;
  variables?: string | null;
}

export interface NotificationDeliveryLog {
  id: number;
  notificationId: number;
  channel: string;
  status: string;
  response?: string | null;
  createdAt: string;
  provider?: string | null;
  retryCount?: number;
  nextRetryAt?: string | null;
}

export interface NotificationFilter {
  page?: number;
  pageSize?: number;
  /** true = unread only; false = read only; omit = all */
  unreadOnly?: boolean;
  isSent?: boolean;
  channel?: string;
  priority?: number;
  search?: string;
  fromDate?: string;
  toDate?: string;
  module?: string;
  archived?: boolean;
  trash?: boolean;
  datePreset?: string;
  failedOnly?: boolean;
}
