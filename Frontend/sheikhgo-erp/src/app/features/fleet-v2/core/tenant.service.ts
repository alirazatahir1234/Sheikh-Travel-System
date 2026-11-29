import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { Observable, combineLatest, distinctUntilChanged, map, of, skip } from 'rxjs';
import { TenantContextService } from '../../../core/services/tenant-context.service';

/**
 * Fleet-v2 view of the ERP's ONE global TenantContextService (CLAUDE.md: no page-local company picker).
 * The ERP auth interceptor already sends X-Tenant-Id from TenantContextService; this class only exposes
 * it as signals the redesigned screens use, and bumps `version` on every switch so pages re-fetch.
 */
@Injectable({ providedIn: 'root' })
export class TenantService {
  private readonly ctx = inject(TenantContextService);

  private readonly id = toSignal(this.ctx.tenantId$, { initialValue: this.ctx.currentTenantId });
  private readonly all = toSignal(this.ctx.isAllCompanies$, { initialValue: this.ctx.isAllCompanies });
  private readonly branchFilter = signal<number[]>([]);

  /** Selected company, or 'all' for All companies. null = the signed-in user's own company. */
  readonly tenantId = computed<number | 'all' | null>(() => (this.all() ? 'all' : this.id()));
  readonly branchIds = this.branchFilter.asReadonly();
  readonly isAllCompanies = computed(() => this.all());
  /** Bumps after every company switch (and when a page asks for a refresh). */
  readonly version = signal(0);
  /** All companies, or a platform user with no concrete company yet → screens are read-only. */
  readonly readOnly = computed(() => (this.all(), this.id(), !this.ctx.canMutate));
  /** Platform user who has not picked a concrete company → fleet screens ask them to pick one. */
  readonly needsCompanyPick = computed(() => (this.all(), this.id(), this.ctx.canUseSwitcher && !this.ctx.hasConcreteTenant));
  readonly canSwitch = this.ctx.canUseSwitcher;

  constructor() {
    combineLatest([this.ctx.tenantId$, this.ctx.isAllCompanies$])
      .pipe(map(([id, all]) => `${all ? 'all' : id ?? ''}`), distinctUntilChanged(), skip(1), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => this.version.update((v) => v + 1));
  }

  /** For API calls that take an explicit tenant (SUPER_ADMIN act-as); null = JWT home company. */
  scopeId(): number | null { return this.ctx.overrideTenantId; }

  headerValue(): string | null {
    const t = this.tenantId();
    return t === null ? null : String(t);
  }

  /** Switch company through the global context (null = All companies). Branch filter is client-side only. */
  switch(tenantId: number | null, branchIds: number[] = []): Observable<unknown> {
    if (tenantId == null) this.ctx.selectAll();
    else this.ctx.selectTenantById(tenantId);
    this.branchFilter.set(branchIds);
    return of(true);
  }

  setBranches(ids: number[]): void { this.branchFilter.set(ids); this.version.update((v) => v + 1); }
}
