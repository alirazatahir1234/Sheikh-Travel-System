import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { HTTP_INTERCEPTORS, HttpClient } from '@angular/common/http';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { Router } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AuthInterceptor } from '../interceptors/auth.interceptor';
import { AppConfigService } from '../services/app-config.service';
import { AuthService } from '../services/auth.service';
import { TenantContextService } from '../services/tenant-context.service';
import { ActingSession, LOAD_PAGE, actingSession, forgetActingSession, storeActingSession } from './acting-session';

const KEYS = ['access_token', 'refresh_token', 'current_user', 'home_route', 'selectedTenantId'];

function session(minutes = 30): ActingSession {
  return {
    token: 'acting-token',
    expiresAtUtc: new Date(Date.now() + minutes * 60_000).toISOString(),
    tenantName: 'Fleet Co',
    returnUrl: '/platform/tenants/7',
    user: {
      accessToken: '', refreshToken: '', fullName: 'Viewed User', roles: ['TENANT_ADMIN'],
      permissions: ['Vehicle.View'], userId: 55, tenantId: 7
    }
  };
}

describe('Act as: support session in this tab', () => {
  let pages: string[];
  let http: HttpTestingController;

  function setUp(): void {
    TestBed.configureTestingModule({
      imports: [HttpClientTestingModule],
      providers: [
        { provide: AppConfigService, useValue: { authMode: 'cookie' } },
        { provide: Router, useValue: { navigateByUrl: () => Promise.resolve(true) } },
        { provide: LOAD_PAGE, useValue: (url: string) => pages.push(url) },
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }
      ]
    });
    http = TestBed.inject(HttpTestingController);
  }

  beforeEach(() => {
    pages = [];
    KEYS.forEach(k => localStorage.removeItem(k));
    localStorage.setItem('current_user', JSON.stringify({ fullName: 'Operator', roles: ['SUPER_ADMIN'], permissions: ['Platform.Tenants.View'] }));
    localStorage.setItem('selectedTenantId', '12');
    sessionStorage.clear();
    forgetActingSession();
  });

  afterEach(() => {
    KEYS.forEach(k => localStorage.removeItem(k));
    sessionStorage.clear();
    forgetActingSession();
  });

  it('shows the viewed user, not the operator, and keeps the operator’s sign-in untouched', () => {
    storeActingSession(session());
    setUp();
    const auth = TestBed.inject(AuthService);

    expect(auth.getCurrentUser()?.fullName).toBe('Viewed User');
    expect(auth.hasPermission('Platform.Tenants.View')).toBeFalse();
    expect(TestBed.inject(TenantContextService).currentTenantId).toBeNull();
    auth.persistSession({ ...session().user, fullName: 'Overwrite' });
    expect(localStorage.getItem('current_user')).toContain('Operator');
  });

  it('sends the acting token and no company override', () => {
    storeActingSession(session());
    setUp();

    TestBed.inject(HttpClient).get(`${environment.apiUrl}/vehicles`).subscribe();
    const req = http.expectOne(`${environment.apiUrl}/vehicles`);

    expect(req.request.headers.get('Authorization')).toBe('Bearer acting-token');
    expect(req.request.headers.has('X-Tenant-Id')).toBeFalse();
    req.flush([]);
  });

  it('leaves on a 401 without ever refreshing, and stays acting until the page reloads', fakeAsync(() => {
    storeActingSession(session());
    setUp();
    let failed = false;

    TestBed.inject(HttpClient).get(`${environment.apiUrl}/vehicles`).subscribe({ error: () => (failed = true) });
    http.expectOne(`${environment.apiUrl}/vehicles`).flush({}, { status: 401, statusText: 'Unauthorized' });

    http.expectNone(`${environment.apiUrl}/auth/refresh-token`);
    const stop = http.expectOne(`${environment.apiUrl}/impersonation/stop`);
    expect(pages).toEqual([]);
    stop.flush({}, { status: 401, statusText: 'Unauthorized' });
    tick();

    expect(failed).toBeTrue();
    expect(pages).toEqual(['/platform/tenants/7']);
    expect(sessionStorage.getItem('sg_acting_session')).toBeNull();
    // Requests still in flight on this page must not fall back to the operator.
    expect(TestBed.inject(AuthService).getToken()).toBe('acting-token');
  }));

  it('treats sign-out as “Exit”', fakeAsync(() => {
    storeActingSession(session());
    setUp();

    TestBed.inject(AuthService).logout();
    http.expectNone(`${environment.apiUrl}/auth/logout`);
    http.expectOne(`${environment.apiUrl}/impersonation/stop`).flush({});
    tick();

    expect(pages).toEqual(['/platform/tenants/7']);
    expect(localStorage.getItem('current_user')).toContain('Operator');
  }));

  it('forgets a session that ran out before the page loaded', () => {
    storeActingSession(session(-1));

    expect(actingSession()).toBeNull();
    expect(sessionStorage.getItem('sg_acting_session')).toBeNull();
  });
});
