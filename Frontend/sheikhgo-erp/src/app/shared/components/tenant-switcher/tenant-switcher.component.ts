import { Component, OnDestroy, OnInit } from '@angular/core';
import { Subject, takeUntil } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { SwitchableTenant, TENANT_SWITCHED_OFF_EXPLANATION } from '../../../core/models/platform.model';
import { STATUS_TOKENS } from '../../../core/subscription/subscription.util';

const ALL_VALUE = '__all__';

/** Switcher words for the wire status: "Switched off" is the Health column's word, billing states use the chip labels. */
const STATUS_LABELS: Record<string, string> = {
  Deactivated: 'Switched off',
  Suspended: STATUS_TOKENS.Suspended.label,
  Expired: STATUS_TOKENS.Expired.label
};

/** The wire status of a company SheikhGo staff switched off. */
const SWITCHED_OFF_STATUS = 'Deactivated';

@Component({
  standalone: false,
  selector: 'app-tenant-switcher',
  templateUrl: './tenant-switcher.component.html',
  styleUrls: ['./tenant-switcher.component.scss']
})
export class TenantSwitcherComponent implements OnInit, OnDestroy {
  readonly allValue = ALL_VALUE;

  visible = false;
  loading = true;
  /** The companies list failed to load — show it, never an empty list that looks like "no companies". */
  loadError = false;
  tenants: SwitchableTenant[] = [];
  /** Selected mat-option value: tenant id, ALL_VALUE, or null (unset). */
  selectedValue: number | string | null = null;
  label = 'Pick a company';
  /** Id of the hidden text that explains the selected company's "Switched off" to screen readers. */
  readonly statusHintId = 'tenant-switcher-status-hint';

  private destroy$ = new Subject<void>();

  constructor(
    private platform: PlatformService,
    private tenantContext: TenantContextService,
    private auth: AuthService
  ) {}

  /** The selected company when it is switched off, else null. */
  get switchedOffTenant(): SwitchableTenant | null {
    if (typeof this.selectedValue !== 'number') return null;
    const row = this.tenants.find(t => t.id === this.selectedValue);
    return row && row.status === SWITCHED_OFF_STATUS ? row : null;
  }

  /** What "Switched off" means, for the chip's tooltip and its screen-reader description. */
  get statusHint(): string {
    return this.switchedOffTenant ? `Switched off. ${TENANT_SWITCHED_OFF_EXPLANATION}` : '';
  }

  /** The chip's tooltip: the company, and why it is marked when it is switched off. */
  get tooltip(): string {
    return this.statusHint ? `${this.label} — ${this.statusHint}` : this.label;
  }

  /**
   * The company's page on the Companies screen, where it is switched on again. Only for staff who
   * may open that page (the permission its route asks for) and switch the company on there (its
   * status toggle needs Platform.Tenants.Manage); null otherwise.
   */
  get switchOnLink(): (string | number)[] | null {
    const tenant = this.switchedOffTenant;
    if (!tenant || !this.auth.hasPermission('Platform.Tenants.View')
      || !this.auth.hasPermission('Platform.Tenants.Manage')) return null;
    return ['/platform/tenants', tenant.id];
  }

  ngOnInit(): void {
    this.visible = this.tenantContext.canUseSwitcher;
    if (!this.visible) return;

    this.syncFromContext();
    this.tenantContext.tenantId$.pipe(takeUntil(this.destroy$)).subscribe(() => this.syncFromContext());
    this.tenantContext.isAllCompanies$.pipe(takeUntil(this.destroy$)).subscribe(() => this.syncFromContext());
    this.tenantContext.tenant$.pipe(takeUntil(this.destroy$)).subscribe(() => this.syncFromContext());

    this.loadTenants();
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  onSelectionChange(value: number | string | null): void {
    if (value === ALL_VALUE) {
      this.tenantContext.selectAll();
      return;
    }
    if (value == null || value === '') {
      this.tenantContext.clear();
      return;
    }
    const id = typeof value === 'number' ? value : parseInt(String(value), 10);
    if (!Number.isFinite(id)) return;
    const row = this.tenants.find(t => t.id === id);
    if (row) {
      this.tenantContext.selectSwitchable(row);
    } else {
      this.tenantContext.selectTenantById(id);
    }
  }

  retry(): void {
    this.loadTenants();
  }

  optionLabel(tenant: SwitchableTenant): string {
    const base = tenant.name;
    if (!tenant.status || tenant.status === 'Active') return base;
    return `${base} — ${STATUS_LABELS[tenant.status] ?? tenant.status}`;
  }

  private loadTenants(): void {
    this.loading = true;
    this.loadError = false;
    this.platform.getSwitchableTenants().pipe(takeUntil(this.destroy$)).subscribe({
      next: list => {
        this.tenants = [...(list ?? [])].sort((a, b) => a.name.localeCompare(b.name));
        this.loading = false;
        this.hydrateDetails();
        this.syncFromContext();
      },
      error: () => {
        this.loading = false;
        this.loadError = true;
        this.label = "Couldn't load companies – Retry";
      }
    });
  }

  private hydrateDetails(): void {
    const id = this.tenantContext.currentTenantId;
    if (id == null || this.tenantContext.isAllCompanies) return;
    const row = this.tenants.find(t => t.id === id);
    if (row) this.tenantContext.setTenantDetails({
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
    });
  }

  private syncFromContext(): void {
    if (this.tenantContext.isAllCompanies) {
      this.selectedValue = ALL_VALUE;
      this.label = 'All companies';
      return;
    }
    const id = this.tenantContext.currentTenantId;
    if (id == null) {
      this.selectedValue = null;
      this.label = 'Pick a company';
      return;
    }
    this.selectedValue = id;
    const name = this.tenantContext.currentTenant?.name
      ?? this.tenants.find(t => t.id === id)?.name;
    this.label = name ?? `Company #${id}`;
  }
}
