import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../../core/services/auth.service';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_PERMISSIONS,
  CargoDemurrageRecord,
  CargoPartner,
  CargoShipmentListItem,
  CargoVendorBill,
} from '../../models/cargo-clearance.models';

@Component({
  selector: 'app-cargo-partners',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    <div class="container-fluid py-3">
      <div class="d-flex flex-wrap justify-content-between align-items-center mb-3 gap-2">
        <div>
          <h4 class="mb-1 fw-bold">Freight Partners, Settlements &amp; Demurrage</h4>
          <p class="text-muted mb-0 small">Freight Forwarders, Clearing Partners, Vendor Bills &amp; Port Delay Alerts</p>
        </div>
        <div class="d-flex gap-2">
          <a routerLink="/cargo-clearance" class="btn btn-outline-secondary btn-sm">Dashboard</a>
          @if (canFinanceManage) {
            <button class="btn btn-outline-primary btn-sm" (click)="showDemurrageForm = !showDemurrageForm">
              {{ showDemurrageForm ? 'Close Demurrage' : '+ Add Demurrage' }}
            </button>
          }
          @if (canManage) {
            <button class="btn btn-primary btn-sm" (click)="showPartnerForm = !showPartnerForm">
              {{ showPartnerForm ? 'Close Form' : '+ New Partner' }}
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

      @if (showPartnerForm && canManage) {
        <div class="card border-0 shadow-sm mb-4">
          <div class="card-body">
            <h6 class="fw-semibold mb-3">Register Freight / Clearing Partner</h6>
            <div class="row g-2">
              <div class="col-md-2">
                <input class="form-control form-control-sm" [(ngModel)]="partnerForm.partnerCode" placeholder="Code (e.g. DXB-01) *" />
              </div>
              <div class="col-md-3">
                <input class="form-control form-control-sm" [(ngModel)]="partnerForm.name" placeholder="Partner Name *" />
              </div>
              <div class="col-md-3">
                <select class="form-select form-select-sm" [(ngModel)]="partnerForm.partnerType">
                  <option value="DubaiFreightForwarder">Dubai Freight Forwarder</option>
                  <option value="UaeCargoCompany">UAE Cargo Company</option>
                  <option value="KarachiClearingPartner">Karachi Clearing Partner</option>
                  <option value="SialkotClearingPartner">Sialkot Clearing Partner</option>
                  <option value="LahoreClearingPartner">Lahore Clearing Partner</option>
                  <option value="TransportCompany">Transport Company</option>
                </select>
              </div>
              <div class="col-md-2">
                <input class="form-control form-control-sm" [(ngModel)]="partnerForm.city" placeholder="City" />
              </div>
              <div class="col-md-3">
                <input class="form-control form-control-sm" aria-label="Country" [(ngModel)]="partnerForm.country" placeholder="Country" />
              </div>
              <div class="col-md-2">
                <input class="form-control form-control-sm" aria-label="Currency" maxlength="3" [(ngModel)]="partnerForm.currencyCode" placeholder="Currency (e.g. AED) *" />
              </div>
              <div class="col-md-2">
                <button class="btn btn-success btn-sm w-100" (click)="savePartner()" [disabled]="savingPartner">
                  {{ savingPartner ? 'Saving...' : 'Save Partner' }}
                </button>
              </div>
            </div>
          </div>
        </div>
      }

      @if (showDemurrageForm && canFinanceManage) {
        <div class="card border-0 shadow-sm mb-4">
          <div class="card-body">
            <h6 class="fw-semibold mb-3">Log Demurrage / Free-Days Rule for Shipment</h6>
            <div class="row g-2">
              <div class="col-md-3">
                <label class="form-label small">Shipment *</label>
                <select class="form-select form-select-sm" [(ngModel)]="demurrageForm.shipmentId">
                  <option [ngValue]="0">Select shipment...</option>
                  @for (s of shipments; track s.id) {
                    <option [ngValue]="s.id">{{ s.shipmentNo }} — {{ s.importerName }}</option>
                  }
                </select>
              </div>
              <div class="col-md-3">
                <label class="form-label small">Port / Airport *</label>
                <input class="form-control form-control-sm" [(ngModel)]="demurrageForm.portOrAirport" placeholder="KICT / JIAP / LHE Airport" />
              </div>
              <div class="col-md-1">
                <label class="form-label small">Free Days</label>
                <input type="number" min="0" class="form-control form-control-sm" [(ngModel)]="demurrageForm.freeDays" />
              </div>
              <div class="col-md-2">
                <label class="form-label small">Arrival Date *</label>
                <input type="date" class="form-control form-control-sm" [(ngModel)]="demurrageForm.arrivedAt" />
              </div>
              <div class="col-md-2">
                <label class="form-label small">Daily Rate *</label>
                <input type="number" min="0" class="form-control form-control-sm" [(ngModel)]="demurrageForm.dailyRate" />
              </div>
              <div class="col-md-1">
                <label class="form-label small">Currency</label>
                <input class="form-control form-control-sm" [(ngModel)]="demurrageForm.currencyCode" />
              </div>
              <div class="col-md-10">
                <input class="form-control form-control-sm" [(ngModel)]="demurrageForm.remarks" placeholder="Remarks (optional)" />
              </div>
              <div class="col-md-2">
                <button class="btn btn-success btn-sm w-100" (click)="saveDemurrage()" [disabled]="savingDemurrage">
                  {{ savingDemurrage ? 'Saving...' : 'Save Rule' }}
                </button>
              </div>
            </div>
          </div>
        </div>
      }

      <div class="row g-3">
        <div class="col-lg-6">
          <div class="card border-0 shadow-sm h-100">
            <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">Partners ({{ partners.length }})</h6></div>
            <div class="table-responsive">
              <table class="table table-sm mb-0">
                <thead class="table-light">
                  <tr>
                    <th>Code</th>
                    <th>Name</th>
                    <th>Type</th>
                    <th>City</th>
                  </tr>
                </thead>
                <tbody>
                  @for (p of partners; track p.id) {
                    <tr>
                      <td class="fw-semibold">{{ p.partnerCode }}</td>
                      <td>{{ p.name }}</td>
                      <td class="small">{{ p.partnerType }}</td>
                      <td>{{ p.city || p.country }}</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="4" class="text-center text-muted py-3">No partners registered.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        </div>

        @if (canFinanceView) {
        <div class="col-lg-6">
          <div class="card border-0 shadow-sm h-100">
            <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">Vendor Bills &amp; Settlements ({{ vendorBills.length }})</h6></div>
            <div class="table-responsive">
              <table class="table table-sm mb-0">
                <thead class="table-light">
                  <tr>
                    <th>Bill #</th>
                    <th>Partner</th>
                    <th>Total</th>
                    <th>Balance</th>
                    <th>Status</th>
                  </tr>
                </thead>
                <tbody>
                  @for (b of vendorBills; track b.id) {
                    <tr>
                      <td class="fw-semibold">{{ b.billNumber }}</td>
                      <td>{{ b.partnerName }}</td>
                      <td>{{ b.totalAmount | currency: b.currencyCode : 'code' : '1.0-2' }}</td>
                      <td class="text-danger">{{ b.balanceAmount | currency: b.currencyCode : 'code' : '1.0-2' }}</td>
                      <td><span class="badge bg-secondary">{{ b.status }}</span></td>
                    </tr>
                  } @empty {
                    <tr><td colspan="5" class="text-center text-muted py-3">No vendor bills recorded.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        </div>
        }
      </div>

      @if (canFinanceView) {
      <div class="card border-0 shadow-sm mt-3">
        <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">Demurrage &amp; Port Delay Alerts ({{ demurrageRecords.length }})</h6></div>
        <div class="table-responsive">
          <table class="table table-sm mb-0">
            <thead class="table-light">
              <tr>
                <th>Shipment #</th>
                <th>Port / Airport</th>
                <th>Free Days</th>
                <th>Free Expiry</th>
                <th>Accrued Demurrage</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              @for (d of demurrageRecords; track d.id) {
                <tr>
                  <td><a [routerLink]="['/cargo-clearance/shipments', d.shipmentId]">{{ d.shipmentNo }}</a></td>
                  <td>{{ d.portOrAirport }}</td>
                  <td>{{ d.freeDays }}</td>
                  <td>{{ d.freeDaysExpiry | date: 'mediumDate' }}</td>
                  <td class="fw-semibold text-danger">{{ d.accruedAmount | currency: d.currencyCode : 'code' : '1.0-2' }}</td>
                  <td><span class="badge bg-warning-subtle text-dark">{{ d.status }}</span></td>
                </tr>
              } @empty {
                <tr><td colspan="6" class="text-center text-muted py-3">No active demurrage records.</td></tr>
              }
            </tbody>
          </table>
        </div>
      </div>
      }
    </div>
  `,
})
export class CargoPartnersComponent implements OnInit {
  private readonly cargoService = inject(CargoClearanceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  readonly canManage = this.auth.hasPermission(CARGO_PERMISSIONS.manage);
  readonly canFinanceView = this.auth.hasPermission(CARGO_PERMISSIONS.financeView);
  readonly canFinanceManage = this.auth.hasPermission(CARGO_PERMISSIONS.financeManage);

  partners: CargoPartner[] = [];
  vendorBills: CargoVendorBill[] = [];
  demurrageRecords: CargoDemurrageRecord[] = [];
  shipments: CargoShipmentListItem[] = [];
  showPartnerForm = false;
  showDemurrageForm = false;
  savingPartner = false;
  savingDemurrage = false;
  errorMessage = '';

  partnerForm = {
    partnerCode: '',
    name: '',
    partnerType: 'DubaiFreightForwarder',
    city: '',
    country: '',
    currencyCode: '',
  };

  demurrageForm = {
    shipmentId: 0,
    portOrAirport: '',
    freeDays: 5,
    arrivedAt: new Date().toISOString().slice(0, 10),
    dailyRate: 0,
    currencyCode: '',
    remarks: '',
  };

  ngOnInit(): void {
    this.load();
    this.cargoService
      .getCompanyDefaults()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: d => {
          this.partnerForm.country ||= d.country ?? '';
          this.partnerForm.currencyCode ||= d.currencyCode ?? '';
          this.demurrageForm.currencyCode ||= d.currencyCode ?? '';
        },
        // The forms still work: the user types the currency.
        error: () => undefined,
      });
  }

  load(): void {
    this.cargoService
      .getPartners()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(list => (this.partners = list));

    if (this.canFinanceView) {
      this.cargoService
        .getVendorBills()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe(list => (this.vendorBills = list));

      this.cargoService
        .getDemurrageRecords()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe(list => (this.demurrageRecords = list));
    }

    if (this.canFinanceManage) {
      this.cargoService
        .getShipments()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe(list => (this.shipments = list));
    }
  }

  savePartner(): void {
    if (!this.canManage) return;
    this.errorMessage = '';
    if (!this.partnerForm.partnerCode.trim() || !this.partnerForm.name.trim()) {
      this.errorMessage = 'Partner Code and Partner Name are required.';
      return;
    }
    if (!/^[A-Za-z]{3}$/.test(this.partnerForm.currencyCode.trim())) {
      this.errorMessage = 'Enter the partner currency as a 3-letter code, for example AED.';
      return;
    }
    this.savingPartner = true;
    this.cargoService
      .createPartner(this.partnerForm)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.savingPartner = false;
          this.showPartnerForm = false;
          this.partnerForm.partnerCode = '';
          this.partnerForm.name = '';
          this.load();
        },
        error: err => {
          this.savingPartner = false;
          this.errorMessage = this.extractError(err, 'Failed to save partner.');
        },
      });
  }

  saveDemurrage(): void {
    if (!this.canFinanceManage) return;
    this.errorMessage = '';
    if (!this.demurrageForm.shipmentId || !this.demurrageForm.portOrAirport.trim()) {
      this.errorMessage = 'Please select a shipment and enter the port or airport.';
      return;
    }
    if (!/^[A-Za-z]{3}$/.test(this.demurrageForm.currencyCode.trim())) {
      this.errorMessage = 'Enter the currency as a 3-letter code, for example PKR.';
      return;
    }
    if (this.demurrageForm.freeDays < 0 || this.demurrageForm.dailyRate < 0) {
      this.errorMessage = 'Free days and daily rate must be zero or greater.';
      return;
    }
    this.savingDemurrage = true;
    this.cargoService
      .createDemurrageRecord({
        ...this.demurrageForm,
        remarks: this.demurrageForm.remarks || undefined,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.savingDemurrage = false;
          this.showDemurrageForm = false;
          this.demurrageForm = {
            shipmentId: 0,
            portOrAirport: '',
            freeDays: 5,
            arrivedAt: new Date().toISOString().slice(0, 10),
            dailyRate: 0,
            currencyCode: this.demurrageForm.currencyCode,
            remarks: '',
          };
          this.load();
        },
        error: err => {
          this.savingDemurrage = false;
          this.errorMessage = this.extractError(err, 'Failed to log demurrage record.');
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
