import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { MenuService } from './menu.service';
import { AuthService } from './auth.service';

describe('MenuService', () => {
  let service: MenuService;
  let http: HttpTestingController;
  const isMenu = (url: string) => url.endsWith('/platform/menus/me');

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [HttpClientTestingModule],
      providers: [{ provide: AuthService, useValue: { getToken: () => 'token', hasPermission: () => true } }]
    });
    service = TestBed.inject(MenuService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('resolveMenu builds the sidebar without any HTTP request', () => {
    const first = service.resolveMenu([], ['ADMIN'], []);
    const second = service.resolveMenu([], ['ADMIN'], ['ai']);

    expect(first).toBeTruthy();
    expect(second).toBeTruthy();
    http.expectNone(r => isMenu(r.url));
  });

  it('loadMenuModules emits null when menus/me fails, so the fallback menu is used', () => {
    let result: unknown = 'unset';
    service.loadMenuModules().subscribe(m => (result = m));

    http.expectOne(r => isMenu(r.url)).flush('boom', { status: 500, statusText: 'Server Error' });

    expect(result).toBeNull();
    expect(service.resolveMenu(null, ['ADMIN'], [])).toBeTruthy();
  });

  it('loadMenu still makes exactly one request', () => {
    service.loadMenu(['ADMIN'], []).subscribe();

    http.expectOne(r => isMenu(r.url)).flush([]);
  });

  it('resolveMenu omits standalone alerts module and /gps-tracking/alerts items from the sidebar', () => {
    const resolved = service.resolveMenu([
      {
        id: 'alerts',
        label: 'Alerts',
        icon: 'notifications_active',
        collapsible: true,
        sortOrder: 35,
        items: [
          {
            id: 'alerts',
            label: 'Alerts',
            icon: 'notifications_active',
            route: '/gps-tracking/alerts',
            sortOrder: 10
          }
        ]
      },
      {
        id: 'fleet-operations',
        label: 'Operations',
        icon: 'settings',
        collapsible: true,
        sortOrder: 20,
        items: [
          {
            id: 'live-tracking',
            label: 'Live Tracking',
            icon: 'my_location',
            route: '/gps-tracking/live',
            sortOrder: 1
          },
          {
            id: 'alerts-dup',
            label: 'Alerts',
            icon: 'notifications_active',
            route: '/gps-tracking/alerts',
            sortOrder: 2
          }
        ]
      }
    ], ['ADMIN'], ['gps-tracking', 'alerts']);

    expect(resolved.groups.some(g => g.id === 'alerts')).toBeFalse();
    const ops = resolved.groups.find(g => g.id === 'fleet-operations');
    expect(ops?.items.map(i => i.route)).toEqual(['/gps-tracking/live']);
  });
});
