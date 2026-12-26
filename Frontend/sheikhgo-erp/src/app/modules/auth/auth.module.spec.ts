import { routes } from './auth.module';

/** QA R3-UX-01: each sign-in page names itself in the browser tab. */
describe('auth routes', () => {
  it('every page has its own tab title', () => {
    const titles = new Map(routes.map(route => [route.path, route.title]));

    expect(titles.get('login')).toBe('Sign in | SheikhGo Nexus');
    expect(titles.get('forgot-password')).toBe('Forgot password | SheikhGo Nexus');
    expect(titles.get('reset-password')).toBe('Reset password | SheikhGo Nexus');
    expect(routes.every(route => typeof route.title === 'string' && route.title.length > 0)).toBeTrue();
  });
});
