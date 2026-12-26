import { BehaviorSubject, of, throwError } from 'rxjs';
import { TenantSwitcherComponent } from './tenant-switcher.component';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { SwitchableTenant } from '../../../core/models/platform.model';

describe('TenantSwitcherComponent', () => {
  const tenant = { id: 2, name: 'Acme Fleet', slug: 'acme', status: 'Active', isActive: true } as SwitchableTenant;

  function create(
    getSwitchableTenants: jasmine.Spy,
    options: { currentTenantId?: number | null; permissions?: string[] } = {}
  ) {
    const platform = { getSwitchableTenants } as unknown as PlatformService;
    const context = {
      canUseSwitcher: true,
      isAllCompanies: false,
      currentTenantId: options.currentTenantId ?? null,
      currentTenant: null,
      tenantId$: new BehaviorSubject<number | null>(null),
      isAllCompanies$: new BehaviorSubject(false),
      tenant$: new BehaviorSubject(null),
      setTenantDetails: () => undefined
    } as unknown as TenantContextService;
    const auth = { hasPermission: (p: string) => (options.permissions ?? []).includes(p) } as unknown as AuthService;
    const component = new TenantSwitcherComponent(platform, context, auth);
    component.ngOnInit();
    return component;
  }

  it('shows an error state with Retry instead of an empty list when the API fails', () => {
    const component = create(jasmine.createSpy().and.returnValue(throwError(() => ({ status: 500 }))));

    expect(component.loadError).toBeTrue();
    expect(component.loading).toBeFalse();
    expect(component.tenants).toEqual([]);
    expect(component.label).toContain("Couldn't load companies");
  });

  it('retry reloads the list and clears the error', () => {
    const spy = jasmine.createSpy()
      .and.returnValues(throwError(() => ({ status: 500 })), of([tenant]));
    const component = create(spy);

    component.retry();

    expect(spy).toHaveBeenCalledTimes(2);
    expect(component.loadError).toBeFalse();
    expect(component.tenants.map(t => t.id)).toEqual([2]);
    expect(component.label).toBe('Pick a company');
  });

  it('shows a switched-off company as "Switched off", billing states by their chip labels, Active as the plain name', () => {
    const component = create(jasmine.createSpy().and.returnValue(of([])));
    const label = (status: string) => component.optionLabel({ ...tenant, status } as SwitchableTenant);

    expect(label('Deactivated')).toBe('Acme Fleet — Switched off');
    expect(label('Suspended')).toBe('Acme Fleet — Suspended');
    expect(label('Expired')).toBe('Acme Fleet — Expired');
    expect(label('Active')).toBe('Acme Fleet');
    expect(label('SomethingNew')).toBe('Acme Fleet — SomethingNew');
  });

  describe('a switched-off company', () => {
    const off = { id: 5, name: 'Dormant Movers', slug: 'dormant', status: 'Deactivated', isActive: false } as SwitchableTenant;
    const list = () => jasmine.createSpy().and.returnValue(of([tenant, off]));
    /** Opens the company's page (its route) and switches it on there (its status toggle). */
    const manager = ['Platform.Tenants.View', 'Platform.Tenants.Manage'];

    it('explains what "Switched off" means, in the Companies screen\'s words, on the chip', () => {
      const component = create(list(), { currentTenantId: 5 });

      expect(component.switchedOffTenant?.id).toBe(5);
      expect(component.statusHint)
        .toBe("Switched off. Its users can't sign in, and every request from them is refused, until it is switched on again.");
      expect(component.tooltip).toBe(`Dormant Movers — ${component.statusHint}`);
    });

    it('links staff who may switch it on to the company\'s page, where they can', () => {
      expect(create(list(), { currentTenantId: 5, permissions: manager }).switchOnLink)
        .toEqual(['/platform/tenants', 5]);
    });

    it('offers no "switch it on" link to staff who may only view companies: the toggle there is disabled for them', () => {
      expect(create(list(), { currentTenantId: 5, permissions: ['Platform.Tenants.View'] }).switchOnLink).toBeNull();
    });

    it('offers no link to staff who could not open the page: Manage alone, or only reading company data', () => {
      expect(create(list(), { currentTenantId: 5, permissions: ['Platform.Tenants.Manage'] }).switchOnLink).toBeNull();
      expect(create(list(), { currentTenantId: 5, permissions: ['Platform.Tenants.DataRead'] }).switchOnLink).toBeNull();
    });

    it('adds nothing to a company that is on, or billing-suspended, or to "All companies"', () => {
      const active = create(list(), { currentTenantId: 2, permissions: manager });
      expect(active.statusHint).toBe('');
      expect(active.tooltip).toBe('Acme Fleet');
      expect(active.switchOnLink).toBeNull();

      const suspended = { ...off, status: 'Suspended', isActive: true } as SwitchableTenant;
      const billing = create(jasmine.createSpy().and.returnValue(of([suspended])), { currentTenantId: 5, permissions: manager });
      expect(billing.statusHint).toBe('');
      expect(billing.switchOnLink).toBeNull();

      const nothingSelected = create(list(), { permissions: manager });
      expect(nothingSelected.switchedOffTenant).toBeNull();
    });
  });
});
