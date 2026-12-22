import { TestBed } from '@angular/core/testing';
import { HttpClient, HttpContext, HttpErrorResponse, HTTP_INTERCEPTORS, provideHttpClient, withInterceptorsFromDi } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { AuthInterceptor } from './auth.interceptor';
import { AuthService } from '../services/auth.service';
import { COMPANY_INDEPENDENT, TenantContextService } from '../services/tenant-context.service';
import { environment } from '../../../environments/environment';
import { Subject, of, throwError } from 'rxjs';
import { LoginResponse } from '../models/auth.model';
import { AppConfigService } from '../services/app-config.service';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';
import { TENANT_SWITCHED_OFF_MESSAGE } from '../models/platform.model';

describe('AuthInterceptor X-Tenant-Id (SG-06)', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let tenantContext: jasmine.SpyObj<TenantContextService>;
  let auth: jasmine.SpyObj<AuthService>;

  beforeEach(() => {
    tenantContext = jasmine.createSpyObj('TenantContextService', ['trackRequest'], {
      overrideTenantId: null as number | null,
      companyChanged$: new Subject<string>()
    });
    tenantContext.trackRequest.and.returnValue(() => {});
    auth = jasmine.createSpyObj('AuthService', ['getToken', 'logout', 'refreshToken']);
    auth.getToken.and.returnValue('tok');

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptorsFromDi()),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: auth },
        { provide: TenantContextService, useValue: tenantContext },
        { provide: Injector, useValue: TestBed },
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }
      ]
    });

    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('sets X-Tenant-Id from TenantContextService when override is set', () => {
    Object.defineProperty(tenantContext, 'overrideTenantId', { get: () => 42 });
    http.get(`${environment.apiUrl}/vehicles`).subscribe();
    const req = httpMock.expectOne(`${environment.apiUrl}/vehicles`);
    expect(req.request.headers.get('X-Tenant-Id')).toBe('42');
    req.flush([]);
  });

  it('omits X-Tenant-Id in All / unset mode', () => {
    Object.defineProperty(tenantContext, 'overrideTenantId', { get: () => null });
    http.get(`${environment.apiUrl}/vehicles`).subscribe();
    const req = httpMock.expectOne(`${environment.apiUrl}/vehicles`);
    expect(req.request.headers.has('X-Tenant-Id')).toBeFalse();
    req.flush([]);
  });

  it('strips caller-supplied X-Tenant-Id so interceptor is the only source', () => {
    Object.defineProperty(tenantContext, 'overrideTenantId', { get: () => 9 });
    http.get(`${environment.apiUrl}/vehicles`, {
      headers: { 'X-Tenant-Id': '999' }
    }).subscribe();
    const req = httpMock.expectOne(`${environment.apiUrl}/vehicles`);
    expect(req.request.headers.get('X-Tenant-Id')).toBe('9');
    req.flush([]);
  });
});

