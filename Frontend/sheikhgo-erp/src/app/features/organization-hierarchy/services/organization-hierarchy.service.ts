import { Injectable, inject, signal, computed } from '@angular/core';
import { Observable, forkJoin, of, catchError, tap, map, switchMap, distinctUntilChanged } from 'rxjs';
import { toObservable, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { UserService } from '../../../core/services/user.service';
import { User as ApiUser } from '../../../core/models/user.model';
import { PlatformService } from '../../../core/services/platform.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import {
  OrganizationTree as BackendOrgTree,
  OrganizationBranch as BackendBranch,
  OrganizationDepartment as BackendDepartment,
  Tenant as BackendTenant,
  TenantDetail,
} from '../../../core/models/platform.model';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import {
  Tenant,
  Branch,
  Department,
  OrganizationNode,
  AuditLog,
  UserPreview,
  User,
  StructuralLineage,
  PendingChange,
  TabItem,
  BranchStatus,
} from '../models/organization.models';

export type BranchHealth = 'Healthy' | 'NoManager' | 'NoDepartments' | 'Inactive';

export interface TenantOverviewStats {
  branchCount: number;
  departmentCount: number;
  userCount: number;
  vehicleCount: number;
  driverCount: number;
  gpsDeviceCount: number;
  isPlaceholder: {
    driverCount: boolean;
    gpsDeviceCount: boolean;
  };
}

@Injectable({
  providedIn: 'root'
})
export class OrganizationHierarchyService {
  private readonly platform = inject(PlatformService);
  private readonly tenantContext = inject(TenantContextService);
  private readonly userApi = inject(UserService);

  /** Real users of the selected branch (first page) — replaces the old example.com placeholders. */
  private readonly branchUsers = signal<{ branchId: number; users: User[]; total: number } | null>(null);
  readonly branchUsersLoading = signal(false);

  readonly loading = signal<boolean>(false);
  readonly error = signal<string | null>(null);

  private readonly rawOrgTree = signal<BackendOrgTree | null>(null);
  private readonly rawTenantDetail = signal<TenantDetail | null>(null);
  private readonly tenantsCache = signal<BackendTenant[]>([]);

  readonly selectedBranchId = signal<number | null>(null);
  readonly selectedDepartmentId = signal<number | null>(null);
  readonly activeTab = signal<string>('overview');
  readonly pendingChanges = signal<PendingChange[]>([]);
  readonly lastAutoSaved = signal<string>('--:--:--');

  readonly tenant = computed<Tenant | null>(() => {
    const detail = this.rawTenantDetail();
    if (!detail) return null;
    return {
      id: detail.id,
      name: detail.name,
      code: detail.code ?? `T-${detail.id}`,
      logo: undefined,
      isActive: detail.isActive,
    };
  });

  readonly tenantOverviewStats = computed<TenantOverviewStats | null>(() => {
    const detail = this.rawTenantDetail();
    const tree = this.rawOrgTree();
    if (!detail) return null;

    const totalUsers = tree?.branches.reduce((sum, b) =>
      sum + b.departments.reduce((ds, d) => ds + d.staffCount, 0), 0) ?? 0;

    return {
      branchCount: detail.branchCount,
      departmentCount: detail.departmentCount,
      userCount: totalUsers || detail.activeUserCount,
      vehicleCount: detail.activeVehicleCount,
      // Was maxDrivers / maxGpsDevices (the quota), shown as if it were the live count.
      driverCount: detail.activeDriverCount ?? 0,
      gpsDeviceCount: detail.maxGpsDevices ?? 0,
      isPlaceholder: {
        driverCount: detail.activeDriverCount == null,
        // Only the licensed ceiling is known here, not registered devices.
        gpsDeviceCount: true,
      },
    };
  });

  readonly branches = computed<Branch[]>(() => {
    const tree = this.rawOrgTree();
    if (!tree) return [];

    return tree.branches.map(b => this.mapBackendBranch(b, tree.tenantId));
  });

