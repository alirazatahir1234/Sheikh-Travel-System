/**
 * Chunk C mirror of `Backend/SheikhTravelSystem.Application/Common/PlanVerticalCatalog.cs`.
 *
 * Kept client-side so the New Plan modal and Plan Editor can render the five verticals before
 * Chunk B.3 ships the `/api/platform/subscriptions/verticals` endpoint. Once that endpoint is
 * live, this constant becomes a fallback and the catalog loads from the server (see
 * `MULTI_VERTICAL_BACKEND_PENDING`).
 *
 * Keep the module codes and vertical codes IN SYNC with the C# source. A test (B.4) will enforce
 * parity once the endpoint lands.
 */

export const FLEET_TRACKING_VERTICAL = 'FLEET_TRACKING';
export const VEHICLE_RENTAL_VERTICAL = 'RENTAL';
export const TRAVEL_VISA_VERTICAL = 'TRAVEL_VISA';
export const CARGO_LOGISTICS_VERTICAL = 'CARGO';
export const ENTERPRISE_VERTICAL = 'ENTERPRISE';

export type PlanVerticalCode =
  | typeof FLEET_TRACKING_VERTICAL
  | typeof VEHICLE_RENTAL_VERTICAL
  | typeof TRAVEL_VISA_VERTICAL
  | typeof CARGO_LOGISTICS_VERTICAL
  | typeof ENTERPRISE_VERTICAL;

export type ModuleBand = 'Platform' | 'Shared' | 'VerticalOwned';

export interface PlanVertical {
  code: PlanVerticalCode;
  displayName: string;
  description: string;
  sortOrder: number;
  /** Modules ticked on a fresh plan draft for this vertical. */
  includedModuleCodes: readonly string[];
  /** Modules offered as paid add-ons (not ticked by default). */
  addOnModuleCodes: readonly string[];
  /** Modules the vertical must ship. The Plan Editor refuses to turn these Off. */
  requiredModuleCodes: readonly string[];
  /** Enterprise only: the verticals composed into it. */
  includedVerticals: readonly PlanVerticalCode[];
}

const BASIC_ALERTS = [
  'ALERTS', 'ALERT_SOS', 'ALERT_POWER_CUT', 'ALERT_OFFLINE', 'ALERT_ONLINE',
  'ALERT_IGNITION_ON', 'ALERT_IGNITION_OFF', 'ALERT_LOW_BATTERY'
] as const;

export const PLAN_VERTICAL_CATALOG: readonly PlanVertical[] = [
  {
    code: FLEET_TRACKING_VERTICAL,
    displayName: 'Fleet Tracking',
    description: 'Live GPS, geofencing, alerts and route history for a fleet of vehicles.',
    sortOrder: 10,
    includedModuleCodes: ['DASHBOARD', 'ACCESS', 'GPS', 'FLEET', ...BASIC_ALERTS],
    addOnModuleCodes: ['ANALYTICS', 'FINANCE', 'CRM', 'AI'],
    requiredModuleCodes: ['GPS'],
    includedVerticals: []
  },
  {
    code: VEHICLE_RENTAL_VERTICAL,
    displayName: 'Vehicle Rental',
    description: 'Rental bookings, rates, availability, customers and agreements. GPS optional.',
    sortOrder: 20,
    includedModuleCodes: ['DASHBOARD', 'ACCESS', 'FLEET', 'RENTAL', 'CRM'],
    addOnModuleCodes: ['GPS', ...BASIC_ALERTS, 'FINANCE', 'ANALYTICS', 'AI'],
    requiredModuleCodes: ['RENTAL'],
    includedVerticals: []
  },
  {
    code: TRAVEL_VISA_VERTICAL,
    displayName: 'Travel & Visa',
    description: 'Travel bookings, visa cases, documents, packages and ticketing (TravelNexus).',
    sortOrder: 30,
    includedModuleCodes: ['DASHBOARD', 'ACCESS', 'TRAVEL_AGENCY', 'CRM'],
    addOnModuleCodes: ['FINANCE', 'ANALYTICS', 'AI'],
    requiredModuleCodes: ['TRAVEL_AGENCY'],
    includedVerticals: []
  },
  {
    code: CARGO_LOGISTICS_VERTICAL,
    displayName: 'Cargo & Logistics',
    description: 'Shipments, consignments, warehouses, deliveries and clearance (CargoClear).',
    sortOrder: 40,
    includedModuleCodes: ['DASHBOARD', 'ACCESS', 'CARGO_CLEARANCE', 'CRM', 'FINANCE'],
    addOnModuleCodes: ['GPS', ...BASIC_ALERTS, 'FLEET', 'ANALYTICS', 'AI'],
    requiredModuleCodes: ['CARGO_CLEARANCE'],
    includedVerticals: []
  },
  {
    code: ENTERPRISE_VERTICAL,
    displayName: 'Enterprise ERP',
    description: 'Composable suite — pick the verticals this company needs.',
    sortOrder: 50,
    includedModuleCodes: [
      'DASHBOARD', 'ACCESS', 'GPS', 'FLEET', 'RENTAL',
      'TRAVEL_AGENCY', 'CARGO_CLEARANCE',
      'CRM', 'FINANCE', 'ANALYTICS', ...BASIC_ALERTS
    ],
    addOnModuleCodes: ['AI'],
    requiredModuleCodes: [],
    includedVerticals: [
      FLEET_TRACKING_VERTICAL, VEHICLE_RENTAL_VERTICAL,
      TRAVEL_VISA_VERTICAL, CARGO_LOGISTICS_VERTICAL
    ]
  }
];

