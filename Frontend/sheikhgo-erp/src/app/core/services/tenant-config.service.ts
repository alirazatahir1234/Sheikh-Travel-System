import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, of } from 'rxjs';
import { catchError, shareReplay, tap } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { COMPANY_INDEPENDENT } from './tenant-context.service';
import { persistTenantSlug, resolveTenantSlug } from '../utils/tenant-slug';

export interface TenantBranding {
  id: number;
  name: string;
  slug: string;
  enabledModules: string[];
  /** Company IANA timezone from TenantBranding.TimeZone when set. */
  timeZone?: string | null;
  /** Zone to display company times in: timeZone when valid, else the platform default (Asia/Karachi). */
  effectiveTimeZone?: string | null;
}

const MODULE_ROUTE_MAP: Record<string, string> = {
  dashboard: '/dashboard',
  bookings: '/bookings',
  trips: '/trips',
  vehicles: '/vehicles',
  drivers: '/drivers',
  customers: '/customers',
  routes: '/routes',
  'fuel-logs': '/fuel-logs',
  maintenance: '/maintenance',
  'gps-tracking': '/gps-tracking',
  payments: '/payments',
  invoices: '/invoices',
  settlements: '/settlements',
  'driver-wallets': '/driver-wallets',
  reports: '/reports',
  'driver-allowance-rules': '/driver-allowance-rules',
  users: '/users',
  'audit-logs': '/platform/audit-center',
  /** Premium SheikhGo AI Assistant (TenantModuleCatalog code AI / legacy key ai). */
  ai: '/ai',
  /** TravelNexus (TenantModuleCatalog code TRAVEL_AGENCY). */
  'travel-agency': '/travel'
};

@Injectable({ providedIn: 'root' })
export class TenantConfigService {
  private readonly http = inject(HttpClient);
  private branding$?: Observable<TenantBranding | null>;

  /**
   * Load branding (timezone, enabled modules, slug). Cached with shareReplay so callers share the
   * result. Pass `force = true` on a company switch to bust the cache and re-fetch.
   */
  loadBranding(force?: boolean): Observable<TenantBranding | null> {
    if (force) this.branding$ = undefined;
    if (!this.branding$) {
      this.branding$ = this.http
        .get<TenantBranding>(`${environment.apiUrl}/tenants/branding`, {
          headers: { 'X-Tenant-Slug': resolveTenantSlug(environment.tenantSlug) },
          // Cached for the session (shareReplay) — must not be cancelled by a company switch.
          context: new HttpContext().set(COMPANY_INDEPENDENT, true)
        })
        .pipe(
          tap(b => {
            if (b?.slug) persistTenantSlug(b.slug);
          }),
          catchError(() => of(null)),
          shareReplay(1)
        );
    }
    return this.branding$;
  }

  isRouteEnabled(route: string, modules: string[]): boolean {
    if (!modules?.length) return true;
    const key = Object.entries(MODULE_ROUTE_MAP).find(([, path]) => path === route)?.[0];
    return !key || modules.includes(key);
  }
}
