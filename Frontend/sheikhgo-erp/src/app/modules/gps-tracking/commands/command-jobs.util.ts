import { CommandAutomation, CommandSchedule, ScheduleRecurrence } from '../../../core/models/gps-command-jobs.model';

/** Alerts an automation can react to — the API's alert catalogue (AlertTypeCatalog.Types). */
export const AUTOMATION_ALERT_TYPES: readonly string[] = [
  'sos', 'power_cut', 'overspeed', 'road_speed_exceeded', 'harsh_braking', 'geofence_enter', 'geofence_exit',
  'offline', 'online', 'ignition_on', 'ignition_off', 'low_battery', 'gps_lost', 'gps_unreliable',
  'low_fuel', 'fuel_station_stop', 'fuel_fraud'
];

const ALERT_LABELS: Record<string, string> = {
  sos: 'SOS',
  power_cut: 'Power cut / tamper',
  overspeed: 'Overspeed',
  road_speed_exceeded: 'Over the road limit',
  harsh_braking: 'Harsh braking',
  geofence_enter: 'Enters a geofence',
  geofence_exit: 'Leaves a geofence',
  offline: 'Tracker offline',
  online: 'Tracker back online',
  ignition_on: 'Ignition on',
  ignition_off: 'Ignition off',
  low_battery: 'Low battery',
  gps_lost: 'GPS signal lost',
  gps_unreliable: 'GPS unreliable',
  low_fuel: 'Low fuel',
  fuel_station_stop: 'Fuel-station stop',
  fuel_fraud: 'Fuel fraud'
};

export function alertTypeLabel(type: string): string {
  return ALERT_LABELS[type] ?? type.replace(/_/g, ' ').replace(/\b\w/g, c => c.toUpperCase());
}

/** Sunday = 0, as on the API. */
export const WEEKDAYS: readonly { value: number; short: string }[] = [
  { value: 1, short: 'Mon' }, { value: 2, short: 'Tue' }, { value: 3, short: 'Wed' }, { value: 4, short: 'Thu' },
  { value: 5, short: 'Fri' }, { value: 6, short: 'Sat' }, { value: 0, short: 'Sun' }
];

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "Every day 03:00", "Mon, Fri 09:00", "Once · 1 Dec 03:00" — in the company's own time. */
export function describeRecurrence(
  recurrence: ScheduleRecurrence, timeOfDay?: string | null, days?: readonly number[] | null, onceAtLocal?: string | null
): string {
  switch (recurrence) {
    case 'Once': {
      const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}:\d{2})/.exec(onceAtLocal ?? '');
      return m ? `Once · ${Number(m[3])} ${MONTHS[Number(m[2]) - 1]} ${m[4]}` : 'Once';
    }
    case 'Daily':
      return `Every day ${timeOfDay ?? ''}`.trim();
    case 'Weekly': {
      const chosen = WEEKDAYS.filter(d => (days ?? []).includes(d.value)).map(d => d.short);
      if (chosen.length === 7) return `Every day ${timeOfDay ?? ''}`.trim();
      return `${chosen.join(', ') || 'No days'} ${timeOfDay ?? ''}`.trim();
    }
  }
}

export function describeSchedule(s: CommandSchedule): string {
  return describeRecurrence(s.recurrence, s.timeOfDay, s.days, s.onceAtLocal);
}

/** The "When" column of the automations list (design page 8). */
export function describeTrigger(a: CommandAutomation): string {
  if (a.trigger === 'RentalOverdue') {
    return `Rental ends + ${a.rentalGraceHours} h, not returned and unpaid`;
  }
  const types = a.alertTypes.map(alertTypeLabel).join(' or ') || 'Any alert';
  const parts = [types];
  if (a.geofenceName) parts.push(a.geofenceName);
  if (a.offlineHours) parts.push(`for ${a.offlineHours} h`);
  if (a.windowStart && a.windowEnd) parts.push(`between ${a.windowStart}–${a.windowEnd}`);
  if (a.branchName) parts.push(`branch ${a.branchName}`);
  return parts.join(' · ');
}

/** The "Then" column: the command, its repeat and the supervisors' notice. */
export function describeAction(a: Pick<CommandAutomation, 'commandLabel' | 'guard' | 'repeatEveryMinutes' | 'repeatForMinutes' | 'notifySupervisors'>): string {
  let text = a.guard === 'NeedsApproval' ? `Prepare ${a.commandLabel} request` : a.commandLabel;
  if (a.repeatEveryMinutes && a.repeatForMinutes) {
    text += ` every ${a.repeatEveryMinutes} min for ${a.repeatForMinutes} min`;
  }
  if (a.notifySupervisors) text += ' · alert supervisors';
  return text;
}

/** How many sends a repeat makes (first + repeats), capped like the API (60). */
export function plannedSendCount(every?: number | null, forMinutes?: number | null): number {
  if (!every || !forMinutes || every <= 0 || forMinutes <= 0) return 1;
  return Math.min(60, 1 + Math.floor(forMinutes / every));
}

/** Commands an automation or schedule may not use. */
export const NOT_SCHEDULABLE = new Set(['engineStop', 'relayOn', 'relayOff', 'customSms']);
export const NOT_AUTOMATABLE = new Set(['custom', 'customSms']);
export const CRITICAL_COMMANDS = new Set(['engineStop', 'relayOn', 'relayOff']);