  readonly departments = computed<Department[]>(() => {
    const tree = this.rawOrgTree();
    if (!tree) return [];

    const allDepts: Department[] = [];
    for (const branch of tree.branches) {
      for (const dept of branch.departments) {
        allDepts.push(this.mapBackendDepartment(dept, tree.tenantId));
      }
    }
    for (const dept of tree.unassignedDepartments) {
      allDepts.push(this.mapBackendDepartment(dept, tree.tenantId));
    }
    return allDepts;
  });

  readonly unassignedDepartments = computed<Department[]>(() => {
    const tree = this.rawOrgTree();
    if (!tree) return [];
    return tree.unassignedDepartments.map(d => this.mapBackendDepartment(d, tree.tenantId));
  });

  readonly selectedBranch = computed<Branch | null>(() => {
    const id = this.selectedBranchId();
    if (!id) return null;
    return this.branches().find(b => b.id === id) ?? null;
  });

  readonly selectedDepartment = computed<Department | null>(() => {
    const id = this.selectedDepartmentId();
    if (!id) return null;
    return this.departments().find(d => d.id === id) ?? null;
  });

  readonly organizationTree = computed<OrganizationNode[]>(() => {
    const tenant = this.tenant();
    const tree = this.rawOrgTree();
    if (!tenant || !tree) return [];

    const tenantNode: OrganizationNode = {
      id: `tenant-${tenant.id}`,
      type: 'tenant',
      name: `${tenant.name} (Global)`,
      code: tenant.code,
      parentId: null,
      data: tenant,
      isExpanded: true,
      isSelected: false,
      children: this.buildBranchNodes(tree.branches, tree.tenantId),
    };

    return [tenantNode];
  });


  readonly selectedBranchHealth = computed<BranchHealth | null>(() => {
    const branch = this.selectedBranch();
    if (!branch) return null;
    return this.getBranchHealth(branch);
  });

  /** Branch manager comes from the branches API (the tree API does not carry it). Null hides the row. */
  private readonly branchManagers = signal<Map<number, { id: number; name: string }>>(new Map());

  readonly selectedBranchManager = computed<{ id: number; name: string; avatarUrl?: string; isPlaceholder: boolean } | null>(() => {
    const branch = this.selectedBranch();
    if (!branch) return null;
    const mgr = this.branchManagers().get(branch.id);
    return mgr ? { id: mgr.id, name: mgr.name, avatarUrl: undefined, isPlaceholder: false } : null;
  });

  readonly structuralLineage = computed<StructuralLineage | null>(() => {
    const branch = this.selectedBranch();
    const tenant = this.tenant();
    if (!branch || !tenant) return null;

    return {
      tenant: {
        id: tenant.id,
        name: tenant.name,
        type: 'TENANT',
        icon: 'building',
      },
      branch: {
        id: branch.id,
        name: branch.name,
        type: 'BRANCH',
        icon: 'map-pin',
      },
      children: {
        departmentCount: branch.departmentCount,
        userCount: branch.userCount,
      },
    };
  });

  /** Real audit events for the tenant (platform read-audit rows filtered out). */
  readonly recentActivity = signal<AuditLog[]>([]);

  readonly userPreview = computed<UserPreview | null>(() => {
    const branch = this.selectedBranch();
    const loaded = this.branchUsers();
    if (!branch || !loaded || loaded.branchId !== branch.id) return null;
    return {
      users: loaded.users,
      totalCount: loaded.total,
      branchId: branch.id,
    };
  });

  readonly tabs = computed<TabItem[]>(() => {
    const branch = this.selectedBranch();
    return [
      { id: 'overview', label: 'Overview' },
      { id: 'departments', label: 'Departments', count: branch?.departmentCount ?? 0 },
      { id: 'users', label: 'Users', count: branch?.userCount ?? 0 },
      { id: 'assets', label: 'Assets' },
    ];
  });

  readonly tenants = computed(() => this.tenantsCache());

