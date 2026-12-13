import { Injectable, inject } from '@angular/core';
import { HttpContextToken } from '@angular/common/http';
import { BehaviorSubject, Observable } from 'rxjs';
import { distinctUntilChanged, skip } from 'rxjs/operators';
import { AuthService } from './auth.service';
import { SwitchableTenant, Tenant } from '../models/platform.model';

/**
 * Mark a GET whose answer is the same for every company (lookups, branding, the company list).
 * Such requests are not cancelled on a company switch — they often feed shareReplay caches
 * that would otherwise be left completed with no value.
 */
export const COMPANY_INDEPENDENT = new HttpContextToken<boolean>(() => false);

/** Header telling the API the user picked "All companies" (read-only): it refuses company writes. */
export const TENANT_SCOPE_HEADER = 'X-Tenant-Scope';

const STORAGE_KEY = 'selectedTenantId';
const ALL_SENTINEL = 'all';
/** How long the sync bar waits for the rebuilt page to start a request before giving up. */
const SYNC_IDLE_MS = 3000;

/**
 * Single global tenant context for the ERP (SG-06).
 *
 * Platform users with Platform.Tenants.View / DataRead see the header switcher.
 * - Concrete tenant → interceptor sends X-Tenant-Id
 * - All companies → interceptor omits X-Tenant-Id; write screens must block
 * - Unset → omit header; screens must show pick-a-company (never silently use JWT home)
 *
 * Ordinary tenant users: no switcher; interceptor sends no override.
 */
@Injectable({
  providedIn: 'root'
})
export class TenantContextService {
  private readonly auth = inject(AuthService);

  private readonly selectedTenantId$ = new BehaviorSubject<number | null>(this.loadIdFromStorage());
  private readonly selectedTenant$ = new BehaviorSubject<Tenant | null>(null);
  private readonly allCompanies$ = new BehaviorSubject<boolean>(this.loadAllFromStorage());
  /** 'all' | '<id>' | '' — emitted once per switch, after the id/All/tenant subjects are settled. */
  private readonly key$ = new BehaviorSubject<string>(this.computeKey());
  private readonly syncingSubject = new BehaviorSubject<boolean>(false);
  /** Requests started since the last switch that are still running (sync bar). */
  private pendingSinceSwitch = 0;
  private switchGeneration = 0;
  private syncWindowOpen = false;
  private syncIdleTimer: ReturnType<typeof setTimeout> | null = null;

  /**
   * Current company context as one value ('all', a tenant id, or '' when unset).
   * Replays the current value to new subscribers; emits again only when it changes.
   */
  readonly contextKey$: Observable<string> = this.key$.pipe(distinctUntilChanged());

  /**
   * Fires once per company switch (never on subscribe). The shell rebuilds the open page on it,
   * the interceptor cancels the previous company's in-flight GETs, and root caches reset.
   */
  readonly companyChanged$: Observable<string> = this.contextKey$.pipe(skip(1));

  /** True while the page rebuilt by a switch is still loading the new company's data. */
  readonly syncing$: Observable<boolean> = this.syncingSubject.pipe(distinctUntilChanged());

  get tenantId$(): Observable<number | null> {
    return this.selectedTenantId$.asObservable();
  }

  get tenant$(): Observable<Tenant | null> {
    return this.selectedTenant$.asObservable();
  }

  get isAllCompanies$(): Observable<boolean> {
    return this.allCompanies$.asObservable();
  }

  get contextKey(): string {
    return this.key$.value;
  }

  get currentTenantId(): number | null {
    return this.selectedTenantId$.value;
  }

  get currentTenant(): Tenant | null {
    return this.selectedTenant$.value;
  }

  get isAllCompanies(): boolean {
    return this.allCompanies$.value;
  }

  /** True when a concrete company is selected (not All, not unset). */
  get hasConcreteTenant(): boolean {
    return this.currentTenantId != null && !this.isAllCompanies;
  }

  /** Write / create screens require a concrete tenant when the switcher is available. */
  get canMutate(): boolean {
    if (!this.canUseSwitcher) return true;
    return this.hasConcreteTenant;
  }

  /**
   * Platform act-as permission. Prefer View; DataRead also unlocks the switcher
   * for read-oriented platform roles.
   */
  get canUseSwitcher(): boolean {
    return this.auth.hasPermission('Platform.Tenants.View')
      || this.auth.hasPermission('Platform.Tenants.DataRead');
  }

  /**
   * Value for auth.interceptor only. Null → do not send X-Tenant-Id
   * (All / unset / non-switcher users).
   */
  get overrideTenantId(): number | null {
    if (!this.canUseSwitcher) return null;
    if (this.isAllCompanies) return null;
    return this.currentTenantId;
  }

