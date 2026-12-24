import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../../core/services/auth.service';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_PERMISSIONS,
  CargoImporter,
  CargoShipmentListItem,
  CargoTransportMode,
  CreateCargoShipmentRequest,
} from '../../models/cargo-clearance.models';

@Component({
  selector: 'app-cargo-shipments',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    <div class="container-fluid py-3">
      <div class="d-flex flex-wrap justify-content-between align-items-center mb-3 gap-2">
        <div>
          <h4 class="mb-1 fw-bold">Cargo Shipments</h4>
          <p class="text-muted mb-0 small">Air, Sea &amp; Road Import Bookings and Clearance Tracking</p>
        </div>
        <div class="d-flex gap-2">
          <a routerLink="/cargo-clearance" class="btn btn-outline-secondary btn-sm">Dashboard</a>
          @if (canManage) {
            <button class="btn btn-primary btn-sm" (click)="showForm = !showForm">
              {{ showForm ? 'Close Form' : '+ New Booking' }}
            </button>
          }
        </div>
      </div>

      @if (errorMessage) {
        <div class="alert alert-danger py-2 px-3 small d-flex justify-content-between align-items-center mb-3">
          <span>{{ errorMessage }}</span>
          <button type="button" class="btn-close btn-sm" (click)="errorMessage = ''"></button>
        </div>
      }

      @if (showForm && canManage) {
        <div class="card border-0 shadow-sm mb-4">
          <div class="card-body">
            <h6 class="fw-semibold mb-3">Create Cargo Booking</h6>
            <div class="row g-3">
              <div class="col-md-4">
                <label class="form-label small">Importer *</label>
                <select class="form-select form-select-sm" [(ngModel)]="form.importerId">
                  <option [ngValue]="0">Select importer...</option>
                  @for (imp of importers; track imp.id) {
                    <option [ngValue]="imp.id">{{ imp.importerCode }} — {{ imp.companyName }}</option>
                  }
                </select>
              </div>
              <div class="col-md-2">
                <label class="form-label small">Transport Mode *</label>
                <select class="form-select form-select-sm" [(ngModel)]="form.transportMode">
                  <option value="Air">Air</option>
                  <option value="Sea">Sea</option>
                  <option value="Road">Road</option>
                </select>
              </div>
              <div class="col-md-3">
                <label class="form-label small">Origin City</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.originCity" placeholder="Dubai / Sharjah" />
              </div>
              <div class="col-md-3">
                <label class="form-label small">Origin Country</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.originCountry" placeholder="UAE / China" />
              </div>
              <div class="col-md-3">
                <label class="form-label small">Destination City *</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.destinationCity" placeholder="Karachi / Lahore / Sialkot" />
              </div>

              @if (form.transportMode === 'Air') {
                <div class="col-md-4">
                  <label class="form-label small">AWB Number *</label>
                  <input class="form-control form-control-sm" [(ngModel)]="form.awbNumber" />
                </div>
              } @else if (form.transportMode === 'Sea') {
                <div class="col-md-4">
                  <label class="form-label small">BL Number *</label>
                  <input class="form-control form-control-sm" [(ngModel)]="form.blNumber" />
                </div>
              } @else {
                <div class="col-md-4">
                  <label class="form-label small">Road Consignment No *</label>
                  <input class="form-control form-control-sm" [(ngModel)]="form.roadConsignmentNo" />
                </div>
              }

              <div class="col-md-2">
                <label class="form-label small">Packages</label>
                <input type="number" min="1" class="form-control form-control-sm" [(ngModel)]="form.packageCount" />
              </div>
              <div class="col-md-2">
                <label class="form-label small">Gross Weight (KG)</label>
                <input type="number" min="0" class="form-control form-control-sm" [(ngModel)]="form.grossWeight" />
              </div>
              <div class="col-md-2">
                <label class="form-label small">Booking Date *</label>
                <input type="date" class="form-control form-control-sm" [(ngModel)]="form.bookingDate" />
              </div>
              <div class="col-md-2">
                <label class="form-label small">Currency</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.currencyCode" />
              </div>
              <div class="col-md-12">
                <label class="form-label small">Cargo Description</label>
                <input class="form-control form-control-sm" [(ngModel)]="form.cargoDescription" />
              </div>
            </div>
            <div class="mt-3">
              <button class="btn btn-success btn-sm" (click)="createBooking()" [disabled]="saving">
                {{ saving ? 'Creating...' : 'Create Shipment' }}
              </button>
            </div>
          </div>
        </div>
      }

      <div class="card border-0 shadow-sm">
        <div class="card-header bg-white d-flex flex-wrap gap-2 align-items-center">
          <input
            class="form-control form-control-sm w-auto"
            style="min-width: 240px;"
            [(ngModel)]="search"
            (ngModelChange)="load()"
            placeholder="Search Shipment #, AWB, BL, Importer..." />
          <select class="form-select form-select-sm w-auto" [(ngModel)]="modeFilter" (ngModelChange)="load()">
            <option value="">All Modes</option>
            <option value="Air">Air</option>
            <option value="Sea">Sea</option>
            <option value="Road">Road</option>
          </select>
        </div>
        <div class="table-responsive">
          <table class="table table-hover align-middle mb-0">
            <thead class="table-light">
              <tr>
                <th>Shipment #</th>
                <th>Importer</th>
                <th>Mode</th>
                <th>Origin &rarr; Destination</th>
                <th>AWB / BL</th>
                <th>Packages / Weight</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              @for (s of shipments; track s.id) {
                <tr>
                  <td>
                    <a [routerLink]="['/cargo-clearance/shipments', s.id]" class="fw-semibold text-decoration-none">
                      {{ s.shipmentNo }}
                    </a>
                  </td>
                  <td>{{ s.importerName }}</td>
                  <td><span class="badge bg-light text-dark border">{{ s.transportMode }}</span></td>
                  <td>{{ s.originCity || s.originCountry || 'Origin' }} &rarr; {{ s.destinationCity }}</td>
                  <td class="small">{{ s.awbNumber || s.blNumber || s.roadConsignmentNo || '—' }}</td>
                  <td class="small">{{ s.packageCount }} pkgs / {{ s.grossWeight ?? 0 }} KG</td>
                  <td><span class="badge bg-primary-subtle text-primary">{{ s.status }}</span></td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="7" class="text-center text-muted py-4">No shipments found.</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
})
export class CargoShipmentsComponent implements OnInit {
  private readonly cargoService = inject(CargoClearanceService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  readonly canManage = this.auth.hasPermission(CARGO_PERMISSIONS.manage);

  shipments: CargoShipmentListItem[] = [];
  importers: CargoImporter[] = [];
  search = '';
  modeFilter = '';
  showForm = false;
  saving = false;
  errorMessage = '';

  form: CreateCargoShipmentRequest = {
    importerId: 0,
    transportMode: 'Air' as CargoTransportMode,
    originCountry: '',
    originCity: '',
    destinationCity: '',
    awbNumber: '',
    blNumber: '',
    roadConsignmentNo: '',
    packageCount: 1,
    grossWeight: 0,
    bookingDate: new Date().toISOString().slice(0, 10),
    currencyCode: '',
    cargoDescription: '',
  };

  ngOnInit(): void {
    if (this.canManage && this.route.snapshot.queryParamMap.get('new') === '1') {
      this.showForm = true;
    }
    this.load();
    this.cargoService
      .getCompanyDefaults()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: d => (this.form.currencyCode ||= d.currencyCode ?? ''),
        // The form still works: the user types the currency.
        error: () => undefined,
      });
    this.cargoService
      .getImporters(undefined, true)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(list => (this.importers = list));
  }

  load(): void {
    this.cargoService
      .getShipments({
        search: this.search || undefined,
        transportMode: this.modeFilter || undefined,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: list => (this.shipments = list),
        error: err => (this.errorMessage = this.extractError(err, 'Failed to load shipments.')),
      });
  }

  createBooking(): void {
    if (!this.canManage) return;
    this.errorMessage = '';
    if (!this.form.importerId) {
      this.errorMessage = 'Please select an importer before creating a shipment.';
      return;
    }
    if (!this.form.destinationCity.trim()) {
      this.errorMessage = 'Destination city is required.';
      return;
    }
    if (this.form.transportMode === 'Air' && !this.form.awbNumber?.trim()) {
      this.errorMessage = 'AWB Number is required for Air shipments.';
      return;
    }
    if (this.form.transportMode === 'Sea' && !this.form.blNumber?.trim()) {
      this.errorMessage = 'BL Number is required for Sea shipments.';
      return;
    }
    if (this.form.transportMode === 'Road' && !this.form.roadConsignmentNo?.trim()) {
      this.errorMessage = 'Road Consignment No is required for Road shipments.';
      return;
    }
    if (!/^[A-Za-z]{3}$/.test((this.form.currencyCode ?? '').trim())) {
      this.errorMessage = 'Enter the currency as a 3-letter code, for example PKR.';
      return;
    }
    if ((this.form.packageCount ?? 0) < 1) {
      this.errorMessage = 'Package count must be at least 1.';
      return;
    }

    this.saving = true;
    this.cargoService
      .createShipment(this.form)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving = false;
          this.showForm = false;
          this.form = {
            ...this.form,
            awbNumber: '',
            blNumber: '',
            roadConsignmentNo: '',
            cargoDescription: '',
          };
          this.load();
        },
        error: err => {
          this.saving = false;
          this.errorMessage = this.extractError(err, 'Failed to create shipment.');
        },
      });
  }

  private extractError(err: unknown, fallback: string): string {
    const e = err as { error?: { detail?: string; title?: string; message?: string; errors?: Record<string, string[]> } };
    if (e?.error?.errors) {
      const first = Object.values(e.error.errors).flat()[0];
      if (first) return first;
    }
    return e?.error?.detail || e?.error?.message || e?.error?.title || fallback;
  }
}