export function findVertical(code: string | null | undefined): PlanVertical | null {
  if (!code) return null;
  const key = code.trim().toUpperCase();
  return PLAN_VERTICAL_CATALOG.find(v => v.code === key) ?? null;
}

/**
 * Module → Band + owning vertical. Platform shell modules belong to every plan; Shared modules
 * are reusable across verticals and have no owner. A module not in this map is treated as a
 * Shared module with no owner — adding it to any plan is allowed.
 */
const MODULE_BAND_MAP: Record<string, { band: ModuleBand; owningVertical: PlanVerticalCode | null }> = {
  DASHBOARD: { band: 'Platform', owningVertical: null },
  ACCESS:    { band: 'Platform', owningVertical: null },

  CRM:       { band: 'Shared', owningVertical: null },
  FINANCE:   { band: 'Shared', owningVertical: null },
  HR:        { band: 'Shared', owningVertical: null },
  ANALYTICS: { band: 'Shared', owningVertical: null },
  AI:        { band: 'Shared', owningVertical: null },

  GPS:    { band: 'VerticalOwned', owningVertical: FLEET_TRACKING_VERTICAL },
  FLEET:  { band: 'VerticalOwned', owningVertical: FLEET_TRACKING_VERTICAL },
  ALERTS: { band: 'VerticalOwned', owningVertical: FLEET_TRACKING_VERTICAL },

  RENTAL: { band: 'VerticalOwned', owningVertical: VEHICLE_RENTAL_VERTICAL },

  TRAVEL_AGENCY: { band: 'VerticalOwned', owningVertical: TRAVEL_VISA_VERTICAL },
  TRAVEL:        { band: 'VerticalOwned', owningVertical: TRAVEL_VISA_VERTICAL },
  BOOKINGS:      { band: 'VerticalOwned', owningVertical: TRAVEL_VISA_VERTICAL },

  CARGO_CLEARANCE: { band: 'VerticalOwned', owningVertical: CARGO_LOGISTICS_VERTICAL }
};

export function classifyModule(code: string): { band: ModuleBand; owningVertical: PlanVerticalCode | null } {
  if (!code) return { band: 'Shared', owningVertical: null };
  const key = code.trim().toUpperCase();
  if (MODULE_BAND_MAP[key]) return MODULE_BAND_MAP[key];
  // Every ALERT_* code is a Fleet Tracking child.
  if (key.startsWith('ALERT_')) return { band: 'VerticalOwned', owningVertical: FLEET_TRACKING_VERTICAL };
  return { band: 'Shared', owningVertical: null };
}

/**
 * Resolves the module set a plan for `verticalCode` ships with, honouring Enterprise composition
 * (union of each included vertical's `includedModuleCodes`). Returns an empty array for an
 * unknown vertical.
 */
export function resolveIncludedModules(
  verticalCode: string | null | undefined,
  includedVerticals: readonly string[] = []
): string[] {
  const vertical = findVertical(verticalCode);
  if (!vertical) return [];
  if (vertical.code !== ENTERPRISE_VERTICAL) return [...vertical.includedModuleCodes];
  const codes = includedVerticals.length ? includedVerticals : vertical.includedVerticals;
  const seen = new Set<string>();
  const result: string[] = [];
  for (const sub of codes) {
    const child = findVertical(sub);
    if (!child) continue;
    for (const m of child.includedModuleCodes) if (!seen.has(m)) { seen.add(m); result.push(m); }
  }
  // Always add Enterprise's own Platform shell modules even when no sub-verticals are picked.
  for (const m of ['DASHBOARD', 'ACCESS']) if (!seen.has(m)) { seen.add(m); result.push(m); }
  return result;
}

/**
 * Add-on modules offered for `verticalCode`. For Enterprise, the union of each included vertical's
 * add-ons minus anything that became Included via composition.
 */
export function resolveAddOnModules(
  verticalCode: string | null | undefined,
  includedVerticals: readonly string[] = []
): string[] {
  const vertical = findVertical(verticalCode);
  if (!vertical) return [];
  if (vertical.code !== ENTERPRISE_VERTICAL) return [...vertical.addOnModuleCodes];
  const included = new Set(resolveIncludedModules(verticalCode, includedVerticals));
  const codes = includedVerticals.length ? includedVerticals : vertical.includedVerticals;
  const seen = new Set<string>();
  const result: string[] = [];
  for (const sub of codes) {
    const child = findVertical(sub);
    if (!child) continue;
    for (const m of child.addOnModuleCodes) if (!included.has(m) && !seen.has(m)) { seen.add(m); result.push(m); }
  }
  for (const m of vertical.addOnModuleCodes) if (!included.has(m) && !seen.has(m)) { seen.add(m); result.push(m); }
  return result;
}

/**
 * Required modules for `verticalCode` (union of included verticals for Enterprise). The Plan
 * Editor refuses to turn these Off.
 */
export function resolveRequiredModules(
  verticalCode: string | null | undefined,
  includedVerticals: readonly string[] = []
): string[] {
  const vertical = findVertical(verticalCode);
  if (!vertical) return [];
  if (vertical.code !== ENTERPRISE_VERTICAL) return [...vertical.requiredModuleCodes];
  const codes = includedVerticals.length ? includedVerticals : vertical.includedVerticals;
  const seen = new Set<string>();
  const result: string[] = [];
  for (const sub of codes) {
    const child = findVertical(sub);
    if (!child) continue;
    for (const m of child.requiredModuleCodes) if (!seen.has(m)) { seen.add(m); result.push(m); }
  }
  return result;
}
