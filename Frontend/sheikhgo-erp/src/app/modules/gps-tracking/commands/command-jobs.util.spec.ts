import { CommandAutomation } from '../../../core/models/gps-command-jobs.model';
import { describeAction, describeRecurrence, describeTrigger, plannedSendCount } from './command-jobs.util';

function automation(partial: Partial<CommandAutomation>): CommandAutomation {
  return {
    id: 1, name: 'Night exit', trigger: 'Alert', alertTypes: ['geofence_exit'], geofenceId: 7, geofenceName: 'Depot',
    windowStart: '23:00', windowEnd: '05:00', offlineHours: null, rentalGraceHours: 24, branchId: null, branchName: null,
    commandType: 'positionSingle', commandLabel: 'Request location', guard: 'Auto', repeatEveryMinutes: 2,
    repeatForMinutes: 30, notifySupervisors: true, isEnabled: true, runsLast24h: 0, lastRunUtc: null,
    createdByName: null, createdAtUtc: '2026-11-30T00:00:00Z', ...partial
  };
}

describe('command-jobs.util', () => {
  it('describes schedules in the company\'s own time', () => {
    expect(describeRecurrence('Daily', '03:00')).toBe('Every day 03:00');
    expect(describeRecurrence('Weekly', '09:00', [5, 1])).toBe('Mon, Fri 09:00');
    expect(describeRecurrence('Weekly', '09:00', [0, 1, 2, 3, 4, 5, 6])).toBe('Every day 09:00');
    expect(describeRecurrence('Once', null, null, '2026-12-01T03:00')).toBe('Once · 1 Dec 03:00');
  });

  it('describes the design\'s night-exit automation', () => {
    const a = automation({});
    expect(describeTrigger(a)).toBe('Leaves a geofence · Depot · between 23:00–05:00');
    expect(describeAction(a)).toBe('Request location every 2 min for 30 min · alert supervisors');
  });

  it('says a critical command is only prepared, for a person to approve', () => {
    const a = automation({ alertTypes: ['power_cut'], geofenceName: null, windowStart: null, windowEnd: null,
      commandType: 'engineStop', commandLabel: 'Engine Stop', guard: 'NeedsApproval',
      repeatEveryMinutes: null, repeatForMinutes: null, notifySupervisors: false });
    expect(describeTrigger(a)).toBe('Power cut / tamper');
    expect(describeAction(a)).toBe('Prepare Engine Stop request');
  });

  it('describes offline and rental triggers', () => {
    expect(describeTrigger(automation({ alertTypes: ['offline'], geofenceName: null, windowStart: null, windowEnd: null, offlineHours: 6 })))
      .toBe('Tracker offline · for 6 h');
    expect(describeTrigger(automation({ trigger: 'RentalOverdue', rentalGraceHours: 24 })))
      .toBe('Rental ends + 24 h, not returned and unpaid');
  });

  it('counts the sends of a repeat like the API, capped at 60', () => {
    expect(plannedSendCount(2, 30)).toBe(16);
    expect(plannedSendCount(null, null)).toBe(1);
    expect(plannedSendCount(1, 1440)).toBe(60);
  });
});
