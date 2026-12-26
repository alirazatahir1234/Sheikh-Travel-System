import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { authErrorMessage } from './auth-error-message';

describe('authErrorMessage', () => {
  const fallback = 'Could not sign in.';

  it('prefers what the API said', () => {
    const err = new HttpErrorResponse({ status: 200, error: { success: false, message: ' Invalid email or password. ' } });

    expect(authErrorMessage(err, fallback)).toBe('Invalid email or password.');
  });

  it('reads the API message of a validation refusal', () => {
    const err = new HttpErrorResponse({ status: 400, error: { success: false, Message: 'Email is required.' } });

    expect(authErrorMessage(err, fallback)).toBe('Email is required.');
  });

  it('turns a rate limit into a wait, in seconds or minutes', () => {
    const limited = (retryAfter?: string) => new HttpErrorResponse({
      status: 429,
      headers: retryAfter == null ? undefined : new HttpHeaders({ 'Retry-After': retryAfter })
    });

    expect(authErrorMessage(limited(), fallback)).toBe('Too many attempts. Please wait a minute and try again.');
    expect(authErrorMessage(limited('1'), fallback)).toBe('Too many attempts. Please wait 1 second and try again.');
    expect(authErrorMessage(limited('17'), fallback)).toBe('Too many attempts. Please wait 17 seconds and try again.');
    expect(authErrorMessage(limited('60'), fallback)).toBe('Too many attempts. Please wait a minute and try again.');
    expect(authErrorMessage(limited('95'), fallback)).toBe('Too many attempts. Please wait 2 minutes and try again.');
    expect(authErrorMessage(limited('Wed, 21 Oct 2026 07:28:00 GMT'), fallback))
      .toBe('Too many attempts. Please wait a minute and try again.');
  });

  it('never shows the built-in "Http failure response for <api url>" text', () => {
    const url = 'https://api.example.test/api/auth/login';
    const cases = [
      new HttpErrorResponse({ status: 0, url, error: new ProgressEvent('error') }),
      new HttpErrorResponse({ status: 502, url, error: '<html>Bad Gateway</html>' }),
      new HttpErrorResponse({ status: 403, url, error: null })
    ];

    for (const err of cases) {
      const message = authErrorMessage(err, fallback);
      expect(message).not.toContain('Http failure');
      expect(message).not.toContain('api.example.test');
    }
    expect(authErrorMessage(cases[0], fallback)).toMatch(/Cannot reach the server/);
    expect(authErrorMessage(cases[1], fallback)).toMatch(/server could not handle the request/);
    expect(authErrorMessage(cases[2], fallback)).toBe(fallback);
  });

  it('keeps the text of an error that is not an HTTP failure', () => {
    expect(authErrorMessage(new Error('Authentication failed.'), fallback)).toBe('Authentication failed.');
    expect(authErrorMessage(null, fallback)).toBe(fallback);
  });
});