  selectTenant(tenant: Tenant | null): void {
    if (!tenant) {
      this.clearSelectionKeepSwitcher();
      return;
    }
    this.allCompanies$.next(false);
    this.selectedTenantId$.next(tenant.id);
    this.selectedTenant$.next(tenant);
    this.saveToStorage(tenant.id);
    this.emitKey();
  }

  selectTenantById(id: number | null): void {
    if (id == null) {
      this.clearSelectionKeepSwitcher();
      return;
    }
    this.allCompanies$.next(false);
    this.selectedTenantId$.next(id);
    if (this.selectedTenant$.value?.id !== id) {
      this.selectedTenant$.next(null);
    }
    this.saveToStorage(id);
    this.emitKey();
  }

  selectAll(): void {
    this.allCompanies$.next(true);
    this.selectedTenantId$.next(null);
    this.selectedTenant$.next(null);
    this.saveAllToStorage();
    this.emitKey();
  }

  setTenantDetails(tenant: Tenant): void {
    if (tenant.id === this.selectedTenantId$.value && !this.isAllCompanies) {
      this.selectedTenant$.next(tenant);
    }
  }

  /** Apply a switchable-list row (hydrates name/status). */
  selectSwitchable(row: SwitchableTenant): void {
    this.selectTenant(this.toTenant(row));
  }

  /** Clear selection and All mode (logout / exit act-as). */
  clear(): void {
    this.selectedTenantId$.next(null);
    this.selectedTenant$.next(null);
    this.allCompanies$.next(false);
    localStorage.removeItem(STORAGE_KEY);
    this.emitKey();
  }

  /**
   * Interceptor hook: counts an /api request toward the post-switch sync bar.
   * Returns the callback to run when the request settles. Requests outside the
   * window right after a switch are not counted.
   */
  trackRequest(): () => void {
    if (!this.syncWindowOpen) return () => {};
    const generation = this.switchGeneration;
    this.pendingSinceSwitch++;
    this.clearSyncIdleTimer();
    this.syncingSubject.next(true);
    let done = false;
    return () => {
      if (done || generation !== this.switchGeneration) return;
      done = true;
      this.pendingSinceSwitch = Math.max(0, this.pendingSinceSwitch - 1);
      if (this.pendingSinceSwitch === 0) this.closeSyncWindow();
    };
  }

  private emitKey(): void {
    const next = this.computeKey();
    if (next === this.key$.value) return;
    this.switchGeneration++;
    this.pendingSinceSwitch = 0;
    this.syncWindowOpen = true;
    this.syncingSubject.next(false);
    this.clearSyncIdleTimer();
    this.syncIdleTimer = setTimeout(() => {
      if (this.pendingSinceSwitch === 0) this.closeSyncWindow();
    }, SYNC_IDLE_MS);
    this.key$.next(next);
  }

  private closeSyncWindow(): void {
    this.syncWindowOpen = false;
    this.clearSyncIdleTimer();
    this.syncingSubject.next(false);
  }

  private clearSyncIdleTimer(): void {
    if (this.syncIdleTimer != null) {
      clearTimeout(this.syncIdleTimer);
      this.syncIdleTimer = null;
    }
  }

  private computeKey(): string {
    if (this.allCompanies$?.value) return ALL_SENTINEL;
    const id = this.selectedTenantId$?.value;
    return id == null ? '' : String(id);
  }

  private clearSelectionKeepSwitcher(): void {
    this.allCompanies$.next(false);
    this.selectedTenantId$.next(null);
    this.selectedTenant$.next(null);
    localStorage.removeItem(STORAGE_KEY);
    this.emitKey();
  }

  private loadIdFromStorage(): number | null {
    const stored = localStorage.getItem(STORAGE_KEY);
    if (!stored || stored === ALL_SENTINEL) return null;
    const parsed = parseInt(stored, 10);
    return Number.isFinite(parsed) ? parsed : null;
  }

  private loadAllFromStorage(): boolean {
    return localStorage.getItem(STORAGE_KEY) === ALL_SENTINEL;
  }

  private saveToStorage(id: number): void {
    localStorage.setItem(STORAGE_KEY, String(id));
  }

  private saveAllToStorage(): void {
    localStorage.setItem(STORAGE_KEY, ALL_SENTINEL);
  }

  private toTenant(row: SwitchableTenant): Tenant {
    return {
      id: row.id,
      name: row.name,
      slug: row.slug,
      code: row.code,
      isActive: row.isActive,
      status: row.status,
      subscriptionStatus: row.subscriptionStatus,
      branchCount: 0,
      departmentCount: 0,
      roleCount: 0,
      createdAt: '',
      activeUserCount: 0,
      activeVehicleCount: 0
    };
  }
}

/** @deprecated Use TenantContextService (SG-06). */
export { TenantContextService as PlatformTenantContextService };
