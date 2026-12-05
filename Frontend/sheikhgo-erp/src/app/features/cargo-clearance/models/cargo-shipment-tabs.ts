import { CARGO_PERMISSIONS } from './cargo-clearance.models';

export interface CargoShipmentTab {
  key: string;
  label: string;
}

const shipmentTabs: Array<CargoShipmentTab & { permission?: string }> = [
  { key: 'overview', label: '1. Overview' },
  { key: 'cargo', label: '2. Cargo Info' },
  { key: 'freight', label: '3. Intl Freight' },
  { key: 'customs', label: '4. Customs' },
  { key: 'documents', label: '5. Documents' },
  { key: 'duty', label: '6. Duty & Taxes', permission: CARGO_PERMISSIONS.financeView },
  { key: 'billing', label: '7. Billing', permission: CARGO_PERMISSIONS.financeView },
  { key: 'payments', label: '8. Payments', permission: CARGO_PERMISSIONS.financeView },
  { key: 'delivery', label: '9. Delivery' },
  { key: 'history', label: '10. History' },
];

export function getCargoShipmentTabs(
  hasPermission: (permission: string) => boolean,
): CargoShipmentTab[] {
  return shipmentTabs
    .filter(tab => !tab.permission || hasPermission(tab.permission))
    .map(({ key, label }) => ({ key, label }));
}
