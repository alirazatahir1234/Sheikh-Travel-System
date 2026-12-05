import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../../core/services/auth.service';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_PERMISSIONS,
  CargoBranchPerformance,
  CargoChargeCategory,
  CargoExchangeRate,
} from '../../models/cargo-clearance.models';

@Component({
  selector: 'app-cargo-settings',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    <div class="container-fluid py-3">
      <div class="d-flex justify-content-between align-items-center mb-3">
        <div>
          <h4 class="mb-1 fw-bold">CargoClear ERP — Configuration &amp; Branch Performance</h4>
          <p class="text-muted mb-0 small">Multi-Currency Exchange Rates, Charge Categories &amp; City/Branch Volume</p>
        </div>
        <a routerLink="/cargo-clearance" class="btn btn-outline-secondary btn-sm">Dashboard</a>
      </div>

      <div class="row g-3 mb-3">
        @if (canFinanceView) {
        <div class="col-lg-6">
          <div class="card border-0 shadow-sm h-100">
            <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">Exchange Rates ({{ exchangeRates.length }})</h6></div>
            <div class="card-body">
              <div class="row g-2 mb-3">
                <div class="col-md-3">
                  <input class="form-control form-control-sm" [(ngModel)]="rateForm.fromCurrency" placeholder="From (AED)" />
                </div>
                <div class="col-md-3">
                  <input class="form-control form-control-sm" [(ngModel)]="rateForm.toCurrency" placeholder="To (PKR)" />
                </div>
                <div class="col-md-3">
                  <input type="number" class="form-control form-control-sm" [(ngModel)]="rateForm.rate" placeholder="Rate" />
                </div>
                @if (canFinanceManage) {
                  <div class="col-md-3">
                    <button class="btn btn-primary btn-sm w-100" (click)="addRate()">Add Rate</button>
                  </div>
                }
              </div>
              <table class="table table-sm mb-0">
                <thead class="table-light">
                  <tr>
                    <th>Pair</th>
                    <th>Rate</th>
                    <th>Effective Date</th>
                  </tr>
                </thead>
                <tbody>
                  @for (r of exchangeRates; track r.id) {
                    <tr>
                      <td class="fw-semibold">{{ r.fromCurrency }} &rarr; {{ r.toCurrency }}</td>
                      <td>{{ r.rate }}</td>
                      <td class="small">{{ r.effectiveDate | date: 'mediumDate' }}</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="3" class="text-center text-muted py-3">No exchange rates configured.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        </div>
        }

        <div class="col-lg-6">
          <div class="card border-0 shadow-sm h-100">
            <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">Charge Categories ({{ chargeCategories.length }})</h6></div>
            <div class="card-body">
              <div class="row g-2 mb-3">
                <div class="col-md-3">
                  <input class="form-control form-control-sm" [(ngModel)]="catForm.categoryCode" placeholder="Code *" />
                </div>
                <div class="col-md-4">
                  <input class="form-control form-control-sm" [(ngModel)]="catForm.categoryName" placeholder="Name *" />
                </div>
                <div class="col-md-3 d-flex align-items-center">
                  <label class="form-check-label small">
                    <input type="checkbox" class="form-check-input me-1" [(ngModel)]="catForm.isPassThrough" />
                    Pass-Through
                  </label>
                </div>
                @if (canManage) {
                  <div class="col-md-2">
                    <button class="btn btn-primary btn-sm w-100" (click)="addCategory()">Add</button>
                  </div>
                }
              </div>
              <table class="table table-sm mb-0">
                <thead class="table-light">
                  <tr>
                    <th>Code</th>
                    <th>Name</th>
                    <th>Type</th>
                  </tr>
                </thead>
                <tbody>
                  @for (c of chargeCategories; track c.id) {
                    <tr>
                      <td class="fw-semibold">{{ c.categoryCode }}</td>
                      <td>{{ c.categoryName }}</td>
                      <td>
                        <span class="badge" [class.bg-warning-subtle]="c.isPassThrough" [class.text-dark]="c.isPassThrough" [class.bg-primary-subtle]="!c.isPassThrough" [class.text-primary]="!c.isPassThrough">
                          {{ c.isPassThrough ? 'Pass-Through' : 'Service' }}
                        </span>
                      </td>
                    </tr>
                  } @empty {
                    <tr><td colspan="3" class="text-center text-muted py-3">No charge categories configured.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        </div>
      </div>

      @if (canFinanceView) {
      <div class="card border-0 shadow-sm">
        <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">Branch / Destination Performance</h6></div>
        <div class="table-responsive">
          <table class="table table-sm mb-0">
            <thead class="table-light">
              <tr>
                <th>City / Station</th>
                <th>Total Shipments</th>
                <th>Released / Delivered</th>
                <th>Total Invoiced</th>
              </tr>
            </thead>
            <tbody>
              @for (b of branchPerformance; track b.destinationCity) {
                <tr>
                  <td class="fw-semibold">{{ b.destinationCity }}</td>
                  <td>{{ b.totalShipments }}</td>
                  <td>{{ b.releasedOrDelivered }}</td>
                  <td>{{ b.totalInvoiced | currency: b.currencyCode : 'code' : '1.0-2' }}</td>
                </tr>
              } @empty {
                <tr><td colspan="4" class="text-center text-muted py-3">No branch data yet.</td></tr>
              }
            </tbody>
          </table>
        </div>
      </div>
      }
    </div>
  `,
})
export class CargoSettingsComponent implements OnInit {
  private readonly cargoService = inject(CargoClearanceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  readonly canFinanceView = this.auth.hasPermission(CARGO_PERMISSIONS.financeView);
  readonly canFinanceManage = this.auth.hasPermission(CARGO_PERMISSIONS.financeManage);
  readonly canManage = this.auth.hasPermission(CARGO_PERMISSIONS.manage);

  exchangeRates: CargoExchangeRate[] = [];
  chargeCategories: CargoChargeCategory[] = [];
  branchPerformance: CargoBranchPerformance[] = [];

  rateForm = {
    fromCurrency: 'AED',
    toCurrency: 'PKR',
    rate: 76,
    effectiveDate: new Date().toISOString().slice(0, 10),
  };

  catForm = {
    categoryCode: '',
    categoryName: '',
    isPassThrough: false,
    defaultCurrencyCode: 'PKR',
  };

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    if (this.canFinanceView) {
      this.cargoService
        .getExchangeRates()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe(list => (this.exchangeRates = list));
    }

    this.cargoService
      .getChargeCategories()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(list => (this.chargeCategories = list));

    if (this.canFinanceView) {
      this.cargoService
        .getBranchPerformance()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe(list => (this.branchPerformance = list));
    }
  }

  addRate(): void {
    if (!this.canFinanceManage) return;
    if (!this.rateForm.fromCurrency || !this.rateForm.rate) return;
    this.cargoService
      .createExchangeRate(this.rateForm)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.load());
  }

  addCategory(): void {
    if (!this.canManage) return;
    if (!this.catForm.categoryCode || !this.catForm.categoryName) return;
    this.cargoService
      .createChargeCategory(this.catForm)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.catForm.categoryCode = '';
        this.catForm.categoryName = '';
        this.load();
      });
  }
}
