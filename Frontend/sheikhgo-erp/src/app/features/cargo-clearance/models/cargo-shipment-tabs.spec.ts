import { CARGO_PERMISSIONS } from './cargo-clearance.models';
import { getCargoShipmentTabs } from './cargo-shipment-tabs';

describe('getCargoShipmentTabs', () => {
  it('hides financial tabs without Cargo.Finance.View', () => {
    const tabs = getCargoShipmentTabs(() => false);

    expect(tabs.map(tab => tab.key)).not.toContain('duty');
    expect(tabs.map(tab => tab.key)).not.toContain('billing');
    expect(tabs.map(tab => tab.key)).not.toContain('payments');
    expect(tabs.map(tab => tab.key)).toContain('customs');
  });

  it('shows financial tabs only when Cargo.Finance.View is granted', () => {
    const tabs = getCargoShipmentTabs(permission => permission === CARGO_PERMISSIONS.financeView);

    expect(tabs.map(tab => tab.key)).toContain('duty');
    expect(tabs.map(tab => tab.key)).toContain('billing');
    expect(tabs.map(tab => tab.key)).toContain('payments');
  });
});