describe('AuthInterceptor cookie session (SG-54)', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let auth: jasmine.SpyObj<AuthService>;

  function setup(authMode: 'cookie' | 'bearer', token: string | null): void {
    auth = jasmine.createSpyObj('AuthService', ['getToken', 'logout', 'refreshToken']);
    auth.getToken.and.returnValue(token);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptorsFromDi()),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: auth },
        { provide: TenantContextService, useValue: { overrideTenantId: null, companyChanged$: new Subject<string>(), trackRequest: () => () => {} } },
        { provide: AppConfigService, useValue: { authMode } },
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }
      ]
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  }

  afterEach(() => httpMock.verify());

  it('sends cookies and the CSRF header, and no Authorization header', () => {
    setup('cookie', null);

    http.post(`${environment.apiUrl}/vehicles`, {}).subscribe();

    const req = httpMock.expectOne(`${environment.apiUrl}/vehicles`);
    expect(req.request.withCredentials).toBeTrue();
    expect(req.request.headers.get('X-Requested-With')).toBe('XMLHttpRequest');
    expect(req.request.headers.has('Authorization')).toBeFalse();
    req.flush({});
  });

  it('never sends session cookies to another host whose URL contains /api', () => {
    setup('cookie', null);

    http.get('https://maps.example.com/maps/api/geocode').subscribe();

    const req = httpMock.expectOne('https://maps.example.com/maps/api/geocode');
    expect(req.request.withCredentials).toBeFalse();
    expect(req.request.headers.has('X-Requested-With')).toBeFalse();
    req.flush({});
  });

  it('retries after a refresh without attaching an empty bearer token', () => {
    setup('cookie', null);
    auth.refreshToken.and.returnValue(of({ accessToken: '', refreshToken: '' } as LoginResponse));

    http.get(`${environment.apiUrl}/vehicles`).subscribe();
    httpMock.expectOne(`${environment.apiUrl}/vehicles`).flush(null, { status: 401, statusText: 'Unauthorized' });

    const retry = httpMock.expectOne(`${environment.apiUrl}/vehicles`);
    expect(retry.request.headers.has('Authorization')).toBeFalse();
    expect(retry.request.withCredentials).toBeTrue();
    retry.flush([]);
  });

  it('bearer mode is unchanged: Authorization header, no credentials', () => {
    setup('bearer', 'tok');

    http.get(`${environment.apiUrl}/vehicles`).subscribe();

    const req = httpMock.expectOne(`${environment.apiUrl}/vehicles`);
    expect(req.request.headers.get('Authorization')).toBe('Bearer tok');
    expect(req.request.withCredentials).toBeFalse();
    expect(req.request.headers.has('X-Requested-With')).toBeFalse();
    req.flush([]);
  });
});

/** SG-06: company switch — stale answers never land, All companies is read-only on the wire. */
describe('AuthInterceptor company switch (SG-06)', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let switched$: Subject<string>;
  let ctx: { overrideTenantId: number | null; canUseSwitcher: boolean; isAllCompanies: boolean;
    companyChanged$: Subject<string>; trackRequest: jasmine.Spy };
  let settled: jasmine.Spy;

  beforeEach(() => {
    switched$ = new Subject<string>();
    settled = jasmine.createSpy('settled');
    ctx = {
      overrideTenantId: 5,
      canUseSwitcher: true,
      isAllCompanies: false,
      companyChanged$: switched$,
      trackRequest: jasmine.createSpy('trackRequest').and.returnValue(settled)
    };
    const auth = jasmine.createSpyObj('AuthService', ['getToken', 'logout', 'refreshToken']);
    auth.getToken.and.returnValue('tok');
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptorsFromDi()),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: auth },
        { provide: TenantContextService, useValue: ctx },
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }
      ]
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('cancels a GET still running when the company changes, so its answer is dropped', () => {
    const received: unknown[] = [];
    http.get(`${environment.apiUrl}/trips`).subscribe(r => received.push(r));
    const req = httpMock.expectOne(`${environment.apiUrl}/trips`);

    switched$.next('6');

    expect(req.cancelled).toBeTrue();
    expect(received).toEqual([]);
    expect(settled).toHaveBeenCalled();
  });

  it('does not cancel a write when the company changes', () => {
    const received: unknown[] = [];
    http.post(`${environment.apiUrl}/trips`, {}).subscribe(r => received.push(r));
    const req = httpMock.expectOne(`${environment.apiUrl}/trips`);

    switched$.next('6');

    expect(req.cancelled).toBeFalse();
    req.flush({ ok: true });
    expect(received.length).toBe(1);
  });

  it('keeps a company-independent GET (shared caches) alive across a switch', () => {
    http.get(`${environment.apiUrl}/lookup/countries`, {
      context: new HttpContext().set(COMPANY_INDEPENDENT, true)
    }).subscribe();
    const req = httpMock.expectOne(`${environment.apiUrl}/lookup/countries`);

    switched$.next('6');

    expect(req.cancelled).toBeFalse();
    req.flush([]);
  });

  it('a GET sent after the switch is not cancelled by that earlier switch', () => {
    switched$.next('6');
    const received: unknown[] = [];
    http.get(`${environment.apiUrl}/trips`).subscribe(r => received.push(r));
    const req = httpMock.expectOne(`${environment.apiUrl}/trips`);
    req.flush([1]);
    expect(received).toEqual([[1]]);
  });

  it('marks All companies requests with X-Tenant-Scope: all', () => {
    ctx.overrideTenantId = null;
    ctx.isAllCompanies = true;
    http.get(`${environment.apiUrl}/trips`).subscribe();
    const req = httpMock.expectOne(`${environment.apiUrl}/trips`);
    expect(req.request.headers.get('X-Tenant-Scope')).toBe('all');
    expect(req.request.headers.has('X-Tenant-Id')).toBeFalse();
    req.flush([]);
  });

  it('never sends X-Tenant-Scope for a concrete company, even if a caller set it', () => {
    http.get(`${environment.apiUrl}/trips`, { headers: { 'X-Tenant-Scope': 'all' } }).subscribe();
    const req = httpMock.expectOne(`${environment.apiUrl}/trips`);
    expect(req.request.headers.has('X-Tenant-Scope')).toBeFalse();
    expect(req.request.headers.get('X-Tenant-Id')).toBe('5');
    req.flush([]);
  });

  it('counts every API request toward the post-switch sync bar', () => {
    http.get(`${environment.apiUrl}/trips`).subscribe();
    const req = httpMock.expectOne(`${environment.apiUrl}/trips`);
    expect(ctx.trackRequest).toHaveBeenCalledTimes(1);
    expect(settled).not.toHaveBeenCalled();
    req.flush([]);
    expect(settled).toHaveBeenCalled();
  });
});