  constructor() {
    toObservable(this.selectedBranchId).pipe(
      distinctUntilChanged(),
      switchMap(branchId => {
        const tenantId = this.rawTenantDetail()?.id ?? this.tenantContext.currentTenantId;
        if (branchId == null || tenantId == null) {
          this.branchUsers.set(null);
          return of(null);
        }
        this.branchUsersLoading.set(true);
        return this.userApi.getAll(1, 8, tenantId, { tenantId, branchId }).pipe(
          map(page => ({
            branchId,
            total: page.totalCount ?? page.items.length,
            users: page.items.map(u => this.mapApiUser(u)),
          })),
          catchError(() => of({ branchId, total: 0, users: [] as User[] }))
        );
      }),
      takeUntilDestroyed()
    ).subscribe(result => {
      if (result) this.branchUsers.set(result);
      this.branchUsersLoading.set(false);
    });
  }

  private mapApiUser(u: ApiUser): User {
    return {
      id: u.id,
      fullName: u.fullName,
      email: u.email,
      role: u.jobTitle || String(u.role ?? ''),
      departmentId: u.departmentId ?? null,
      branchId: u.branchId ?? null,
      isActive: u.isActive,
      lastLoginAt: u.lastLoginAt ?? undefined,
    };
  }

  loadActivity(tenantId: number): void {
    this.platform.getRecentAuditEvents(tenantId, null, 25).pipe(
      catchError(() => of([]))
    ).subscribe(events => {
      if (this.tenantContext.currentTenantId !== tenantId) return; // tenant switched while loading
      this.recentActivity.set(
        events
          .filter(e => !/^platform\.cross_tenant\.read$/i.test(e.eventKey || ''))
          .slice(0, 10)
          .map(e => ({
            id: e.id,
            timestamp: e.createdOn,
            action: e.displayName || e.eventKey,
            description: [
              e.displayName || (e.eventKey || '').split('.').map(x => x.replace(/_/g, ' ')).join(' › '),
              e.message
            ].filter(Boolean).join(' — '),
            userId: e.userId ?? 0,
            userName: e.userName || 'System',
            entityType: (e.entityType || '').toLowerCase(),
            entityId: e.entityId ?? 0,
            severity: !e.success || /error|critical/i.test(e.severity) ? 'error'
              : /warn/i.test(e.severity) ? 'warning' : 'info',
          }))
      );
    });
  }

  loadTenants(): Observable<BackendTenant[]> {
    return this.platform.getTenants().pipe(
      tap({
        next: (tenants) => {
          this.tenantsCache.set(tenants.filter(t => t.isActive));
        },
        error: () => {
          this.tenantsCache.set([]);
        },
      }),
      map((tenants) => tenants.filter(t => t.isActive)),
      catchError(() => {
        this.tenantsCache.set([]);
        return of([]);
      })
    );
  }

  loadData(tenantId: number): void {
    this.loading.set(true);
    this.error.set(null);

    forkJoin({
      tree: this.platform.getOrganizationTree(tenantId),
      tenant: this.platform.getTenantById(tenantId),
      branches: this.platform.getBranchesForTenant(tenantId).pipe(catchError(() => of([]))),
    }).pipe(
      catchError((err) => {
        this.error.set(apiErrorMessage(err, 'Failed to load organization data'));
        return of(null);
      })
    ).subscribe({
      next: (result) => {
        if (result) {
          this.rawOrgTree.set(result.tree);
          this.rawTenantDetail.set(result.tenant);
          this.branchManagers.set(new Map(
            result.branches
              .filter(br => br.branchManagerName?.trim())
              .map(br => [br.id, { id: br.branchManagerUserId ?? 0, name: br.branchManagerName!.trim() }] as const)
          ));

          if (result.tree.branches.length > 0 && !this.selectedBranchId()) {
            this.selectedBranchId.set(result.tree.branches[0].id);
          }
        }
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
      },
    });
  }

  /**
   * User picked a tenant inside this page. Changing the global context makes the
   * page's tenantId$ subscription call loadForTenant(); if the tenant is already
   * the active one there is no emission, so load directly (explicit refresh).
   */
  selectTenantById(tenantId: number): void {
    if (this.tenantContext.hasConcreteTenant && this.tenantContext.currentTenantId === tenantId) {
      this.loadForTenant(tenantId);
      return;
    }
    this.tenantContext.selectTenantById(tenantId);
  }

