import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable, of } from 'rxjs';
import { catchError, finalize, map, shareReplay, tap } from 'rxjs/operators';
import { AccessLevel, MyBanner, MyEntitlements, SubscriptionStatus } from './subscription.models';
import { SubscriptionApiService } from './subscription-api.service';
import { TenantContextService } from '../services/tenant-context.service';

/** Routes that stay open while a company has billing-only access. */
export const BILLING_ROUTE = '/settings/billing';
export const PAUSED_ROUTE = '/account/paused';
export const MODULE_LOCKED_ROUTE = '/account/module-locked';

/** True for the pages a blocked company may still open. */
export function isOpenWhileBlocked(url: string): boolean {
  const path = (url || '').split(/[?#]/)[0];
  return path === BILLING_ROUTE || path.startsWith(`${BILLING_ROUTE}/`)
    || path.startsWith('/account/') || path === '/profile' || path.startsWith('/profile/')
    || path.startsWith('/auth/');
}

/** Where a user of a blocked company is sent: the invoice for whoever can pay it, a notice for everybody else. */
export function blockedLanding(entitlements: Pick<MyEntitlements, 'isBillingUser'> | null): string {
  return entitlements?.isBillingUser ? BILLING_ROUTE : PAUSED_ROUTE;
}

/**
 * The one answer to "what may this user's company use right now". Loaded from
 * `GET /api/me/entitlements` when the shell starts, when the server says the entitlement
 * changed (SignalR `EntitlementsChanged`) and after any 402. Nothing here grants access: the
 * API enforces the same rules; the store only decides what the UI shows.
 */
@Injectable({ providedIn: 'root' })
export class EntitlementStore {
  private readonly api = inject(SubscriptionApiService);

  private readonly state = signal<MyEntitlements | null>(null);
  private readonly dismissedKey = signal<string | null>(readDismissed());
  private readonly lastReadFailed = signal(false);
  private inFlight$: Observable<MyEntitlements | null> | null = null;

  constructor() {
    // SG-06: when the company changes, forget the previous company's entitlement and reload.
    // Module locks, the subscription banner and read-only mode must follow the selected company.
    inject(TenantContextService).companyChanged$
      .pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => {
        this.clear();
        this.ensureLoaded().subscribe();
      });
  }

  readonly entitlements = this.state.asReadonly();
  readonly loaded = computed(() => this.state() !== null);
  /**
   * The last read failed and nothing is known: no answer is on its way until something reads it
   * again. A failed reload that has an earlier value keeps that value instead, so this stays false.
   */
  readonly loadFailed = computed(() => this.lastReadFailed() && this.state() === null);
  readonly status = computed<SubscriptionStatus | null>(() => this.state()?.status ?? null);
  readonly access = computed<AccessLevel>(() => this.state()?.accessLevel ?? 'Full');
  readonly isPlatformStaff = computed(() => this.state()?.isPlatformStaff ?? false);
  readonly isBillingUser = computed(() => this.state()?.isBillingUser ?? false);

  /** Writes are refused by the API; the UI disables its write buttons. */
  readonly readOnly = computed(() => !this.isPlatformStaff() && (this.state()?.readOnly ?? false));

  /** Billing-only or no access: only the billing pages are reachable. */
  readonly blocked = computed(() => {
    const access = this.access();
    return !this.isPlatformStaff() && (access === 'BillingOnly' || access === 'None');
  });

  /** The banner to show, or null when there is none or the user dismissed this one. */
  readonly banner = computed<MyBanner | null>(() => {
    const banner = this.state()?.banner ?? null;
    if (!banner) return null;
    if (banner.dismissible && this.dismissedKey() === bannerKey(this.state())) return null;
    return banner;
  });

  /** Loads once; later callers get the cached value. */
  ensureLoaded(): Observable<MyEntitlements | null> {
    const current = this.state();
    return current ? of(current) : this.refresh();
  }

  /** Reads the entitlement again. Concurrent callers share one request; a failure keeps the last value. */
  refresh(): Observable<MyEntitlements | null> {
    if (this.inFlight$) return this.inFlight$;
    this.lastReadFailed.set(false);
    this.inFlight$ = this.api.getMyEntitlements().pipe(
      tap(value => this.state.set(value)),
      map(value => value as MyEntitlements | null),
      catchError(() => {
        this.lastReadFailed.set(true);
        return of(this.state());
      }),
      finalize(() => { this.inFlight$ = null; }),
      shareReplay({ bufferSize: 1, refCount: false })
    );
    return this.inFlight$;
  }

  /** Forgets everything (sign-out, company switch). */
  clear(): void {
    this.state.set(null);
    this.lastReadFailed.set(false);
    this.inFlight$ = null;
  }

  /** Unknown yet → shown; the API still refuses what is not licensed. Platform staff see everything. */
  hasModule(code: string | null | undefined): boolean {
    const value = this.state();
    if (!code || !value || value.isPlatformStaff) return true;
    const wanted = code.trim().toUpperCase();
    return value.modules.some(m => m.toUpperCase() === wanted);
  }

  /**
   * Whether the API serves the module for the selected company. Unlike {@link hasModule} this
   * answers for platform staff too: their `modules` list is what the company is licensed for, and
   * the API refuses them a module outside it (402 MODULE_NOT_LICENSED). Unknown yet → true.
   */
  companyHasModule(code: string | null | undefined): boolean {
    const value = this.state();
    if (!code || !value) return true;
    const wanted = code.trim().toUpperCase();
    return value.modules.some(m => m.toUpperCase() === wanted);
  }

  dismissBanner(): void {
    const key = bannerKey(this.state());
    if (!key) return;
    this.dismissedKey.set(key);
    try { sessionStorage.setItem(DISMISSED_STORAGE_KEY, key); } catch { /* storage is optional */ }
  }
}

const DISMISSED_STORAGE_KEY = 'sg.subscription.banner.dismissed';

/** A dismissal lasts for this banner of this company in this browser session only. */
function bannerKey(value: MyEntitlements | null): string | null {
  return value?.banner ? `${value.tenantId}|${value.banner.code}|${value.banner.message}` : null;
}

function readDismissed(): string | null {
  try { return sessionStorage.getItem(DISMISSED_STORAGE_KEY); } catch { return null; }
}
