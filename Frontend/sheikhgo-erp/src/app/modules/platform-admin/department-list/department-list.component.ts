import { Component, OnDestroy, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, ValidationErrors, Validators } from '@angular/forms';
import { catchError, combineLatest, distinctUntilChanged, forkJoin, map, Observable, of, startWith, Subject, switchMap, takeUntil } from 'rxjs';
import { ActivatedRoute } from '@angular/router';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { UiConfirmService } from '../../../shared/components/ui/confirm-dialog/ui-confirm.service';
import { PlatformService } from '../../../core/services/platform.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { UserService } from '../../../core/services/user.service';
import { Branch, Department, normalizeBranch } from '../../../core/models/platform.model';
import { apiErrorMessage } from '../../../core/utils/api-error.util';

type DeptStatusFilter = 'all' | 'active' | 'inactive';
/** 'all' | 'none' (not linked to a branch) | branch id as string */
type BranchFilter = string;

interface ManagerOption {
  id: number;
  fullName: string;
  isActive: boolean;
}

/** Reject null/empty/whitespace-only names (API also trims). */
function requiredTrimmed(control: AbstractControl): ValidationErrors | null {
  return String(control.value ?? '').trim() ? null : { required: true };
}

@Component({
  standalone: false,
  selector: 'app-department-list',
  templateUrl: './department-list.component.html',
  styleUrls: ['./department-list.component.scss']
})
export class DepartmentListComponent implements OnInit, OnDestroy {
  loading = true;
  saving = false;
  /** Row id with an in-flight activate/deactivate or delete. */
  busyId: number | null = null;
  /** When set, the drawer updates this department instead of creating. */
  editingId: number | null = null;
  drawerOpen = false;
  /** Platform user without a concrete company picked in the header. */
  needsCompany = false;
  /** Concrete company for tenant-scoped endpoints (null for ordinary tenant users). */
  tenantId: number | null = null;

  managers: ManagerOption[] = [];
  departments: Department[] = [];
  branches: Branch[] = [];

  search = '';
  status: DeptStatusFilter = 'all';
  branchFilter: BranchFilter = 'all';

  readonly form;

  private readonly destroy$ = new Subject<void>();
  private readonly reload$ = new Subject<void>();

  constructor(
    private fb: FormBuilder,
    private platform: PlatformService,
    private userService: UserService,
    private toast: UiToastService,
    private confirm: UiConfirmService,
    private tenantContext: TenantContextService,
    private route: ActivatedRoute
  ) {
    this.form = this.fb.group({
      name: ['', [requiredTrimmed, Validators.maxLength(100)]],
      branchId: [null as number | null],
      departmentHeadUserId: [null as number | null]
    });
  }

