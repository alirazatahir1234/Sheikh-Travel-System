import { NavItem } from '../navigation/nav-models';
import { isNavGroupNotInPlan } from './plan-gated-nav';

function item(moduleKey?: string): NavItem {
  return { id: moduleKey ?? 'x', label: 'Link', icon: 'circle', route: '/x', moduleKey };
}

describe('isNavGroupNotInPlan', () => {
  const companyHas = (...codes: string[]) => (code: string) => codes.includes(code);

  it('marks a group whose every link belongs to a plan module the company does not have', () => {
    const travel = { items: [item('TRAVEL_AGENCY'), item('travel_agency')] };

    expect(isNavGroupNotInPlan(travel, companyHas('GPS'))).toBeTrue();
    expect(isNavGroupNotInPlan({ items: [item('CARGO_CLEARANCE')] }, companyHas('TRAVEL_AGENCY'))).toBeTrue();
  });

  it('leaves the group alone when the company has the module', () => {
    expect(isNavGroupNotInPlan({ items: [item('TRAVEL_AGENCY')] }, companyHas('TRAVEL_AGENCY'))).toBeFalse();
  });

  it('never marks legacy keys, permission prefixes or links without a module', () => {
    const nothing = companyHas();

    expect(isNavGroupNotInPlan({ items: [item('bookings'), item('trips')] }, nothing)).toBeFalse();
    expect(isNavGroupNotInPlan({ items: [item('vehicle')] }, nothing)).toBeFalse();
    expect(isNavGroupNotInPlan({ items: [item(undefined)] }, nothing)).toBeFalse();
    expect(isNavGroupNotInPlan({ items: [] }, nothing)).toBeFalse();
  });

  it('marks GPS and fleet groups of a company that bought only TravelNexus', () => {
    const travelOnly = companyHas('DASHBOARD', 'TRAVEL_AGENCY');

    expect(isNavGroupNotInPlan({ items: [item('GPS')] }, travelOnly)).toBeTrue();
    expect(isNavGroupNotInPlan({ items: [item('FLEET'), item('GPS')] }, travelOnly)).toBeTrue();
    expect(isNavGroupNotInPlan({ items: [item('TRAVEL_AGENCY')] }, travelOnly)).toBeFalse();
  });

  it('does not mark a mixed group: some of its links still open', () => {
    expect(isNavGroupNotInPlan({ items: [item('TRAVEL_AGENCY'), item('bookings')] }, companyHas())).toBeFalse();
  });
});
