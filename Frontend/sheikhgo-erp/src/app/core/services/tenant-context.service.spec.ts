import { TestBed } from '@angular/core/testing';
import { TenantContextService } from './tenant-context.service';
import { AuthService } from './auth.service';

describe('TenantContextService', () => {
  let service: TenantContextService;
  let auth: jasmine.SpyObj<AuthService>;

  beforeEach(() => {
    localStorage.removeItem('selectedTenantId');
    auth = jasmine.createSpyObj('AuthService', ['hasPermission']);
    auth.hasPermission.and.callFake((p: string) =>
      p === 'Platform.Tenants.View' || p === 'Platform.Tenants.DataRead'
    );

    TestBed.configureTestingModule({
      providers: [
        TenantContextService,
        { provide: AuthService, useValue: auth }
      ]
    });
    service = TestBed.inject(TenantContextService);
  });

  afterEach(() => localStorage.removeItem('selectedTenantId'));

  it('exposes the switcher when Platform.Tenants.View is held', () => {
    expect(service.canUseSwitcher).toBeTrue();
  });

  it('hides the switcher without platform tenant permissions', () => {
    auth.hasPermission.and.returnValue(false);
    expect(service.canUseSwitcher).toBeFalse();
    expect(service.overrideTenantId).toBeNull();
  });

  it('sets overrideTenantId only for a concrete company', () => {
    service.selectTenant({
      id: 7,
      name: 'Hannan',
      slug: 'hannan',
      isActive: true,
      branchCount: 0,
      departmentCount: 0,
      roleCount: 0,
      createdAt: '',
      activeUserCount: 0,
      activeVehicleCount: 0
    });
    expect(service.hasConcreteTenant).toBeTrue();
    expect(service.canMutate).toBeTrue();
    expect(service.overrideTenantId).toBe(7);
  });

  it('All companies omits override and blocks mutations', () => {
    service.selectAll();
    expect(service.isAllCompanies).toBeTrue();
    expect(service.hasConcreteTenant).toBeFalse();
    expect(service.canMutate).toBeFalse();
    expect(service.overrideTenantId).toBeNull();
    expect(localStorage.getItem('selectedTenantId')).toBe('all');
  });

  it('clear removes storage', () => {
    service.selectTenantById(3);
    service.clear();
    expect(service.currentTenantId).toBeNull();
    expect(localStorage.getItem('selectedTenantId')).toBeNull();
  });

  describe('company switch stream (SG-06)', () => {
    it('companyChanged$ fires once per switch, never on subscribe', () => {
      service.selectTenantById(3);
      const seen: string[] = [];
      const sub = service.companyChanged$.subscribe(k => seen.push(k));
      expect(seen).toEqual([]);

      service.selectTenantById(4);
      service.selectTenantById(4); // same company — no event
      service.selectAll();
      service.selectTenantById(9); // from All: one event, not an intermediate '' first

      expect(seen).toEqual(['4', 'all', '9']);
      sub.unsubscribe();
    });

    it('contextKey reflects the selection', () => {
      service.selectAll();
      expect(service.contextKey).toBe('all');
      service.selectTenantById(12);
      expect(service.contextKey).toBe('12');
      service.clear();
      expect(service.contextKey).toBe('');
    });

    it('syncing$ is true only while requests started after a switch are running', () => {
      service.selectTenantById(1);
      const states: boolean[] = [];
      const sub = service.syncing$.subscribe(s => states.push(s));

      const before = service.trackRequest(); // no switch yet in this window? first select opened it
      before();
      states.length = 0;

      service.selectTenantById(2);
      const a = service.trackRequest();
      const b = service.trackRequest();
      expect(states[states.length - 1]).toBeTrue();
      a();
      expect(states[states.length - 1]).toBeTrue();
      b();
      expect(states[states.length - 1]).toBeFalse();

      // After the window closes, ordinary requests do not show the bar.
      const later = service.trackRequest();
      expect(states[states.length - 1]).toBeFalse();
      later();
      sub.unsubscribe();
    });

    it('a request from before a second switch cannot close the new sync window', () => {
      service.selectTenantById(1);
      const old = service.trackRequest();
      service.selectTenantById(2);
      const fresh = service.trackRequest();
      let syncing = false;
      const sub = service.syncing$.subscribe(s => (syncing = s));
      old();
      expect(syncing).toBeTrue();
      fresh();
      expect(syncing).toBeFalse();
      sub.unsubscribe();
    });
  });
});
