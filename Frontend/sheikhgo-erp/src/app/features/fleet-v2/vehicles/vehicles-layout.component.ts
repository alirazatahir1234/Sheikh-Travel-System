import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterOutlet } from '@angular/router';
import { FleetApi } from '../core/fleet-api.service';
import { downloadBlob } from '../core/format';
import { ImportResult } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent, SectionHeaderComponent, SectionTab } from '../shared/ui';
import { VehicleFormDrawerComponent } from './vehicle-form-drawer.component';

@Component({
  selector: 'sg-vehicles-layout',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, SectionHeaderComponent, DialogComponent, FormsModule, VehicleFormDrawerComponent],
  template: `
    <sg-section-header crumb="Fleet / Vehicles" title="Vehicles" [tabs]="tabs">
      <button type="button" class="btn" (click)="importOpen.set(true)" [disabled]="tenant.isAllCompanies()">Import</button>
      <button type="button" class="btn" (click)="export()" [disabled]="exporting()">{{ exporting() ? 'Exporting…' : 'Export' }}</button>
      <button type="button" class="btn primary" (click)="addOpen.set(true)" [disabled]="tenant.isAllCompanies()">+ Add vehicle</button>
    </sg-section-header>
    <router-outlet />

    @if (importOpen()) {
      <sg-dialog title="Import vehicles" (closed)="closeImport()">
        <p class="muted" style="margin:0">Upload a CSV (save Excel as <b>CSV UTF-8</b>). Existing plates are updated, new plates are created as drafts until a tracker and make are set. Nothing is saved if any row has an error.</p>
        <a class="btn sm" [href]="api.importTemplateUrl()" download>Download template</a>
        <label class="field">CSV file<input type="file" accept=".csv,text/csv" (change)="pickFile($event)" /></label>
        @if (importResult(); as r) {
          @if (r.errors.length) {
            <div class="banner bad">
              <b>{{ r.errors.length }} problem{{ r.errors.length > 1 ? 's' : '' }} — nothing was imported.</b>
              <ul style="margin:6px 0 0;padding-left:18px">@for (e of r.errors.slice(0, 12); track $index) { <li>Row {{ e.row }}{{ e.field ? ' · ' + e.field : '' }}: {{ e.message }}</li> }</ul>
            </div>
          } @else {
            <div class="banner warn" style="background:#F0FDF4;border-color:#86EFAC;color:#166534">Imported: {{ r.created }} created, {{ r.updated }} updated.</div>
          }
        }
        <ng-container foot>
          <button type="button" class="btn" (click)="closeImport()">Close</button>
          <button type="button" class="btn primary" [disabled]="!file() || importing()" (click)="runImport()">{{ importing() ? 'Importing…' : 'Import' }}</button>
        </ng-container>
      </sg-dialog>
    }

    @if (addOpen()) { <sg-vehicle-form-drawer (closed)="addOpen.set(false)" (saved)="added($event)" /> }
  `,
})
export class VehiclesLayoutComponent {
  api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  private router = inject(Router);

  readonly tabs: SectionTab[] = [
    { label: 'Live map', link: '/fleet-v2/vehicles', exact: true },
    { label: 'Register', link: '/fleet-v2/vehicles/register' },
    { label: 'Groups & tags', link: '/fleet-v2/vehicles/groups' },
    { label: 'Documents & compliance', link: '/fleet-v2/vehicles/compliance' },
  ];
  importOpen = signal(false);
  addOpen = signal(false);
  exporting = signal(false);
  importing = signal(false);
  file = signal<File | null>(null);
  importResult = signal<ImportResult | null>(null);

  export(): void {
    this.exporting.set(true);
    this.api.exportVehicles().subscribe({
      next: (b) => { downloadBlob(b, `vehicles-${new Date().toISOString().slice(0, 10)}.csv`); this.exporting.set(false); },
      error: () => this.exporting.set(false),
    });
  }

  pickFile(e: Event): void { this.file.set((e.target as HTMLInputElement).files?.[0] ?? null); this.importResult.set(null); }
  closeImport(): void { this.importOpen.set(false); this.file.set(null); this.importResult.set(null); }
  runImport(): void {
    const f = this.file(); if (!f) return;
    if (f.size > 5_000_000) { this.toast.error('File is larger than 5 MB.'); return; }
    this.importing.set(true);
    this.api.importVehicles(f).subscribe({
      next: (r) => { this.importResult.set(r); this.importing.set(false); if (!r.errors.length) this.tenant.version.update((v) => v + 1); },
      error: () => this.importing.set(false),
    });
  }

  added(id: number): void {
    this.addOpen.set(false);
    this.tenant.version.update((v) => v + 1);
    void this.router.navigate(['/fleet-v2/vehicles', id]);
  }
}
