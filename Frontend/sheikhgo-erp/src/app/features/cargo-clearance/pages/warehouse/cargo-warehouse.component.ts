import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../../core/services/auth.service';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_PERMISSIONS,
  CargoPortalTracking,
  CargoShipmentListItem,
  CargoWarehouseReceipt,
} from '../../models/cargo-clearance.models';

@Component({
  selector: 'app-cargo-warehouse',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    <div class="container-fluid py-3">
      <div class="d-flex flex-wrap justify-content-between align-items-center mb-3 gap-2">
        <div>
          <h4 class="mb-1 fw-bold">Warehouse Handling &amp; Tracking Lookup</h4>
          <p class="text-muted mb-0 small">Package Receiving, Storage Bay Allocation, Damage/Shortage &amp; Shipment Tracking</p>
        </div>
        <div class="d-flex gap-2">
          <a routerLink="/cargo-clearance" class="btn btn-outline-secondary btn-sm">Dashboard</a>
          @if (canManage) {
            <button class="btn btn-primary btn-sm" (click)="showReceiptForm = !showReceiptForm">
              {{ showReceiptForm ? 'Close Form' : '+ Log Gate-In Receipt' }}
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

      @if (showReceiptForm && canManage) {
        <div class="card border-0 shadow-sm mb-4">
          <div class="card-body">
            <h6 class="fw-semibold mb-3">Log Warehouse Gate-In Receipt</h6>
            <div class="row g-2">
              <div class="col-md-3">
                <label class="form-label small">Shipment *</label>
                <select class="form-select form-select-sm" [(ngModel)]="receiptForm.shipmentId">
                  <option [ngValue]="0">Select shipment...</option>
                  @for (s of shipments; track s.id) {
                    <option [ngValue]="s.id">{{ s.shipmentNo }} — {{ s.importerName }}</option>
                  }
                </select>
              </div>
              <div class="col-md-3">
                <label class="form-label small">Warehouse Name *</label>
                <input class="form-control form-control-sm" [(ngModel)]="receiptForm.warehouseName" placeholder="Karachi Bonded WH-1" />
              </div>
              <div class="col-md-2">
                <label class="form-label small">Bay / Rack</label>
                <input class="form-control form-control-sm" [(ngModel)]="receiptForm.storageLocation" placeholder="Bay A-12" />
              </div>
              <div class="col-md-1">
                <label class="form-label small">Received</label>
                <input type="number" min="0" class="form-control form-control-sm" [(ngModel)]="receiptForm.receivedPackages" />
              </div>
              <div class="col-md-1">
                <label class="form-label small">Damaged</label>
                <input type="number" min="0" class="form-control form-control-sm" [(ngModel)]="receiptForm.damagedPackages" />
              </div>
              <div class="col-md-2">
                <label class="form-label small">Short</label>
                <input type="number" min="0" class="form-control form-control-sm" [(ngModel)]="receiptForm.shortPackages" />
              </div>
              <div class="col-md-10">
                <input class="form-control form-control-sm" [(ngModel)]="receiptForm.conditionNotes" placeholder="Condition / inspection notes (optional)" />
              </div>
              <div class="col-md-2">
                <button class="btn btn-success btn-sm w-100" (click)="saveReceipt()" [disabled]="savingReceipt">
                  {{ savingReceipt ? 'Saving...' : 'Save Receipt' }}
                </button>
              </div>
            </div>
          </div>
        </div>
      }

      <div class="card border-0 shadow-sm mb-4">
        <div class="card-body">
          <h6 class="fw-semibold mb-2">Quick Shipment Tracking (SGC-YYYY-NNNNNN)</h6>
          <div class="d-flex gap-2">
            <input
              class="form-control form-control-sm w-auto"
              style="min-width: 260px;"
              [(ngModel)]="trackingNo"
              placeholder="Enter Shipment No (e.g. SGC-2026-000001)" />
            <button class="btn btn-primary btn-sm" (click)="lookupTracking()">Track</button>
          </div>
          @if (tracked) {
            <div class="mt-3 p-3 bg-light rounded small">
              <div class="d-flex justify-content-between align-items-center mb-2">
                <strong>{{ tracked.shipmentNo }} &middot; {{ tracked.importerName }}</strong>
                <span class="badge bg-primary">{{ tracked.status }}</span>
              </div>
              <div>{{ tracked.transportMode }} &middot; {{ tracked.originCity || 'Origin' }} &rarr; {{ tracked.destinationCity }} &middot; {{ tracked.packageCount }} pkgs</div>
              <div class="mt-2">
                @for (ev of tracked.timeline; track ev.id) {
                  <div class="text-muted">{{ ev.eventDate | date: 'short' }} — <strong>{{ ev.newStatus }}</strong> ({{ ev.location || '—' }})</div>
                }
              </div>
            </div>
          }
        </div>
      </div>

      <div class="card border-0 shadow-sm">
        <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">Warehouse Receipts ({{ receipts.length }})</h6></div>
        <div class="table-responsive">
          <table class="table table-sm table-hover align-middle mb-0">
            <thead class="table-light">
              <tr>
                <th>Shipment #</th>
                <th>Warehouse</th>
                <th>Bay / Rack</th>
                <th>Received / Damaged / Short</th>
                <th>Status</th>
                <th>Handed Over To</th>
                <th class="text-end">Action</th>
              </tr>
            </thead>
            <tbody>
              @for (w of receipts; track w.id) {
                <tr>
                  <td><a [routerLink]="['/cargo-clearance/shipments', w.shipmentId]">{{ w.shipmentNo }}</a></td>
                  <td>{{ w.warehouseName }}</td>
                  <td>{{ w.storageLocation || '—' }}</td>
                  <td>{{ w.receivedPackages }} / {{ w.damagedPackages }} / {{ w.shortPackages }}</td>
                  <td>
                    <span
                      class="badge"
                      [class.bg-success]="w.status === 'HandedOver'"
                      [class.bg-info-subtle]="w.status !== 'HandedOver'"
                      [class.text-dark]="w.status !== 'HandedOver'">
                      {{ w.status }}
                    </span>
                  </td>
                  <td>{{ w.handedOverTo || '—' }}</td>
                  <td class="text-end">
                    @if (canManage && w.status !== 'HandedOver') {
                      @if (handoverId === w.id) {
                        <div class="d-inline-flex gap-1 align-items-center">
                          <input
                            class="form-control form-control-sm"
                            style="width: 150px;"
                            [(ngModel)]="handoverRecipient"
                            placeholder="Driver / Receiver" />
                          <button class="btn btn-success btn-sm" (click)="confirmHandover(w.id)">Confirm</button>
                          <button class="btn btn-outline-secondary btn-sm" (click)="handoverId = null">Cancel</button>
                        </div>
                      } @else {
                        <button class="btn btn-outline-primary btn-sm" (click)="startHandover(w.id)">Handover</button>
                      }
                    }
                  </td>
                </tr>
              } @empty {
                <tr><td colspan="7" class="text-center text-muted py-4">No warehouse receipts recorded.</td></tr>
              }
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
})
export class CargoWarehouseComponent implements OnInit {
  private readonly cargoService = inject(CargoClearanceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  readonly canManage = this.auth.hasPermission(CARGO_PERMISSIONS.manage);

  receipts: CargoWarehouseReceipt[] = [];
  shipments: CargoShipmentListItem[] = [];
  trackingNo = '';
  tracked: CargoPortalTracking | null = null;
  showReceiptForm = false;
  savingReceipt = false;
  handoverId: number | null = null;
  handoverRecipient = '';
  errorMessage = '';

  receiptForm = {
    shipmentId: 0,
    warehouseName: '',
    storageLocation: '',
    receivedPackages: 1,
    damagedPackages: 0,
    shortPackages: 0,
    conditionNotes: '',
  };

  ngOnInit(): void {
    this.loadReceipts();
    this.cargoService
      .getShipments()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(list => (this.shipments = list));
  }

  loadReceipts(): void {
    this.cargoService
      .getWarehouseReceipts()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: list => (this.receipts = list),
        error: err => (this.errorMessage = this.extractError(err, 'Failed to load warehouse receipts.')),
      });
  }

  saveReceipt(): void {
    if (!this.canManage) return;
    this.errorMessage = '';
    if (!this.receiptForm.shipmentId || !this.receiptForm.warehouseName.trim()) {
      this.errorMessage = 'Please select a shipment and enter the warehouse name.';
      return;
    }
    this.savingReceipt = true;
    this.cargoService
      .createWarehouseReceipt({
        shipmentId: this.receiptForm.shipmentId,
        warehouseName: this.receiptForm.warehouseName.trim(),
        storageLocation: this.receiptForm.storageLocation.trim() || undefined,
        receivedPackages: this.receiptForm.receivedPackages,
        damagedPackages: this.receiptForm.damagedPackages,
        shortPackages: this.receiptForm.shortPackages,
        conditionNotes: this.receiptForm.conditionNotes.trim() || undefined,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.savingReceipt = false;
          this.showReceiptForm = false;
          this.receiptForm = {
            shipmentId: 0,
            warehouseName: '',
            storageLocation: '',
            receivedPackages: 1,
            damagedPackages: 0,
            shortPackages: 0,
            conditionNotes: '',
          };
          this.loadReceipts();
        },
        error: err => {
          this.savingReceipt = false;
          this.errorMessage = this.extractError(err, 'Failed to save warehouse receipt.');
        },
      });
  }

  startHandover(id: number): void {
    if (!this.canManage) return;
    this.handoverId = id;
    this.handoverRecipient = '';
    this.errorMessage = '';
  }

  confirmHandover(receiptId: number): void {
    if (!this.canManage) return;
    if (!this.handoverRecipient.trim()) {
      this.errorMessage = 'Enter the name of the person or driver receiving the cargo.';
      return;
    }
    this.errorMessage = '';
    this.cargoService
      .handoverWarehouseReceipt(receiptId, this.handoverRecipient.trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.handoverId = null;
          this.handoverRecipient = '';
          this.loadReceipts();
        },
        error: err => (this.errorMessage = this.extractError(err, 'Failed to complete handover.')),
      });
  }

  lookupTracking(): void {
    this.errorMessage = '';
    this.tracked = null;
    if (!this.trackingNo.trim()) {
      this.errorMessage = 'Enter a shipment number to track.';
      return;
    }
    this.cargoService
      .trackByShipmentNo(this.trackingNo.trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => (this.tracked = res),
        error: err => (this.errorMessage = this.extractError(err, 'Shipment not found for that tracking number.')),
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
