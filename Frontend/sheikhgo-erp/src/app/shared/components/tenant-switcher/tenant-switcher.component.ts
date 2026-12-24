import { Component, OnDestroy, OnInit } from '@angular/core';
import { FormControl } from '@angular/forms';
import { Observable, Subject, combineLatest } from 'rxjs';
import { map, startWith, takeUntil } from 'rxjs/operators';
import { PlatformService } from '../../../core/services/platform.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { SwitchableTenant } from '../../../core/models/platform.model';

const ALL_VALUE = '__all__';

interface CompanyOption {
  id: number | string | null;
  label: string;
  sub: string;
  isAll?: boolean;
  isClear?: boolean;
  status?: string;
}

const CLEAR_OPTION: CompanyOption = { id: null, label: 'Pick a company', sub: '', isClear: true };
const ALL_OPTION: CompanyOption = { id: ALL_VALUE, label: 'All companies', sub: 'Read-only across the fleet', isAll: true };

@Component({
  standalone: false,
  selector: 'app-tenant-switcher',
  templateUrl: './tenant-switcher.component.html',
  styleUrls: ['./tenant-switcher.component.scss']
})
export class TenantSwitcherComponent implements OnInit, OnDestroy {
  readonly allValue = ALL_VALUE;
  readonly searchCtl = new FormControl<string>('', { nonNullable: true });

  visible = false;
  loading = true;
  /** The companies list failed to load — show it, never an empty list that looks like "no companies". */
  loadError = false;
  tenants: SwitchableTenant[] = [];
  /** Selected mat-option value: tenant id, ALL_VALUE, or null (unset). */
  selectedValue: number | string | null = null;
  label = 'Pick a company';
  filteredOptions$!: Observable<CompanyOption[]>;

  private readonly options$ = new Subject<CompanyOption[]>();
  private allOptions: CompanyOption[] = [CLEAR_OPTION, ALL_OPTION];
  private destroy$ = new Subject<void>();

  constructor(
    private platform: PlatformService,
    private tenantContext: TenantContextService
  ) {}

  ngOnInit(): void {
    this.visible = this.tenantContext.canUseSwitcher;
    if (!this.visible) return;

    this.filteredOptions$ = combineLatest([
      this.options$.pipe(startWith(this.allOptions)),
      this.searchCtl.valueChanges.pipe(startWith(this.searchCtl.value))
    ]).pipe(
      map(([options, search]) => this.filterOptions(options, search ?? ''))
    );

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

  displayFn = (option: CompanyOption | string | null): string => {
    if (!option) return '';
    if (typeof option === 'string') return option;
    if (option.isClear) return '';
    return option.label;
  };

  onOptionSelected(option: CompanyOption): void {
    if (option.isClear) {
      this.tenantContext.clear();
      return;
    }
    if (option.isAll) {
      this.tenantContext.selectAll();
      return;
    }
    const id = typeof option.id === 'number' ? option.id : parseInt(String(option.id), 10);
    if (!Number.isFinite(id)) return;
    const row = this.tenants.find(t => t.id === id);
    if (row) this.tenantContext.selectSwitchable(row);
    else this.tenantContext.selectTenantById(id);
  }

  onFocus(): void {
    // Open the full list by clearing the typed filter without changing the active selection.
    this.searchCtl.setValue('', { emitEvent: true });
  }

  onBlur(): void {
    // Snap the input text back to the active selection if the user typed and bailed.
    this.applyInputFromSelection();
  }

  retry(): void {
    this.loadTenants();
  }

  statusChip(option: CompanyOption): string | null {
    if (!option.status || option.status === 'Active') return null;
    return option.status;
  }

  private loadTenants(): void {
    this.loading = true;
    this.loadError = false;
    this.platform.getSwitchableTenants().pipe(takeUntil(this.destroy$)).subscribe({
      next: list => {
        this.tenants = [...(list ?? [])].sort((a, b) => a.name.localeCompare(b.name));
        this.loading = false;
        this.hydrateDetails();
        this.rebuildOptions();
        this.syncFromContext();
      },
      error: () => {
        this.loading = false;
        this.loadError = true;
        this.label = "Couldn't load companies – Retry";
      }
    });
  }

  private rebuildOptions(): void {
    const rows: CompanyOption[] = this.tenants.map(t => ({
      id: t.id,
      label: t.name,
      sub: [t.code, t.slug].filter(Boolean).join(' · '),
      status: t.status
    }));
    this.allOptions = [CLEAR_OPTION, ALL_OPTION, ...rows];
    this.options$.next(this.allOptions);
  }

  private filterOptions(options: CompanyOption[], search: string): CompanyOption[] {
    const needle = search.trim().toLowerCase();
    if (!needle || needle === this.label.toLowerCase()) return options;
    return options.filter(o =>
      o.isAll || o.isClear ||
      o.label.toLowerCase().includes(needle) ||
      (o.sub && o.sub.toLowerCase().includes(needle))
    );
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
    } else {
      const id = this.tenantContext.currentTenantId;
      if (id == null) {
        this.selectedValue = null;
        this.label = 'Pick a company';
      } else {
        this.selectedValue = id;
        const name = this.tenantContext.currentTenant?.name
          ?? this.tenants.find(t => t.id === id)?.name;
        this.label = name ?? `Company #${id}`;
      }
    }
    this.applyInputFromSelection();
  }

  private applyInputFromSelection(): void {
    this.searchCtl.setValue(this.label, { emitEvent: false });
  }
}