describe('AuthInterceptor switched-off company (M7)', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let auth: jasmine.SpyObj<AuthService>;
  let toast: jasmine.SpyObj<UiToastService>;

  beforeEach(() => {
    auth = jasmine.createSpyObj('AuthService', ['getToken', 'logout', 'refreshToken']);
    auth.getToken.and.returnValue('tok');
    toast = jasmine.createSpyObj('UiToastService', ['warning', 'error', 'info', 'success']);
    const tenantContext = jasmine.createSpyObj('TenantContextService', ['trackRequest'], {
      overrideTenantId: null as number | null,
      companyChanged$: new Subject<string>()
    });
    tenantContext.trackRequest.and.returnValue(() => {});
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptorsFromDi()),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: auth },
        { provide: TenantContextService, useValue: tenantContext },
        { provide: UiToastService, useValue: toast },
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }
      ]
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('403 tenant_deactivated without a message: switched-off text, no billing, and signs out', () => {
    http.get(`${environment.apiUrl}/vehicles`).subscribe({ error: () => {} });
    httpMock.expectOne(`${environment.apiUrl}/vehicles`)
      .flush({ code: 'tenant_deactivated' }, { status: 403, statusText: 'Forbidden' });

    expect(toast.warning).toHaveBeenCalledWith(TENANT_SWITCHED_OFF_MESSAGE);
    expect(toast.warning.calls.mostRecent().args[0]).not.toMatch(/billing/i);
    expect(auth.logout).toHaveBeenCalled();
  });

  it('402 without a message still talks about payment', () => {
    http.get(`${environment.apiUrl}/vehicles`).subscribe({ error: () => {} });
    httpMock.expectOne(`${environment.apiUrl}/vehicles`)
      .flush({}, { status: 402, statusText: 'Payment Required' });

    expect(toast.warning.calls.mostRecent().args[0]).toMatch(/payment/i);
  });
});

/**
 * QA R3-SEC-01: after a hard reload the first API calls answer 401 (the access token ran out)
 * and the session is renewed by one refresh call. One failed refresh used to sign the user
 * out whatever the reason, so a network blip or a 503 at that moment ended the session.
 */
