/** Where each product sold without GPS starts, in the order a company with several of them opens them. */
const PRODUCT_HOMES: readonly { module: string; permission: string; route: string }[] = [
  { module: 'TRAVEL_AGENCY', permission: 'Travel.View', route: '/travel' },
  { module: 'CARGO_CLEARANCE', permission: 'Cargo.View', route: '/cargo-clearance' },
  // A dispatcher works with bilties and has no access to the customs pages.
  { module: 'CARGO_CLEARANCE', permission: 'Cargo.Consignments.View', route: '/cargo' }
];

/** Modules that make `/dashboard` (the fleet dashboard) the company's home. */
const FLEET_HOME_MODULES: readonly string[] = ['GPS', 'FLEET'];

/**
 * The home of a company that has no GPS & Fleet, or null when `/dashboard` is its home.
 * `modules` are the company's licensed module codes. A user who may not open any of the company's
 * products gets their own profile: `/dashboard` would only ask the API for fleet data it refuses.
 */
export function productHome(
  modules: readonly string[],
  hasPermission: (code: string) => boolean
): string | null {
  const has = (code: string): boolean => modules.some(m => m.toUpperCase() === code);
  if (FLEET_HOME_MODULES.some(has)) return null;

  const products = PRODUCT_HOMES.filter(p => has(p.module));
  if (!products.length) return null;
  return products.find(p => hasPermission(p.permission))?.route ?? '/profile';
}
