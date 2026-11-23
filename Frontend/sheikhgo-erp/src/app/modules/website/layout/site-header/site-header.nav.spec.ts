import { isNavItemActive } from '../../../../core/navigation/nav-route-active.util';

/**
 * Marketing header flat links — longest-route wins (same rules as ERP nav).
 * Software Solutions, Fleet Intelligence and Industries are dropdowns, not flat links.
 */
const HEADER_FLAT_NAV = [
  { id: 'home', route: '/' },
  { id: 'about', route: '/about' },
  { id: 'contact', route: '/contact' },
] as const;

describe('site header flat nav active matching', () => {
  it('highlights About on /about, not Home or Contact', () => {
    const path = '/about';
    expect(isNavItemActive({ id: 'about', route: '/about' }, path, {}, HEADER_FLAT_NAV)).toBe(true);
    expect(isNavItemActive({ id: 'home', route: '/' }, path, {}, HEADER_FLAT_NAV)).toBe(false);
    expect(isNavItemActive({ id: 'contact', route: '/contact' }, path, {}, HEADER_FLAT_NAV)).toBe(false);
  });

  it('highlights Contact only on /contact', () => {
    expect(isNavItemActive({ id: 'contact', route: '/contact' }, '/contact', {}, HEADER_FLAT_NAV)).toBe(true);
    expect(isNavItemActive({ id: 'about', route: '/about' }, '/contact', {}, HEADER_FLAT_NAV)).toBe(false);
  });
});
