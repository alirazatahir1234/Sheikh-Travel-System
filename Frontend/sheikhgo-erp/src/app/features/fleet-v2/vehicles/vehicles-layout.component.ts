import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router, RouterOutlet } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { FleetApi } from '../core/fleet-api.service';
import { downloadBlob } from '../core/format';
import { TenantService } from '../core/tenant.service';
import { SectionHeaderComponent, SectionTab } from '../shared/ui';
import { BulkVehicleImportDialogComponent } from './bulk-vehicle-import-dialog/bulk-vehicle-import-dialog.component';
import { VehicleFormDrawerComponent } from './vehicle-form-drawer.component';

@Component({
  selector: 'sg-vehicles-layout',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, SectionHeaderComponent, VehicleFormDrawerComponent],
  template: `
    <sg-section-header crumb="Fleet / Vehicles" title="Vehicles" [tabs]="tabs">
      @if (canCreate) { <button type="button" class="btn" (click)="openImport()" [disabled]="tenant.isAllCompanies()">Import</button> }
      <button type="button" class="btn" (click)="export()" [disabled]="exporting()">{{ exporting() ? 'Exporting…' : 'Export' }}</button>
      @if (canCreate) { <button type="button" class="btn primary" (click)="addOpen.set(true)" [disabled]="tenant.isAllCompanies()">+ Add vehicle</button> }
    </sg-section-header>
    <router-outlet />

    @if (addOpen()) { <sg-vehicle-form-drawer (closed)="addOpen.set(false)" (saved)="added($event)" /> }
  `,
})
export class VehiclesLayoutComponent {
  api = inject(FleetApi);
  tenant = inject(TenantService);
  private router = inject(Router);
  private dialog = inject(MatDialog);
  /** As the old /vehicles/new route required. */
  readonly canCreate = inject(AuthService).hasPermission('Vehicle.Create');

  readonly tabs: SectionTab[] = [
    { label: 'Live map', link: '/fleet-v2/vehicles', exact: true },
    { label: 'Register', link: '/fleet-v2/vehicles/register' },
    { label: 'Groups & tags', link: '/fleet-v2/vehicles/groups' },
    { label: 'Documents & compliance', link: '/fleet-v2/vehicles/compliance' },
  ];
  addOpen = signal(false);
  exporting = signal(false);

  export(): void {
    this.exporting.set(true);
    this.api.exportVehicles().subscribe({
      next: (b) => { downloadBlob(b, `vehicles-${new Date().toISOString().slice(0, 10)}.csv`); this.exporting.set(false); },
      error: () => this.exporting.set(false),
    });
  }

  /** The bulk import the old Vehicles page had: CSV/XLSX, a dry run first, duplicates skipped on request. */
  openImport(): void {
    this.dialog.open(BulkVehicleImportDialogComponent, { width: '800px' }).afterClosed().subscribe((r) => {
      if (r?.created) this.tenant.version.update((v) => v + 1);
    });
  }

  added(id: number): void {
    this.addOpen.set(false);
    this.tenant.version.update((v) => v + 1);
    void this.router.navigate(['/fleet-v2/vehicles', id]);
  }
}
