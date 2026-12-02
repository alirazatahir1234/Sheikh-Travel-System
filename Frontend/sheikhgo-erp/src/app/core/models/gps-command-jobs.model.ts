// Command Center schedules and automations. Each union mirrors a backend enum that is sent as
// its name (Backend/…/GpsTracking/CommandCenter/Jobs/CommandJobRules.cs). Change one, change both.

export type ScheduleRecurrence = 'Once' | 'Daily' | 'Weekly';
export type ScheduleTarget = 'Devices' | 'Branch' | 'All';
export type AutomationTrigger = 'Alert' | 'RentalOverdue';
export type AutomationRunStatus = 'Due' | 'Running' | 'Queued' | 'Skipped' | 'Failed';
/** Guard column: a critical command from an automation always waits for a person. */
export type AutomationGuard = 'NeedsApproval' | 'Auto';

export interface CommandSchedule {
  id: number;
  name: string;
  commandType: string;
  commandLabel: string;
  attributes?: Record<string, string> | null;
  target: ScheduleTarget;
  deviceIds: number[];
  branchId?: number | null;
  branchName?: string | null;
  vehicleCount: number;
  recurrence: ScheduleRecurrence;
  /** Company-local "yyyy-MM-ddTHH:mm" of a one-off run. */
  onceAtLocal?: string | null;
  /** Company-local "HH:mm" of a daily or weekly run. */
  timeOfDay?: string | null;
  /** Sunday = 0. */
  days: number[];
  timeZoneId: string;
  nextRunUtc?: string | null;
  lastRunUtc?: string | null;
  lastResult?: string | null;
  lastBatchId?: string | null;
  isEnabled: boolean;
  createdByName?: string | null;
  createdAtUtc: string;
}

export interface SaveCommandSchedule {
  name: string;
  commandType: string;
  attributes?: Record<string, string> | null;
  target: ScheduleTarget;
  deviceIds?: number[] | null;
  branchId?: number | null;
  recurrence: ScheduleRecurrence;
  onceAtLocal?: string | null;
  timeOfDay?: string | null;
  days?: number[] | null;
  reason?: string | null;
}

export interface CommandAutomation {
  id: number;
  name: string;
  trigger: AutomationTrigger;
  alertTypes: string[];
  geofenceId?: number | null;
  geofenceName?: string | null;
  windowStart?: string | null;
  windowEnd?: string | null;
  offlineHours?: number | null;
  rentalGraceHours: number;
  branchId?: number | null;
  branchName?: string | null;
  commandType: string;
  commandLabel: string;
  guard: AutomationGuard;
  repeatEveryMinutes?: number | null;
  repeatForMinutes?: number | null;
  notifySupervisors: boolean;
  isEnabled: boolean;
  runsLast24h: number;
  lastRunUtc?: string | null;
  createdByName?: string | null;
  createdAtUtc: string;
}

export interface SaveCommandAutomation {
  name: string;
  trigger: AutomationTrigger;
  alertTypes?: string[] | null;
  geofenceId?: number | null;
  windowStart?: string | null;
  windowEnd?: string | null;
  offlineHours?: number | null;
  rentalGraceHours?: number | null;
  branchId?: number | null;
  commandType: string;
  repeatEveryMinutes?: number | null;
  repeatForMinutes?: number | null;
  notifySupervisors: boolean;
  reason?: string | null;
}

export interface CommandAutomationRun {
  id: number;
  triggerKey: string;
  sequence: number;
  vehicleId?: number | null;
  plateNumber?: string | null;
  dueAtUtc: string;
  status: AutomationRunStatus;
  commandId?: number | null;
  message?: string | null;
  processedAtUtc?: string | null;
}

export interface CommandChannels {
  gprs: boolean;
  sms: boolean;
}
