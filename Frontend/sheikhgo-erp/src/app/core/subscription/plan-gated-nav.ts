import { NavGroup } from '../navigation/nav-models';

/**
 * Product modules whose whole API answers 402 MODULE_NOT_LICENSED when the company's plan does
 * not include them ([RequireModule] or [RequireProduct] on every controller), and whose menu rows carry the module
 * code. Kept to the codes that are known to match: a menu row's `moduleKey` can also be a legacy
 * key or a permission prefix, and those must never read as "not in the plan".
 */
export const PLAN_GATED_MODULE_CODES: readonly string[] = ['GPS', 'FLEET', 'TRAVEL_AGENCY', 'CARGO_CLEARANCE'];

/** What the sidebar says, and reads aloud, on a module group the selected company has no plan for. */
export const NOT_IN_COMPANY_PLAN_LABEL = "Not in this company's plan";

/**
 * True when every link of the group belongs to a plan-gated module the company does not have.
 * `companyHasModule` is EntitlementStore.companyHasModule: unknown yet counts as "has it".
 */
/** `travel-agency`, `TRAVEL_AGENCY`, `travel_agency` all normalize to `TRAVEL_AGENCY`. */
function normalizeModuleCode(value: string | null | undefined): string {
  return (value ?? '').trim().replace(/-/g, '_').toUpperCase();
}

export function isNavGroupNotInPlan(
  group: Pick<NavGroup, 'items'>,
  companyHasModule: (code: string) => boolean
): boolean {
  if (!group.items.length) return false;
  // INT-02: menu items carry the legacy hyphen key (`travel-agency`); PLAN_GATED_MODULE_CODES
  // uses the canonical `TRAVEL_AGENCY`. Normalize both sides so the lock actually triggers.
  return group.items.every(item => {
    const code = normalizeModuleCode(item.moduleKey);
    return PLAN_GATED_MODULE_CODES.includes(code) && !companyHasModule(code);
  });
}
