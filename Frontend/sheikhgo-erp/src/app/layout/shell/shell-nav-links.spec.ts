import { Router } from '@angular/router';
import { ShellComponent } from './shell.component';
import { NavItem } from '../../core/navigation/nav-models';

/**
 * QA R3-SEC-01: "clicking Access Control in the sidebar reloaded the whole page".
 * A sidebar link is an <a routerLink> whose click is handled here. A plain click must always be
 * an in-app navigation (default prevented, Router used); only a modifier or middle click is
 * left to the browser, which opens the link's href in a new tab.
 */
describe('ShellComponent sidebar links', () => {
  const accessControlRoles: NavItem = {
    id: 'roles', label: 'Roles', icon: 'security',
    route: '/platform/access-control', queryParams: { tab: 'roles' }
  };

  function createShell() {
    const router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    // Only the click handler is under test: no template, no injected services.
    const shell = Object.create(ShellComponent.prototype) as ShellComponent;
    Object.assign(shell as unknown as Record<string, unknown>, { router, mobileNavOpen: true });
    return { shell, router };
  }

  function click(init: MouseEventInit = {}): MouseEvent {
    return new MouseEvent('click', { bubbles: true, cancelable: true, button: 0, ...init });
  }

  it('a plain click navigates with the Router and stops the browser following the href', () => {
    const { shell, router } = createShell();
    const event = click();

    shell.navigateNavItem(accessControlRoles, event);

    expect(event.defaultPrevented).toBeTrue();
    expect(router.navigate).toHaveBeenCalledOnceWith(
      ['/platform', 'access-control'], { queryParams: { tab: 'roles' } });
  });

  it('a route that still carries its query string is navigated by path, never as one encoded segment', () => {
    const { shell, router } = createShell();
    const event = click();

    shell.navigateNavItem({ ...accessControlRoles, route: '/platform/access-control?tab=roles' }, event);

    expect(event.defaultPrevented).toBeTrue();
    expect(router.navigate).toHaveBeenCalledOnceWith(
      ['/platform', 'access-control'], { queryParams: { tab: 'roles' } });
  });

  it('an item without a route does nothing, and still does not let the browser navigate', () => {
    const { shell, router } = createShell();
    const event = click();

    shell.navigateNavItem({ ...accessControlRoles, route: '' }, event);

    expect(event.defaultPrevented).toBeTrue();
    expect(router.navigate).not.toHaveBeenCalled();
  });

  const newTabClicks: Array<[string, MouseEventInit]> = [
    ['Ctrl+click', { ctrlKey: true }],
    ['Cmd+click', { metaKey: true }],
    ['Shift+click', { shiftKey: true }],
    ['middle click', { button: 1 }]
  ];
  newTabClicks.forEach(([name, init]) => {
    it(`${name} is left to the browser (new tab), with no in-app navigation`, () => {
      const { shell, router } = createShell();
      const event = click(init);

      shell.navigateNavItem(accessControlRoles, event);

      expect(event.defaultPrevented).toBeFalse();
      expect(router.navigate).not.toHaveBeenCalled();
    });
  });
});
