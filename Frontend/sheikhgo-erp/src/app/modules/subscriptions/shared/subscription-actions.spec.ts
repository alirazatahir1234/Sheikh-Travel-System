import { SUBSCRIPTION_PERMISSIONS } from '../../../core/subscription/subscription.models';
import { actionSpec, allowedActions, toCsv } from './subscription-actions';

describe('subscription actions', () => {
  it('show only the actions the user holds the permission for, in the API order', () => {
    const held = new Set<string>([SUBSCRIPTION_PERMISSIONS.recordPayment, SUBSCRIPTION_PERMISSIONS.extend]);
    const specs = allowedActions(['RecordPayment', 'Extend', 'ChangePlan', 'Suspend', 'Cancel'], code => held.has(code));
    expect(specs.map(s => s.code)).toEqual(['RecordPayment', 'Extend']);
  });

  it('ask for the permission the API asks for', () => {
    expect(actionSpec('Suspend')?.permission).toBe(SUBSCRIPTION_PERMISSIONS.suspend);
    expect(actionSpec('Reactivate')?.permission).toBe(SUBSCRIPTION_PERMISSIONS.suspend);
    expect(actionSpec('Terminate')?.permission).toBe(SUBSCRIPTION_PERMISSIONS.terminate);
    expect(actionSpec('ChangePlan')?.permission).toBe(SUBSCRIPTION_PERMISSIONS.changePlan);
    expect(actionSpec('UndoCancel')?.permission).toBe(SUBSCRIPTION_PERMISSIONS.changePlan);
    expect(actionSpec('RecordPayment')?.permission).toBe(SUBSCRIPTION_PERMISSIONS.recordPayment);
  });

  it('ignore a code they do not know', () => {
    expect(actionSpec('Teleport')).toBeNull();
    expect(allowedActions(['Teleport'], () => true)).toEqual([]);
  });
});

describe('toCsv', () => {
  it('quotes commas, quotes and line breaks', () => {
    expect(toCsv(['Company', 'Note'], [['Al Noor, Logistics', 'said "soon"\nagain']]))
      .toBe('Company,Note\r\n"Al Noor, Logistics","said ""soon""\nagain"');
  });

  it('stops a spreadsheet from running a cell as a formula, but leaves numbers alone', () => {
    expect(toCsv(['A', 'B'], [['=HYPERLINK("x")', -5]])).toBe(`A,B\r\n"'=HYPERLINK(""x"")",-5`);
  });
});