  ngOnInit(): void {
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
          return of(null);
        }
        this.loading = true;
        const id = this.tenantId;
        return forkJoin({
          departments: (id != null ? this.platform.getDepartmentsForTenant(id) : this.platform.getDepartments()).pipe(
            catchError(err => {
              this.toast.error(apiErrorMessage(err, 'Failed to load departments.'));
              return of([] as Department[]);
            })
          ),
          branches: (id != null ? this.platform.getBranchesForTenant(id) : this.platform.getBranches()).pipe(
            catchError(() => of([] as Branch[]))
          ),
          // Head picker: active users of this company only (tenant header / tenantId scoped).
          users: this.userService.getAll(1, 500, id).pipe(
            map(res => res.items),
            catchError(() => of([]))
          )
        });
      }),
      takeUntil(this.destroy$)
    ).subscribe(result => {
      if (result) {
        this.departments = result.departments ?? [];
        this.branches = (result.branches ?? []).map(normalizeBranch);
        this.managers = result.users
          .filter(u => u.isActive)
          .map(u => ({ id: u.id, fullName: u.fullName, isActive: u.isActive }))
          .sort((a, b) => a.fullName.localeCompare(b.fullName));
      } else {
        this.departments = [];
        this.branches = [];
        this.managers = [];
      }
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

  /** Branch assignment needs the tenant-scoped endpoints (platform users with a concrete company). */
  get canAssignBranch(): boolean {
    return this.tenantId != null;
  }

  get isEditing(): boolean {
    return this.editingId != null;
  }

  get activeCount(): number {
    return this.departments.filter(d => d.isActive).length;
  }

  get unassignedCount(): number {
    return this.departments.filter(d => d.branchId == null).length;
  }

  get withoutHeadCount(): number {
    return this.departments.filter(d => !d.departmentHeadName?.trim()).length;
  }

  get staffTotal(): number {
    return this.departments.reduce((sum, d) => sum + (d.staffCount ?? 0), 0);
  }

  get addedThisMonth(): number {
    const now = new Date();
    return this.departments.filter(d => {
      const created = new Date(d.createdAt);
      return created.getMonth() === now.getMonth() && created.getFullYear() === now.getFullYear();
    }).length;
  }

  tabCount(tab: DeptStatusFilter): number {
    if (tab === 'all') return this.departments.length;
    return this.departments.filter(d => (tab === 'active') === d.isActive).length;
  }

  get filtered(): Department[] {
    const q = this.search.trim().toLowerCase();
    return this.departments.filter(d => {
      if (this.status === 'active' && !d.isActive) return false;
      if (this.status === 'inactive' && d.isActive) return false;
      if (this.branchFilter === 'none' && d.branchId != null) return false;
      if (this.branchFilter !== 'all' && this.branchFilter !== 'none' && String(d.branchId) !== this.branchFilter) return false;
      if (!q) return true;
      return `${d.name} ${d.departmentHeadName ?? ''} ${this.branchName(d.branchId) ?? ''}`.toLowerCase().includes(q);
    });
  }

  get hasActiveFilters(): boolean {
    return this.status !== 'all' || this.branchFilter !== 'all' || !!this.search.trim();
  }

  clearFilters(): void {
    this.search = '';
    this.status = 'all';
    this.branchFilter = 'all';
  }

  branchName(id: number | null | undefined): string | null {
    if (id == null) return null;
    return this.branches.find(b => b.id === id)?.name ?? null;
  }

  // ---------- drawer form ----------

  openCreate(): void {
    this.editingId = null;
    this.form.reset({ name: '', branchId: null, departmentHeadUserId: null });
    this.drawerOpen = true;
  }

  startEdit(dept: Department): void {
    this.editingId = dept.id;
    this.form.reset({
      name: dept.name,
      branchId: dept.branchId ?? null,
      departmentHeadUserId: dept.departmentHeadUserId ?? null
    });
    // Keep the current head selectable even if inactive / outside the first user page.
    if (dept.departmentHeadUserId != null && !this.managers.some(u => u.id === dept.departmentHeadUserId)) {
      this.managers = [
        ...this.managers,
        { id: dept.departmentHeadUserId, fullName: dept.departmentHeadName || `User #${dept.departmentHeadUserId}`, isActive: false }
      ];
    }
    this.drawerOpen = true;
  }

  closeDrawer(): void {
    this.drawerOpen = false;
    this.editingId = null;
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    if (this.saving) return;

    const v = this.form.getRawValue();
    const name = v.name!.trim();
    const head = v.departmentHeadUserId ?? null;
    const branchId = this.canAssignBranch ? (v.branchId ?? null) : undefined;
    const existing = this.editingId != null ? this.departments.find(d => d.id === this.editingId) : null;

    if (this.editingId != null && !existing) {
      this.closeDrawer();
      this.toast.error('Department no longer exists. Refresh and try again.');
      return;
    }

    const req: Observable<unknown> = this.tenantId != null
      ? (existing
        ? this.platform.updateDepartmentForTenant(this.tenantId, existing.id, { name, departmentHeadUserId: head, branchId }, existing.isActive)
        : this.platform.createDepartmentForTenant(this.tenantId, { name, departmentHeadUserId: head, branchId }))
      : (existing
        ? this.platform.updateDepartment(existing.id, { name, departmentHeadUserId: head }, existing.isActive)
        : this.platform.createDepartment({ name, departmentHeadUserId: head }));

    this.saving = true;
    req.subscribe({
      next: () => {
        this.saving = false;
        this.toast.success(existing ? 'Department updated.' : 'Department created.');
        this.closeDrawer();
        this.load();
      },
      error: (err: unknown) => {
        this.saving = false;
        this.toast.error(apiErrorMessage(err, existing ? 'Update failed.' : 'Create failed.'));
      }
    });
  }

  // ---------- row actions ----------

  async toggleActive(dept: Department): Promise<void> {
    if (this.busyId != null) return;
    if (dept.isActive && dept.staffCount > 0) {
      const ok = await this.confirm.open({
        variant: 'warning',
        title: `Deactivate ${dept.name}?`,
        message: `${dept.staffCount} staff member(s) stay assigned but the department is hidden from pickers.`,
        confirmText: 'Deactivate'
      });
      if (!ok) return;
    }
    this.busyId = dept.id;
    const payload = { name: dept.name, departmentHeadUserId: dept.departmentHeadUserId ?? null };
    const req = this.tenantId != null
      ? this.platform.updateDepartmentForTenant(this.tenantId, dept.id, { ...payload, branchId: dept.branchId ?? null }, !dept.isActive)
      : this.platform.updateDepartment(dept.id, payload, !dept.isActive);
    req.subscribe({
      next: () => {
        dept.isActive = !dept.isActive;
        this.departments = [...this.departments];
        this.busyId = null;
        this.toast.success(dept.isActive ? 'Department activated.' : 'Department deactivated.');
      },
      error: (err) => {
        this.busyId = null;
        this.toast.error(apiErrorMessage(err, 'Update failed.'));
      }
    });
  }

  async remove(dept: Department): Promise<void> {
    if (this.busyId != null) return;
    const ok = await this.confirm.confirmDelete(
      dept.staffCount > 0
        ? `Delete "${dept.name}"? ${dept.staffCount} staff member(s) will lose their department. This cannot be undone.`
        : `Delete "${dept.name}"? This cannot be undone.`,
      'Delete department'
    );
    if (!ok) return;
    this.busyId = dept.id;
    const req = this.tenantId != null
      ? this.platform.deleteDepartmentForTenant(this.tenantId, dept.id)
      : this.platform.deleteDepartment(dept.id);
    req.subscribe({
      next: () => {
        if (this.editingId === dept.id) this.closeDrawer();
        this.busyId = null;
        this.toast.success('Department deleted.');
        this.load();
      },
      error: (err) => {
        this.busyId = null;
        this.toast.error(apiErrorMessage(err, 'Delete failed.'));
      }
    });
  }

  managerLabel(u: ManagerOption): string {
    return u.isActive ? u.fullName : `${u.fullName} (inactive)`;
  }

  initials(name: string): string {
    return name.split(/\s+/).slice(0, 2).map(w => w[0]?.toUpperCase() ?? '').join('') || '?';
  }

  avatarColor(name: string): string {
    const palette = ['#0F766E', '#0D6B64', '#1B7F75', '#115E59', '#0E7490', '#155E75'];
    let hash = 0;
    for (let i = 0; i < name.length; i++) hash = name.charCodeAt(i) + ((hash << 5) - hash);
    return palette[Math.abs(hash) % palette.length];
  }
}
