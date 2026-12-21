import { TestBed } from '@angular/core/testing';
import { HttpClient, HttpContext, HTTP_INTERCEPTORS, provideHttpClient, withInterceptorsFromDi } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { AuthInterceptor } from './auth.interceptor';
import { AuthService } from '../services/auth.service';
import { COMPANY_INDEPENDENT, TenantContextService } from '../services/tenant-context.service';
import { environment } from '../../../environments/environment';
import { Subject, of } from 'rxjs';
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
