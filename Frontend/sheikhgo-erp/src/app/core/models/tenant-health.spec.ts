import { STATUS_TOKENS } from '../subscription/subscription.util';
import { SUBSCRIPTION_STATUSES } from '../subscription/subscription.models';
import { tenantHealth, tenantHealthStatus } from './platform.model';

describe('tenantHealth (Companies list, Health column)', () => {
  it('says "Switched off" for a company SheikhGo staff switched off, whatever its subscription', () => {
    for (const status of [...SUBSCRIPTION_STATUSES, null]) {
      expect(tenantHealth({ isActive: false, subscriptionStatus: status }).label).toBe('Switched off');
    }
  });

  it('says "Healthy" only for an Active subscription', () => {
    expect(tenantHealth({ isActive: true, subscriptionStatus: 'Active' }).label).toBe('Healthy');
  });

  it('uses the Subscriptions pages\' words and colours for every other status', () => {
    for (const status of SUBSCRIPTION_STATUSES.filter(s => s !== 'Active')) {
      const health = tenantHealth({ isActive: true, subscriptionStatus: status });
      expect(health).toEqual(STATUS_TOKENS[status]);
      expect(health.label).not.toBe('Healthy');
    }
  });

  it('never calls a company in arrears or restricted "Healthy" (the old rule did)', () => {
    expect(tenantHealthStatus({ isActive: true, subscriptionStatus: 'PastDue' })).toBe('Past due');
    expect(tenantHealthStatus({ isActive: true, subscriptionStatus: 'Restricted' })).toBe('Restricted');
    expect(tenantHealthStatus({ isActive: true, subscriptionStatus: 'Suspended' })).toBe('Suspended');
  });

  it('says so when a company has no subscription, and shows an unknown status as it is', () => {
    expect(tenantHealthStatus({ isActive: true, subscriptionStatus: null })).toBe('No subscription');
    expect(tenantHealthStatus({ isActive: true, subscriptionStatus: 'Legacy' })).toBe('Legacy');
  });
});