  /**
   * React to a tenant-context change. Must NOT write back to TenantContextService:
   * tenantId$ is a BehaviorSubject, so re-selecting from its own subscriber
   * re-emits synchronously and recursed until "Maximum call stack size exceeded".
   */
  loadForTenant(tenantId: number): void {
    this.selectedBranchId.set(null);
    this.selectedDepartmentId.set(null);
    this.activeTab.set('overview');
    // Clear previous tenant payload so the UI does not flash another org's tree.
    this.rawOrgTree.set(null);
    this.rawTenantDetail.set(null);
    this.branchUsers.set(null);
    this.recentActivity.set([]);
    this.error.set(null);
    this.loadData(tenantId);
    this.loadActivity(tenantId);
  }

  selectBranch(branchId: number): void {
    this.selectedBranchId.set(branchId);
    this.selectedDepartmentId.set(null);
    this.activeTab.set('overview');
  }

  selectDepartment(departmentId: number): void {
    this.selectedDepartmentId.set(departmentId);
    const dept = this.departments().find(d => d.id === departmentId);
    if (dept?.branchId) {
      this.selectedBranchId.set(dept.branchId);
      this.activeTab.set('departments');
    }
  }

  setActiveTab(tabId: string): void {
    this.activeTab.set(tabId);
  }

  clearSelection(): void {
    this.selectedBranchId.set(null);
    this.selectedDepartmentId.set(null);
  }

  deleteBranch(branchId: number): Observable<boolean> {
    const tenantId = this.rawTenantDetail()?.id;
    if (!tenantId) return of(false);

    return this.platform.deleteBranchForTenant(tenantId, branchId).pipe(
      tap(() => {
        if (this.selectedBranchId() === branchId) {
          this.clearSelection();
        }
        this.loadData(tenantId);
      })
    );
  }

  createDepartment(name: string, branchId: number | null): Observable<number> {
    const tenantId = this.rawTenantDetail()?.id;
    if (!tenantId) {
      return new Observable(subscriber => {
        subscriber.error(new Error('No tenant selected'));
      });
    }

    return this.platform.createDepartmentForTenant(tenantId, {
      name,
      branchId,
      departmentHeadUserId: null,
    }).pipe(
      tap(() => this.loadData(tenantId))
    );
  }

  updateDepartment(departmentId: number, name: string, branchId: number | null, isActive: boolean): Observable<boolean> {
    const tenantId = this.rawTenantDetail()?.id;
    if (!tenantId) {
      return new Observable(subscriber => {
        subscriber.error(new Error('No tenant selected'));
      });
    }

    return this.platform.updateDepartmentForTenant(
      tenantId,
      departmentId,
      { name, branchId, departmentHeadUserId: null },
      isActive
    ).pipe(
      tap(() => this.loadData(tenantId))
    );
  }

  deleteDepartment(departmentId: number): Observable<boolean> {
    const tenantId = this.rawTenantDetail()?.id;
    if (!tenantId) return of(false);

    return this.platform.deleteDepartmentForTenant(tenantId, departmentId).pipe(
      tap(() => {
        if (this.selectedDepartmentId() === departmentId) {
          this.selectedDepartmentId.set(null);
        }
        this.loadData(tenantId);
      })
    );
  }

  getHierarchyExportPayload(): object | null {
    const tree = this.rawOrgTree();
    if (!tree) return null;

    return {
      tenant: tree.tenantName,
      branches: tree.branches.map(b => ({
        code: b.branchCode,
        name: b.name,
        type: b.branchType,
        city: b.city,
        country: b.country,
        departments: b.departments.map(d => ({ name: d.name, staffCount: d.staffCount })),
      })),
      unassignedDepartments: tree.unassignedDepartments.map(d => ({
        name: d.name,
        staffCount: d.staffCount,
      })),
    };
  }

