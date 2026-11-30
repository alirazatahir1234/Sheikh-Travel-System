import { Component, OnDestroy, OnInit } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, combineLatest, distinctUntilChanged, forkJoin, map, of, startWith, Subject, switchMap, takeUntil } from 'rxjs';
import { PlatformService } from '../../../core/services/platform.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { UiConfirmService } from '../../../shared/components/ui/confirm-dialog/ui-confirm.service';
import {
  Branch,
  BranchStatus,
  Department,
  branchStatusLabel,
  normalizeBranch,
  normalizeBranchStatus
} from '../../../core/models/platform.model';
import { apiErrorMessage } from '../../../core/utils/api-error.util';

type StatusTab = 'all' | 'active' | 'inactive';

@Component({
  standalone: false,
  selector: 'app-branch-list',
  templateUrl: './branch-list.component.html',
  styleUrls: ['./branch-list.component.scss']
})
export class BranchListComponent implements OnInit, OnDestroy {
  loading = true;
  branches: Branch[] = [];
  departments: Department[] = [];
  /** Company whose branches are shown. From ?tenantId= or the global header context. */
  tenantId: number | null = null;
  /** Platform user with "All companies" / nothing picked: branches are per company, so ask. */
  needsCompany = false;
  busyId: number | null = null;

  search = '';
  statusTab: StatusTab = 'all';
  typeFilter = 'all';

  readonly branchStatusLabel = branchStatusLabel;
  readonly BranchStatus = BranchStatus;

  private readonly destroy$ = new Subject<void>();
  private readonly reload$ = new Subject<void>();

  constructor(
    private platform: PlatformService,
    private router: Router,
    private route: ActivatedRoute,
    private toast: UiToastService,
    private confirm: UiConfirmService,
    private tenantContext: TenantContextService
  ) {}

