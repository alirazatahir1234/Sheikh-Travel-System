import { dueText, money } from './maintenance-api.service';
import { healthCell, stageIndex } from './maintenance-models';

describe('fleet-v2 maintenance formatting', () => {
  it('formats money in the currency code the API returned, never a guessed symbol', () => {
    expect(money(184000, 'PKR')).toBe('Rs. 184,000');
    expect(money(184000, 'AED')).toBe('AED 184,000');
    expect(money(1250.5, 'SAR', false, 2)).toBe('SAR 1,250.50');
    expect(money(184000, null)).toBe('184,000');
    expect(money(184000, 'not-a-code')).toBe('184,000');
    expect(money(null, 'PKR')).toBe('—');
  });

  it('says how far a schedule is from due, by km when the odometer decides', () => {
    expect(dueText({ nextDueMileage: 16000, currentMileage: 16410, nextDueDate: null })).toBe('Overdue 410 km');
    expect(dueText({ nextDueMileage: 17000, currentMileage: 16360, nextDueDate: null })).toBe('in 640 km');
    expect(dueText({ nextDueMileage: null, currentMileage: 1000, nextDueDate: null })).toBe('—');
  });

  it('maps every work order status onto the six visible stages', () => {
    expect(stageIndex('Draft')).toBe(0);
    expect(stageIndex('Open')).toBe(1);
    expect(stageIndex('Assigned')).toBe(2);
    expect(stageIndex('InProgress')).toBe(3);
    expect(stageIndex('WaitingParts')).toBe(3);
    expect(stageIndex('Completed')).toBe(4);
    expect(stageIndex('Closed')).toBe(5);
    expect(stageIndex('Cancelled')).toBe(-1);
  });

  it('colours component health by the design bands', () => {
    expect(healthCell(null).text).toBe('—');
    expect(healthCell(85).bg).toBe('#D6EFE6');
    expect(healthCell(55).bg).toBe('#FDE7C7');
    expect(healthCell(12).bg).toBe('#F7C9C4');
  });
});
