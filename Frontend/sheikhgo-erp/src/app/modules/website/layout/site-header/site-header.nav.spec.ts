import { isNavItemActive } from '../../../../core/navigation/nav-route-active.util';

/** Marketing header flat links — longest-route wins (same rules as ERP nav). */
const HEADER_FLAT_NAV = [
  { id: 'home', route: '/' },
  { id: 'about', route: '/about' },
  { id: 'industries', route: '/industries' },
  { id: 'portfolio', route: '/portfolio' },
  { id: 'insights', route: '/insights' },
  { id: 'contact', route: '/contact' },
] as const;

describe('site header flat nav active matching', () => {
  it('highlights About Us on /about, not Contact', () => {
    const path = '/about';
    expect(isNavItemActive({ id: 'about', route: '/about' }, path, {}, HEADER_FLAT_NAV)).toBe(true);
    expect(isNavItemActive({ id: 'contact', route: '/contact' }, path, {}, HEADER_FLAT_NAV)).toBe(false);
  });

  it('highlights Contact only on /contact', () => {
    expect(isNavItemActive({ id: 'contact', route: '/contact' }, '/contact', {}, HEADER_FLAT_NAV)).toBe(true);
    expect(isNavItemActive({ id: 'portfolio', route: '/portfolio' }, '/contact', {}, HEADER_FLAT_NAV)).toBe(false);
  });
});