describe('AuthInterceptor refresh failure', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let auth: jasmine.SpyObj<AuthService>;
  const url = `${environment.apiUrl}/vehicles`;

  beforeEach(() => {
    auth = jasmine.createSpyObj('AuthService', ['getToken', 'logout', 'refreshToken']);
    auth.getToken.and.returnValue('expired-token');
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptorsFromDi()),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: auth },
        { provide: TenantContextService, useValue: { overrideTenantId: null, companyChanged$: new Subject<string>(), trackRequest: () => () => {} } },
        { provide: AppConfigService, useValue: { authMode: 'bearer' } },
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }
      ]
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  /** Sends a GET that the API answers 401, and returns the error the caller ends up with. */
  function callAnswered401(): { error: () => HttpErrorResponse | Error | null } {
    let received: HttpErrorResponse | Error | null = null;
    http.get(url).subscribe({ error: e => (received = e) });
    httpMock.expectOne(url).flush(null, { status: 401, statusText: 'Unauthorized' });
    return { error: () => received };
  }

  const transient: Array<[string, number]> = [
    ['the network is down or the call timed out', 0],
    ['the request timed out on the server', 408],
    ['the auth rate limit answered', 429],
    ['the API had a fault', 500],
    ['the API was restarting', 503]
  ];
  transient.forEach(([when, status]) => {
    it(`keeps the user signed in when the refresh fails because ${when} (${status})`, () => {
      auth.refreshToken.and.returnValue(throwError(() => new HttpErrorResponse({ status })));

      const call = callAnswered401();

      expect(auth.logout).not.toHaveBeenCalled();
      // The caller sees the refresh failure, not a 401: nothing downstream may read it as "signed out".
      expect((call.error() as HttpErrorResponse).status).toBe(status);
    });
  });

  it('asks again on the next request after a refresh that failed in transit', () => {
    auth.refreshToken.and.returnValue(throwError(() => new HttpErrorResponse({ status: 0 })));
    callAnswered401();
    auth.refreshToken.and.returnValue(of({ accessToken: 'fresh-token', refreshToken: 'r2' } as LoginResponse));

    let body: unknown = null;
    http.get(url).subscribe(b => (body = b));
    httpMock.expectOne(url).flush(null, { status: 401, statusText: 'Unauthorized' });
    const retried = httpMock.expectOne(url);
    expect(retried.request.headers.get('Authorization')).toBe('Bearer fresh-token');
    retried.flush([{ id: 1 }]);

    expect(body).toEqual([{ id: 1 }]);
    expect(auth.refreshToken).toHaveBeenCalledTimes(2);
    expect(auth.logout).not.toHaveBeenCalled();
  });

  it('signs out when the API refuses the refresh with 401', () => {
    auth.refreshToken.and.returnValue(throwError(() => new HttpErrorResponse({ status: 401 })));

    callAnswered401();

    expect(auth.logout).toHaveBeenCalledTimes(1);
  });

  it('signs out when the API answers the refresh with success:false (session no longer valid)', () => {
    // The API replies 200 with success:false; the envelope interceptor turns that into this error.
    auth.refreshToken.and.returnValue(throwError(() => new HttpErrorResponse({
      status: 200,
      error: { success: false, message: 'Session is no longer valid. Please log in again.' }
    })));

    callAnswered401();

    expect(auth.logout).toHaveBeenCalledTimes(1);
  });

  it('signs out when the refresh reply cannot be used as a session', () => {
    auth.refreshToken.and.returnValue(throwError(() => new Error('Authentication failed.')));

    callAnswered401();

    expect(auth.logout).toHaveBeenCalledTimes(1);
  });

  it('a 5xx on an ordinary call never signs the user out', () => {
    let received: HttpErrorResponse | null = null;
    http.get(url).subscribe({ error: e => (received = e) });
    httpMock.expectOne(url).flush(null, { status: 503, statusText: 'Service Unavailable' });

    expect(auth.refreshToken).not.toHaveBeenCalled();
    expect(auth.logout).not.toHaveBeenCalled();
    expect(received!.status).toBe(503);
  });
});
