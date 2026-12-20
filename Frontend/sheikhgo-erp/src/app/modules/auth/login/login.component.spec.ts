import { FormBuilder } from '@angular/forms';
import { Router } from '@angular/router';
import { throwError } from 'rxjs';
import { LoginComponent } from './login.component';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TENANT_SWITCHED_OFF_MESSAGE } from '../../../core/models/platform.model';

describe('LoginComponent refused sign-in messages', () => {
  function create(errorBody: Record<string, unknown>) {
    const auth = jasmine.createSpyObj('AuthService', ['isLoggedIn', 'login', 'getHomeRoute']);
    auth.isLoggedIn.and.returnValue(false);
    auth.login.and.returnValue(throwError(() => ({ status: 403, error: errorBody })));
    const toast = jasmine.createSpyObj('UiToastService', ['error', 'warning', 'info', 'success']);
    const router = jasmine.createSpyObj('Router', ['navigate']);
    const component = new LoginComponent(
      new FormBuilder(),
      auth as unknown as AuthService,
      {} as PlatformService,
      router as unknown as Router,
      toast as unknown as UiToastService);
    component.rememberMe = false;
    component.form.setValue({ email: 'driver@example.test', password: 'not-a-real-one' });
    return { component, toast };
  }

  it('tenant_deactivated with no message shows the switched-off text, not billing', () => {
    const { component, toast } = create({ code: 'tenant_deactivated' });

    component.submit();

    expect(component.serverError).toBe(TENANT_SWITCHED_OFF_MESSAGE);
    expect(component.serverError).not.toMatch(/billing|subscription/i);
    expect(toast.error).toHaveBeenCalledWith(TENANT_SWITCHED_OFF_MESSAGE);
  });

  it('a subscription block with no message keeps the billing text', () => {
    const { component } = create({ code: 'SUBSCRIPTION_SUSPENDED' });

    component.submit();

    expect(component.serverError).toMatch(/billing/i);
  });

  it('the server message wins when it sends one', () => {
    const { component } = create({ code: 'tenant_deactivated', message: 'Server says so.' });

    component.submit();

    expect(component.serverError).toBe('Server says so.');
  });
});
