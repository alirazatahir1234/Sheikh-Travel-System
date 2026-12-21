import { CompanySwitchConfirmService } from './company-switch-confirm.service';
import { Router } from '@angular/router';
import { UiConfirmService } from '../../shared/components/ui/confirm-dialog/ui-confirm.service';
import { TenantContextService } from './tenant-context.service';

describe('CompanySwitchConfirmService', () => {
  let service: CompanySwitchConfirmService;
  let router: jasmine.SpyObj<Router>;
  let confirm: jasmine.SpyObj<UiConfirmService>;
  let tenantContext: jasmine.SpyObj<TenantContextService>;

  beforeEach(() => {
    router = jasmine.createSpyObj('Router', ['navigate']);
    confirm = jasmine.createSpyObj('UiConfirmService', ['open']);
    tenantContext = jasmine.createSpyObj('TenantContextService', ['selectTenantById'], {
      currentTenantId: null,
      isAllCompanies: false
    });
    service = new CompanySwitchConfirmService(router, confirm, tenantContext);
  });

  it('navigates immediately when the header already shows that company', async () => {
    (Object.getOwnPropertyDescriptor(tenantContext, 'currentTenantId')!.get as jasmine.Spy).and.returnValue(5);
    (Object.getOwnPropertyDescriptor(tenantContext, 'isAllCompanies')!.get as jasmine.Spy).and.returnValue(false);
    router.navigate.and.returnValue(Promise.resolve(true));

    await service.openIn({ id: 5, name: 'Acme' }, ['/users']);

    expect(confirm.open).not.toHaveBeenCalled();
    expect(router.navigate).toHaveBeenCalledWith(['/users'], { queryParams: { tenantId: 5 } });
  });

  it('shows a dialog when the header shows another company', async () => {
    (Object.getOwnPropertyDescriptor(tenantContext, 'currentTenantId')!.get as jasmine.Spy).and.returnValue(3);
    confirm.open.and.returnValue(Promise.resolve(true));
    router.navigate.and.returnValue(Promise.resolve(true));

    await service.openIn({ id: 5, name: 'Acme' }, ['/users']);

    expect(confirm.open).toHaveBeenCalled();
    const config = confirm.open.calls.mostRecent().args[0];
    expect(config.title).toContain('Acme');
    expect(router.navigate).toHaveBeenCalled();
    expect(tenantContext.selectTenantById).toHaveBeenCalledWith(5);
  });

  it('shows a dialog when All companies is active', async () => {
    (Object.getOwnPropertyDescriptor(tenantContext, 'currentTenantId')!.get as jasmine.Spy).and.returnValue(null);
    (Object.getOwnPropertyDescriptor(tenantContext, 'isAllCompanies')!.get as jasmine.Spy).and.returnValue(true);
    confirm.open.and.returnValue(Promise.resolve(true));
    router.navigate.and.returnValue(Promise.resolve(true));

    await service.openIn({ id: 5, name: 'Acme' }, ['/users']);

    expect(confirm.open).toHaveBeenCalled();
    expect(router.navigate).toHaveBeenCalled();
  });

  it('does nothing when the user cancels the dialog', async () => {
    (Object.getOwnPropertyDescriptor(tenantContext, 'currentTenantId')!.get as jasmine.Spy).and.returnValue(3);
    confirm.open.and.returnValue(Promise.resolve(false));

    await service.openIn({ id: 5, name: 'Acme' }, ['/users']);

    expect(router.navigate).not.toHaveBeenCalled();
    expect(tenantContext.selectTenantById).not.toHaveBeenCalled();
  });

  it('does not call selectTenantById if the header already shows the company after navigation', async () => {
    (Object.getOwnPropertyDescriptor(tenantContext, 'currentTenantId')!.get as jasmine.Spy).and.returnValues(3, 5);
    confirm.open.and.returnValue(Promise.resolve(true));
    router.navigate.and.returnValue(Promise.resolve(true));

    await service.openIn({ id: 5, name: 'Acme' }, ['/users']);

    expect(tenantContext.selectTenantById).not.toHaveBeenCalled();
  });

  it('merges extra query params', async () => {
    (Object.getOwnPropertyDescriptor(tenantContext, 'currentTenantId')!.get as jasmine.Spy).and.returnValue(5);
    (Object.getOwnPropertyDescriptor(tenantContext, 'isAllCompanies')!.get as jasmine.Spy).and.returnValue(false);
    router.navigate.and.returnValue(Promise.resolve(true));

    await service.openIn({ id: 5, name: 'Acme' }, ['/users'], { tab: 'active' });

    expect(router.navigate).toHaveBeenCalledWith(['/users'], { queryParams: { tenantId: 5, tab: 'active' } });
  });
});