  ngOnInit(): void {
    // A ?tenantId= deep link (from Company 360 / Companies) becomes the global context,
    // so the header switcher and this page always agree.
    this.route.queryParamMap.pipe(
      map(p => Number(p.get('tenantId'))),
      distinctUntilChanged(),
      takeUntil(this.destroy$)
    ).subscribe(id => {
      if (Number.isFinite(id) && id > 0 && this.tenantContext.canUseSwitcher
          && (this.tenantContext.currentTenantId !== id || this.tenantContext.isAllCompanies)) {
        this.tenantContext.selectTenantById(id);
      }
    });

    combineLatest([
      this.tenantContext.tenantId$.pipe(distinctUntilChanged()),
      this.tenantContext.isAllCompanies$.pipe(distinctUntilChanged())
    ]).pipe(
      switchMap(() => this.reload$.pipe(startWith(undefined))),
      switchMap(() => {
        const switcher = this.tenantContext.canUseSwitcher;
        this.needsCompany = switcher && !this.tenantContext.hasConcreteTenant;
        this.tenantId = switcher ? this.tenantContext.currentTenantId : null;
        if (this.needsCompany) {
          this.loading = false;
          return of({ branches: [] as Branch[], departments: [] as Department[] });
        }
        this.loading = true;
        const id = this.tenantId;
        return forkJoin({
          branches: (id != null ? this.platform.getBranchesForTenant(id) : this.platform.getBranches()).pipe(
            catchError(err => {
              this.toast.error(apiErrorMessage(err, 'Failed to load branches.'));
              return of([] as Branch[]);
            })
          ),
          departments: (id != null ? this.platform.getDepartmentsForTenant(id) : this.platform.getDepartments()).pipe(
            catchError(() => of([] as Department[]))
          )
        });
      }),
      takeUntil(this.destroy$)
    ).subscribe(({ branches, departments }) => {
      this.branches = (branches ?? []).map(normalizeBranch);
      this.departments = departments ?? [];
      this.loading = false;
    });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  load(): void {
    this.reload$.next();
  }

  // ---------- derived ----------

  get companyName(): string | null {
    return this.tenantContext.currentTenant?.name ?? null;
  }

  get activeCount(): number {
    return this.branches.filter(b => b.isActive).length;
  }

  get cityCount(): number {
    return new Set(this.branches.map(b => (b.city ?? '').trim().toLowerCase()).filter(Boolean)).size;
  }

  get withoutManager(): number {
    return this.branches.filter(b => !b.branchManagerName?.trim()).length;
  }

  get typeOptions(): string[] {
    return [...new Set(this.branches.map(b => b.branchType?.trim()).filter((t): t is string => !!t))].sort();
  }

  tabCount(tab: StatusTab): number {
    if (tab === 'all') return this.branches.length;
    return this.branches.filter(b => (tab === 'active') === b.isActive).length;
  }

  get filtered(): Branch[] {
    const q = this.search.trim().toLowerCase();
    return this.branches.filter(b => {
      if (this.statusTab === 'active' && !b.isActive) return false;
      if (this.statusTab === 'inactive' && b.isActive) return false;
      if (this.typeFilter !== 'all' && (b.branchType ?? '') !== this.typeFilter) return false;
      if (!q) return true;
      return [b.name, b.branchCode, b.city, b.country, b.branchManagerName, b.address]
        .filter(Boolean).join(' ').toLowerCase().includes(q);
    });
  }

  get hasActiveFilters(): boolean {
    return !!this.search.trim() || this.typeFilter !== 'all' || this.statusTab !== 'all';
  }

  clearFilters(): void {
    this.search = '';
    this.typeFilter = 'all';
    this.statusTab = 'all';
  }

  departmentCount(branchId: number): number {
    return this.departments.filter(d => d.branchId === branchId).length;
  }

  parentName(b: Branch): string | null {
    if (b.parentBranchId == null) return null;
    return this.branches.find(x => x.id === b.parentBranchId)?.name ?? null;
  }

  location(b: Branch): string {
    return [b.city, b.country].filter(Boolean).join(', ') || '—';
  }

  // ---------- actions ----------

  add(): void {
    void this.router.navigate(
      ['/platform/branches/new'],
      this.tenantId != null ? { queryParams: { tenantId: this.tenantId } } : undefined
    );
  }

  edit(branch: Branch): void {
    void this.router.navigate(
      ['/platform/branches', branch.id, 'edit'],
      this.tenantId != null ? { queryParams: { tenantId: this.tenantId } } : undefined
    );
  }

  openHierarchy(): void {
    void this.router.navigate(['/platform/organization-designer'],
      this.tenantId != null ? { queryParams: { tenantId: this.tenantId } } : undefined);
  }

  statusClass(status: BranchStatus | string | number): string {
    switch (normalizeBranchStatus(status)) {
      case BranchStatus.Active: return 'oc-pill--ok';
      case BranchStatus.Maintenance: return 'oc-pill--warn';
      case BranchStatus.Closed: return 'oc-pill--danger';
      default: return 'oc-pill--muted';
    }
  }

  async remove(branch: Branch): Promise<void> {
    if (this.busyId != null) return;
    const depts = this.departmentCount(branch.id);
    const children = this.branches.filter(b => b.parentBranchId === branch.id).length;
    const impact = [
      depts ? `${depts} department(s) will become unassigned` : '',
      children ? `${children} sub-branch(es) lose their parent` : ''
    ].filter(Boolean).join(' and ');
    const ok = await this.confirm.confirmDelete(
      `Delete branch "${branch.name}" (${branch.branchCode})? ${impact ? impact + '. ' : ''}This cannot be undone.`,
      'Delete branch'
    );
    if (!ok) return;

    this.busyId = branch.id;
    const req = this.tenantId != null
      ? this.platform.deleteBranchForTenant(this.tenantId, branch.id)
      : this.platform.deleteBranch(branch.id);

    req.pipe(takeUntil(this.destroy$)).subscribe({
      next: () => {
        this.busyId = null;
        this.toast.success('Branch deleted.');
        this.load();
      },
      error: (err) => {
        this.busyId = null;
        this.toast.error(apiErrorMessage(err, 'Delete failed.'));
      }
    });
  }
}
