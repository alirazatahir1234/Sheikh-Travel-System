import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { of, throwError } from 'rxjs';
import { ResetPasswordComponent } from './reset-password.component';
import { AuthService } from '../../../core/services/auth.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import {
  PASSWORD_DEFAULT_MIN_LENGTH,
  PASSWORD_MIN_LENGTH_FLOOR,
  PASSWORD_POLICY_HINTS
} from '../../../core/auth/password-policy';

/**
 * QA R3-SEC-04: the reset / forced first-sign-in page must state the API's real password rule
 * before the user submits. The API's default minimum is 8 (company policy), its floor is 6.
 */
describe('ResetPasswordComponent password rule', () => {
  let fixture: ComponentFixture<ResetPasswordComponent>;
  let component: ResetPasswordComponent;
  let auth: jasmine.SpyObj<AuthService>;
  let toast: jasmine.SpyObj<UiToastService>;
  let router: jasmine.SpyObj<Router>;

  beforeEach(() => {
    auth = jasmine.createSpyObj<AuthService>('AuthService', ['resetPassword']);
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['error', 'warning', 'success', 'info']);
    router = jasmine.createSpyObj<Router>('Router', ['navigate', 'getCurrentNavigation']);
    router.getCurrentNavigation.and.returnValue(null);

    TestBed.configureTestingModule({
      declarations: [ResetPasswordComponent],
      imports: [ReactiveFormsModule],
      providers: [
        { provide: AuthService, useValue: auth },
        { provide: UiToastService, useValue: toast },
        { provide: Router, useValue: router },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap({ token: 'reset-token' }) } } }
      ],
      schemas: [NO_ERRORS_SCHEMA]
    });
    fixture = TestBed.createComponent(ResetPasswordComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('shows the real rule: 8 by default, never fewer than 6, complexity, not the current one', () => {
    const rules: string = fixture.nativeElement.querySelector('#new-password-rules').textContent;

    expect(rules).toContain(`At least ${PASSWORD_DEFAULT_MIN_LENGTH} characters`);
    expect(rules).toContain(`never fewer than ${PASSWORD_MIN_LENGTH_FLOOR}`);
    expect(rules).toMatch(/upper-case letter, a lower-case letter, a number and a symbol/);
    expect(rules).toContain('Different from your current password');
    expect(fixture.nativeElement.querySelectorAll('#new-password-rules li').length)
      .toBe(PASSWORD_POLICY_HINTS.length);
    // The old page promised "Minimum 6 characters" while a default company requires 8.
    const input: HTMLInputElement = fixture.nativeElement.querySelector('#new-password');
    expect(input.placeholder).not.toMatch(/6 characters/);
    expect(input.getAttribute('aria-describedby')).toBe('new-password-rules');
  });

  it('the show/hide button reveals both the new password and its confirmation', () => {
    const field = (id: string): HTMLInputElement => fixture.nativeElement.querySelector(id);
    expect(field('#new-password').type).toBe('password');
    expect(field('#confirm-password').type).toBe('password');

    const toggle: HTMLButtonElement = fixture.nativeElement.querySelector('.stb-input-suffix-btn');
    expect(toggle.getAttribute('aria-label')).toBe('Show password');
    toggle.click();
    fixture.detectChanges();

    expect(field('#new-password').type).toBe('text');
    expect(field('#confirm-password').type).toBe('text');
    expect(toggle.getAttribute('aria-label')).toBe('Hide password');
  });

  it('the numbers in the hint are the API values', () => {
    expect(PASSWORD_MIN_LENGTH_FLOOR).toBe(6);
    expect(PASSWORD_DEFAULT_MIN_LENGTH).toBe(8);
  });

  it('does not block a password of the floor length: a company may have set its minimum to 6', () => {
    auth.resetPassword.and.returnValue(of({ success: true, message: 'Password updated.' }));
    component.form.setValue({ password: 'abc12!', confirm: 'abc12!' });

    component.submit();

    expect(auth.resetPassword).toHaveBeenCalledOnceWith('reset-token', 'abc12!');
  });

  it('shows the API refusal that names the exact minimum for the company', () => {
    const refusal = 'Password must be at least 8 characters.';
    auth.resetPassword.and.returnValue(throwError(() => new HttpErrorResponse({
      status: 200, statusText: refusal, error: { success: false, message: refusal }
    })));
    component.form.setValue({ password: 'abc12!', confirm: 'abc12!' });

    component.submit();

    expect(toast.error).toHaveBeenCalledOnceWith(refusal);
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('a rate limit on the reset call asks the user to wait', () => {
    auth.resetPassword.and.returnValue(throwError(() => new HttpErrorResponse({
      status: 429, statusText: 'Too Many Requests', error: null
    })));
    component.form.setValue({ password: 'abc12!xyz', confirm: 'abc12!xyz' });

    component.submit();

    expect(toast.error).toHaveBeenCalledOnceWith('Too many attempts. Please wait a minute and try again.');
  });
});