  saveConfiguration(): boolean {
    if (this.pendingChanges().length === 0) {
      return false;
    }
    this.pendingChanges.set([]);
    this.lastAutoSaved.set(new Date().toLocaleTimeString('en-US', { hour12: false }));
    return true;
  }

  discardChanges(): boolean {
    if (this.pendingChanges().length === 0) {
      return false;
    }
    this.pendingChanges.set([]);
    return true;
  }

  getBranchHealth(branch: Branch): BranchHealth {
    if (branch.status !== 'Active') return 'Inactive';
    if (branch.departmentCount === 0) return 'NoDepartments';
    return 'Healthy';
  }

  private mapBackendBranch(b: BackendBranch, tenantId: number): Branch {
    const userCount = b.departments.reduce((sum, d) => sum + d.staffCount, 0);
    const departmentCount = b.departments.length;

    return {
      id: b.id,
      branchCode: b.branchCode,
      name: b.name,
      status: this.mapBranchStatus(b.status, b.isActive),
      parentBranchId: b.parentBranchId ?? null,
      tenantId,
      city: b.city ?? undefined,
      country: b.country ?? undefined,
      userCount,
      vehicleCount: b.vehicleCount ?? null,
      driverCount: b.driverCount ?? null,
      departmentCount,
      // Not provided by the organization-tree API — never invent a score or dates.
      complianceScore: null,
      isGpsEnabled: true,
      createdAt: '',
      updatedAt: '',
    };
  }

  private mapBackendDepartment(d: BackendDepartment, tenantId: number): Department {
    return {
      id: d.id,
      name: d.name,
      branchId: d.branchId ?? null,
      tenantId,
      departmentHeadUserId: null,
      departmentHeadName: d.departmentHeadName ?? undefined,
      staffCount: d.staffCount,
      vehicleCount: 0,
      isActive: d.isActive,
    };
  }

  /** Maps API BranchStatus (Active=1 … Closed=4) to hierarchy UI labels. */
  private mapBranchStatus(status: number, isActive: boolean): BranchStatus {
    if (!isActive) return 'Inactive';
    switch (status) {
      case 1: return 'Active';
      case 2: return 'Inactive';
      case 3: return 'Maintenance';
      case 4: return 'Closed';
      default: return isActive ? 'Active' : 'Inactive';
    }
  }

  private buildBranchNodes(branches: BackendBranch[], tenantId: number): OrganizationNode[] {
    const branchMap = new Map<number, OrganizationNode>();
    const rootBranches: OrganizationNode[] = [];

    for (const b of branches) {
      const mapped = this.mapBackendBranch(b, tenantId);
      const deptChildren: OrganizationNode[] = b.departments.map(d => ({
        id: `dept-${d.id}`,
        type: 'department' as const,
        name: d.name,
        parentId: `branch-${b.id}`,
        data: this.mapBackendDepartment(d, tenantId),
        stats: {
          userCount: d.staffCount,
          vehicleCount: 0,
        },
        isExpanded: false,
        isSelected: false,
        children: [],
      }));

      const branchNode: OrganizationNode = {
        id: `branch-${b.id}`,
        type: 'branch',
        name: b.name,
        code: b.branchCode,
        parentId: b.parentBranchId ? `branch-${b.parentBranchId}` : `tenant-${tenantId}`,
        data: mapped,
        stats: {
          departmentCount: mapped.departmentCount,
          userCount: mapped.userCount,
          vehicleCount: mapped.vehicleCount ?? undefined,
          driverCount: mapped.driverCount ?? undefined,
        },
        isExpanded: true,
        isSelected: this.selectedBranchId() === b.id,
        children: deptChildren,
      };

      branchMap.set(b.id, branchNode);
    }

    for (const b of branches) {
      const node = branchMap.get(b.id)!;
      if (b.parentBranchId && branchMap.has(b.parentBranchId)) {
        branchMap.get(b.parentBranchId)!.children.push(node);
      } else {
        rootBranches.push(node);
      }
    }

    return rootBranches;
  }
}
