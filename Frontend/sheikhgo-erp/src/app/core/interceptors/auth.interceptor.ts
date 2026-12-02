import { Injectable, Injector } from '@angular/core';
import {
  HttpRequest, HttpHandler, HttpEvent, HttpInterceptor, HttpErrorResponse
} from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError, finalize, map, shareReplay, switchMap } from 'rxjs/operators';
import { AuthService } from '../services/auth.service';
import { environment } from '../../../environments/environment';
import { resolveTenantSlug } from '../utils/tenant-slug';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';
import { TenantContextService } from '../services/tenant-context.service';
import { AppConfigService } from '../services/app-config.service';
import { readSubscriptionProblem } from '../subscription/subscription.util';
import { SubscriptionProblemHandler } from '../subscription/subscription-problem.handler';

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

    return next.handle(authReq).pipe(
      catchError((error: HttpErrorResponse) => {
        // Support session: never refresh — that would carry on as the operator.
        if (error.status === 401 && this.auth.acting) {
          this.auth.endActing();
          return throwError(() => error);
        }
        if (error.status === 401 && !req.url.includes('/auth/')) {
          return this.handle401(authReq, next, error);
        }
        if (error.status === 402 || error.status === 403) {
          this.notifyBillingGateIfNeeded(error);
        }
        return throwError(() => error);
      })
    );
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
          this.notifySessionEndedIfNeeded(originalError, err);
          // Refresh failed → session is over; clear auth and go to login.
          this.auth.logout();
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
