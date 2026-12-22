import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { FormBuilder } from '@angular/forms';
import { Meta } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { LoginComponent } from './login.component';
import { LoginFormCardComponent } from './components/login-form-card/login-form-card.component';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TENANT_SWITCHED_OFF_MESSAGE } from '../../../core/models/platform.model';

const EMAIL = 'driver@example.test';

function createLogin(options: { loginResult?: Observable<unknown>; rememberedEmail?: string | null } = {}) {
  const auth = jasmine.createSpyObj('AuthService', [
    'isLoggedIn', 'login', 'getHomeRoute', 'setHomeRoute', 'applySecuritySessionPolicy',
    'getRememberedEmail', 'setRememberedEmail'
  ]);
  auth.isLoggedIn.and.returnValue(false);
  auth.getHomeRoute.and.returnValue('/dashboard');
  auth.getRememberedEmail.and.returnValue(options.rememberedEmail ?? null);
  auth.login.and.returnValue(options.loginResult ?? of({ fullName: 'Test User' }));
  const platform = jasmine.createSpyObj('PlatformService', ['getMyWorkspace', 'getMySecuritySummary']);
  platform.getMyWorkspace.and.returnValue(of(null));
  platform.getMySecuritySummary.and.returnValue(of(null));
  const toast = jasmine.createSpyObj('UiToastService', ['error', 'warning', 'info', 'success']);
  const router = jasmine.createSpyObj('Router', ['navigate']);
  const meta = jasmine.createSpyObj('Meta', ['updateTag']);
  const component = new LoginComponent(
    new FormBuilder(),
    auth as unknown as AuthService,
    platform as unknown as PlatformService,
    router as unknown as Router,
    toast as unknown as UiToastService,
    meta as unknown as Meta);
  return { component, auth, toast, router };
}

describe('LoginComponent refused sign-in messages', () => {
  function create(errorBody: Record<string, unknown>) {
    const { component, toast } = createLogin({
      loginResult: throwError(() => ({ status: 403, error: errorBody }))
    });
    component.rememberMe = false;
    component.form.setValue({ email: EMAIL, password: 'not-a-real-one' });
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

/** QA R3-SEC-03 / R3-UX-06: what a person reads when the API limits or cannot be reached. */
describe('LoginComponent rate limit, lockout and outage messages', () => {
  const url = 'https://api.example.test/api/auth/login';

  function submitWith(error: unknown) {
    const created = createLogin({ loginResult: throwError(() => error) });
    created.component.form.setValue({ email: EMAIL, password: 'not-a-real-one' });
    created.component.submit();
    return created;
  }

  it('HTTP 429 says to wait, not "Http failure response for https://…"', () => {
    const { component, toast } = submitWith(
      new HttpErrorResponse({ status: 429, statusText: 'Too Many Requests', url, error: null }));

    expect(component.serverError).toBe('Too many attempts. Please wait a minute and try again.');
    expect(component.serverError).not.toContain('Http failure');
    expect(component.serverError).not.toContain('api.example.test');
    expect(toast.error).toHaveBeenCalledWith('Too many attempts. Please wait a minute and try again.');
    expect(component.loading).toBeFalse();
  });

  it('HTTP 429 uses Retry-After when the browser may read it', () => {
    const { component } = submitWith(new HttpErrorResponse({
      status: 429, statusText: 'Too Many Requests', url, error: null,
      headers: new HttpHeaders({ 'Retry-After': '42' })
    }));

    expect(component.serverError).toBe('Too many attempts. Please wait 42 seconds and try again.');
  });

  it('an unreachable API says so without naming the API address', () => {
    const { component } = submitWith(
      new HttpErrorResponse({ status: 0, statusText: 'Unknown Error', url, error: new ProgressEvent('error') }));

    expect(component.serverError).toBe('Cannot reach the server. Check your internet connection and try again.');
  });

  it('a locked account shows the wait the API states', () => {
    const locked = 'Too many failed sign-in attempts. This account is locked for about 15 minutes. '
      + 'Try again later, or reset your password.';
    // The API answers 200 with success:false; the envelope interceptor turns it into this error.
    const { component } = submitWith(
      new HttpErrorResponse({ status: 200, statusText: locked, url, error: { success: false, message: locked } }));

    expect(component.serverError).toBe(locked);
  });
});

/** QA R3-SEC-05 / R3-SEC-06: "Remember me" is the user's choice, and so is the stored email. */
describe('LoginComponent Remember me', () => {
  it('is unticked with an empty email for a first-time visitor', () => {
    const { component } = createLogin();

    component.ngOnInit();

    expect(component.rememberMe).toBeFalse();
    expect(component.form.value.email).toBe('');
    expect(new LoginFormCardComponent().rememberMe).toBeFalse();
  });

  it('comes back ticked, with the email, for a user who asked to be remembered', () => {
    const { component } = createLogin({ rememberedEmail: EMAIL });

    component.ngOnInit();

    expect(component.rememberMe).toBeTrue();
    expect(component.form.value.email).toBe(EMAIL);
  });

  it('stores the email only after a successful sign-in with the box ticked', () => {
    const { component, auth, router } = createLogin();
    component.rememberMe = true;
    component.form.setValue({ email: EMAIL, password: 'not-a-real-one' });

    component.submit();

    expect(auth.setRememberedEmail).toHaveBeenCalledOnceWith(EMAIL);
    expect(router.navigate).toHaveBeenCalledWith(['/dashboard']);
  });

  it('stores nothing when the sign-in fails, even with the box ticked', () => {
    const { component, auth } = createLogin({
      loginResult: throwError(() => ({ status: 200, error: { success: false, message: 'Invalid email or password.' } }))
    });
    component.rememberMe = true;
    component.form.setValue({ email: EMAIL, password: 'not-a-real-one' });

    component.submit();

    expect(auth.setRememberedEmail).not.toHaveBeenCalled();
  });

  it('forgets a remembered email when the user signs in with the box unticked', () => {
    const { component, auth } = createLogin({ rememberedEmail: EMAIL });
    component.ngOnInit();
    component.rememberMe = false;
    component.form.setValue({ email: EMAIL, password: 'not-a-real-one' });

    component.submit();

    expect(auth.setRememberedEmail).toHaveBeenCalledOnceWith(null);
  });
});
