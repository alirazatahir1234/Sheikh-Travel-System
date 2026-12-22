import { Injectable, Injector } from '@angular/core';
import {
  HttpRequest, HttpHandler, HttpEvent, HttpInterceptor, HttpErrorResponse
} from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError, finalize, map, shareReplay, switchMap, takeUntil } from 'rxjs/operators';
import { AuthService } from '../services/auth.service';
import { environment } from '../../../environments/environment';
import { resolveTenantSlug } from '../utils/tenant-slug';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';
import {
  COMPANY_INDEPENDENT,
  TENANT_SCOPE_HEADER,
  TenantContextService
} from '../services/tenant-context.service';
import { AppConfigService } from '../services/app-config.service';
import { readSubscriptionProblem } from '../subscription/subscription.util';
import { SubscriptionProblemHandler } from '../subscription/subscription-problem.handler';
import { TENANT_SWITCHED_OFF_MESSAGE } from '../models/platform.model';

@Injectable()
export class AuthInterceptor implements HttpInterceptor {
  /** Shared in-flight refresh so concurrent 401s wait on one call (and fail together). */
  private refreshInFlight$: Observable<string> | null = null;
  private sessionEndedToastShown = false;

  constructor(
    private auth: AuthService,
    private injector: Injector,
    private tenantContext: TenantContextService,
    private config: AppConfigService) {}

  intercept(req: HttpRequest<unknown>, next: HttpHandler): Observable<HttpEvent<unknown>> {
    const token = this.auth.getToken();
    const headers: Record<string, string> = {};
    if (token) headers['Authorization'] = `Bearer ${token}`;
    let authReq = req;
    if (req.url.includes('/api')) {
      // Backend prefers JWT tenant_id; slug is for branding / unauthenticated fallback.
      headers['X-Tenant-Slug'] = resolveTenantSlug(environment.tenantSlug);
      // SG-06: interceptor is the only place that sets X-Tenant-Id (no explicit wins).
      const overrideId = this.tenantContext.overrideTenantId;
      let nextHeaders = req.headers;
      if (nextHeaders.has('X-Tenant-Id')) {
        nextHeaders = nextHeaders.delete('X-Tenant-Id');
      }
      if (overrideId != null) {
        headers['X-Tenant-Id'] = String(overrideId);
      }
      if (nextHeaders.has(TENANT_SCOPE_HEADER)) {
        nextHeaders = nextHeaders.delete(TENANT_SCOPE_HEADER);
      }
      // All companies is read-only: the API refuses company writes carrying this header.
      if (this.tenantContext.canUseSwitcher && this.tenantContext.isAllCompanies) {
        headers[TENANT_SCOPE_HEADER] = 'all';
      }
      // SG-54 cookie session: send the HttpOnly session cookies to our own API, with the
      // custom header the API requires on cookie-authenticated writes (CSRF guard).
      const cookieSession = this.config.authMode === 'cookie' && this.isOwnApi(req.url);
      if (cookieSession) headers['X-Requested-With'] = 'XMLHttpRequest';
      authReq = req.clone({
        headers: nextHeaders,
        setHeaders: headers,
        withCredentials: cookieSession || req.withCredentials
      });
    } else if (Object.keys(headers).length) {
      authReq = req.clone({ setHeaders: headers });
    }

    let sent = next.handle(authReq);
    if (req.url.includes('/api')) {
      // A GET still running when the company changes belongs to the previous company:
      // cancel it so its answer can never land on the new company's screen. Writes are
      // left alone — cancelling would not undo them on the server, only hide the result.
      if (this.isCancellableOnSwitch(req)) {
        sent = sent.pipe(takeUntil(this.tenantContext.companyChanged$));
      }
      const settled = this.tenantContext.trackRequest();
      sent = sent.pipe(finalize(settled));
    }

    return sent.pipe(
      catchError((error: HttpErrorResponse) => {
        if (error.status === 401 && !req.url.includes('/auth/')) {
          return this.handle401(authReq, next, error);
        }
        if (error.status === 402 || error.status === 403) {
          this.notifyBillingGateIfNeeded(error);
        }
        if (error.status === 409) {
          this.notifyCompanyRequiredIfNeeded(error);
        }
        return throwError(() => error);
      })
    );
  }

  private isCancellableOnSwitch(req: HttpRequest<unknown>): boolean {
    if (req.method !== 'GET' && req.method !== 'HEAD') return false;
    if (req.context.get(COMPANY_INDEPENDENT)) return false;
    return !req.url.includes('/auth/');
  }

  /** API refused a write because "All companies" is selected (code company_required). */
  private notifyCompanyRequiredIfNeeded(error: HttpErrorResponse): void {
    const body = error.error;
    if (!body || typeof body !== 'object') return;
    if (String((body as Record<string, unknown>)['code'] ?? '') !== 'company_required') return;
    try {
      this.injector.get(UiToastService).warning(
        String((body as Record<string, unknown>)['message'] ?? '')
          || 'Pick a company before making changes. All companies is read-only.');
    } catch {
      /* toast optional */
    }
  }

