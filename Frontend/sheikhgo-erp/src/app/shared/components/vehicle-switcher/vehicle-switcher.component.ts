import { Component, OnDestroy, OnInit } from '@angular/core';
import { FormControl } from '@angular/forms';
import { Observable, Subject, combineLatest } from 'rxjs';
import { map, startWith, takeUntil } from 'rxjs/operators';
import { GpsScopeFilterService } from '../../../modules/gps-tracking/gps-scope-filter.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { VehicleListItem } from '../../../core/models/vehicle.model';

interface VehicleOption {
  id: number | null;
  label: string;
  sub: string;
}

const ALL_VALUE: VehicleOption = { id: null, label: 'All vehicles', sub: '' };

/**
 * Global vehicle scope, shown in the ERP top bar next to the company switcher.
 * Delegates to the existing GpsScopeFilterService — the GPS pages (Live Map, History,
 * Fleet Alerts, Driver Performance, Accident Risk) already subscribe to its scope$.
 */
@Component({
  standalone: false,
  selector: 'app-vehicle-switcher',
  templateUrl: './vehicle-switcher.component.html',
  styleUrls: ['./vehicle-switcher.component.scss']
})
export class VehicleSwitcherComponent implements OnInit, OnDestroy {
  readonly searchCtl = new FormControl<string>('', { nonNullable: true });

  vehiclesLoading$!: Observable<boolean>;
  filteredOptions$!: Observable<VehicleOption[]>;
  /** The dropdown is only usable once a concrete company is picked. */
  disabled = false;
  hidden = false;

  private readonly destroy$ = new Subject<void>();
  private allOptions: VehicleOption[] = [ALL_VALUE];

  constructor(
    private readonly scope: GpsScopeFilterService,
    private readonly tenantContext: TenantContextService
  ) {}

  ngOnInit(): void {
    this.vehiclesLoading$ = this.scope.vehiclesLoading$;
    // Platform act-as users: the switcher owns the "pick a company first" state.
    // Tenant users: the vehicle picker is always relevant to their fleet.
    this.hidden = false;

    this.filteredOptions$ = combineLatest([
      this.scope.vehicles$,
      this.searchCtl.valueChanges.pipe(startWith(this.searchCtl.value))
    ]).pipe(
      map(([vehicles, search]) => {
        this.allOptions = this.buildOptions(vehicles);
        const needle = (search ?? '').trim().toLowerCase();
        const list = needle
          ? this.allOptions.filter(o =>
              o.id == null || o.label.toLowerCase().includes(needle) || o.sub.toLowerCase().includes(needle)
            )
          : this.allOptions;
        return list;
      })
    );

    // Keep the input text in sync with the active selection.
    this.scope.vehicleId$.pipe(takeUntil(this.destroy$)).subscribe(id => this.syncInput(id));

    // Switcher users: hide the control until they pick a company.
    this.tenantContext.contextKey$.pipe(takeUntil(this.destroy$)).subscribe(() => {
      this.disabled = this.scope.vehicleFilterDisabled;
      this.syncInput(this.scope.vehicleFilterId);
    });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  displayFn = (option: VehicleOption | string | null): string => {
    if (!option) return 'All vehicles';
    if (typeof option === 'string') return option;
    return option.id == null ? 'All vehicles' : `${option.label}${option.sub ? ' · ' + option.sub : ''}`;
  };

  onOptionSelected(option: VehicleOption): void {
    this.scope.setVehicle(option.id);
    this.syncInput(option.id);
  }

  onFocus(): void {
    // Open the full list on focus by clearing the typed filter without touching the selection.
    this.searchCtl.setValue('', { emitEvent: true });
  }

  onBlur(): void {
    // Snap the text back to the active selection if the user typed but didn't pick anything.
    this.syncInput(this.scope.vehicleFilterId);
  }

  private buildOptions(vehicles: VehicleListItem[]): VehicleOption[] {
    const list = vehicles.map<VehicleOption>(v => ({
      id: v.id,
      label: v.name,
      sub: v.registrationNumber || ''
    }));
    return [ALL_VALUE, ...list];
  }

  private syncInput(id: number | null): void {
    const match = this.allOptions.find(o => o.id === id) ?? ALL_VALUE;
    this.searchCtl.setValue(this.displayFn(match), { emitEvent: false });
  }
}