  private notifyBillingGateIfNeeded(error: HttpErrorResponse): void {
    // A 402 from the subscription rules names its case in `code`; the handler decides by that.
    const problem = readSubscriptionProblem(error);
    if (problem) {
      try {
        this.injector.get(SubscriptionProblemHandler).handle(problem);
      } catch {
        /* handler optional */
      }
      return;
    }

    const body = error.error;
    const code = body && typeof body === 'object'
      ? String((body as Record<string, unknown>)['code'] ?? '')
      : '';
    const message = body && typeof body === 'object'
      ? String((body as Record<string, unknown>)['message'] ?? '')
      : '';

    if (error.status === 402
      || code === 'tenant_deactivated'
      || code === 'subscription_expired'
      || /overdue|expired|deactivated|payment/i.test(message)) {
      try {
        const toast = this.injector.get(UiToastService);
        toast.warning(
          message || (error.status === 402
            ? 'Subscription payment required. Premium modules are locked.'
            : code === 'tenant_deactivated'
              ? TENANT_SWITCHED_OFF_MESSAGE
              : 'Account access is restricted. Contact SheikhGo billing.')
        );
      } catch {
        /* toast optional */
      }
    }

    if (code === 'tenant_deactivated' || code === 'subscription_expired') {
      this.auth.logout();
    }
  }

  private handle401(
    req: HttpRequest<unknown>,
    next: HttpHandler,
    originalError: HttpErrorResponse
  ): Observable<HttpEvent<unknown>> {
    if (!this.refreshInFlight$) {
      this.refreshInFlight$ = this.auth.refreshToken().pipe(
        map(res => res.accessToken),
        catchError(err => {
          // Only a refusal ends the session. A refresh that could not be asked at all
          // (offline, timeout, rate limit, server fault) says nothing about the session:
          // the user stays signed in and the next request asks again.
          if (this.isRefreshRefused(err)) {
            this.notifySessionEndedIfNeeded(originalError, err);
            this.auth.logout();
          }
          return throwError(() => err);
        }),
        finalize(() => {
          this.refreshInFlight$ = null;
        }),
        shareReplay({ bufferSize: 1, refCount: false })
      );
    }

    return this.refreshInFlight$.pipe(
      switchMap(accessToken =>
        // Cookie session: there is no token to attach; the refreshed cookie rides along.
        next.handle(accessToken ? this.withBearerToken(req, accessToken) : req).pipe(
          catchError((retryError: HttpErrorResponse) => {
            // Post-refresh 401 means the session is still invalid — do not leave the user in-app.
            if (retryError.status === 401) {
              this.notifySessionEndedIfNeeded(originalError, retryError);
              this.auth.logout();
            }
            return throwError(() => retryError);
          })
        )
      )
    );
  }

  /**
   * True when the API answered the refresh and said no (token invalid, expired or revoked,
   * CSRF refusal, company blocked), or its reply could not be used as a session. False when
   * the call failed in transit or on the server: status 0 (network / timeout), 408, 429
   * (the auth rate limit also counts refreshes) and every 5xx.
   */
  private isRefreshRefused(err: unknown): boolean {
    if (!(err instanceof HttpErrorResponse)) return true;
    const status = err.status;
    return !(status === 0 || status === 408 || status === 429 || status >= 500);
  }

  private notifySessionEndedIfNeeded(
    accessError: HttpErrorResponse,
    refreshError: unknown
  ): void {
    if (this.sessionEndedToastShown) return;
    const superseded =
      this.isSessionSuperseded(accessError)
      || this.isSessionSuperseded(refreshError);
    if (!superseded) return;

    this.sessionEndedToastShown = true;
    try {
      const toast = this.injector.get(UiToastService);
      // Legacy kick-oldest header (no longer issued on new logins).
      toast.warning('Your session is no longer valid. Please log in again.');
    } catch {
      /* toast optional */
    }
  }

  private isSessionSuperseded(err: unknown): boolean {
    if (err instanceof HttpErrorResponse) {
      const header = err.headers?.get('X-Session-Ended')
        || err.headers?.get('x-session-ended');
      if (header === 'superseded') return true;
      const body = err.error;
      if (body && typeof body === 'object') {
        const msg = String((body as Record<string, unknown>)['message'] ?? '');
        if (msg.toLowerCase().includes('another login')) return true;
      }
    }
    return false;
  }

  /** Our API only — never send session cookies to another host whose URL happens to contain /api. */
  private isOwnApi(url: string): boolean {
    return url.startsWith(environment.apiUrl) || url.startsWith('/api');
  }

  private withBearerToken(req: HttpRequest<unknown>, accessToken: string): HttpRequest<unknown> {
    return req.clone({
      setHeaders: {
        Authorization: `Bearer ${accessToken}`
      }
    });
  }
}
