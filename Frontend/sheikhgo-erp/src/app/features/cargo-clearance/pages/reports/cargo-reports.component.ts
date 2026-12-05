import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../../core/services/auth.service';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_PERMISSIONS,
  CargoNotificationRule,
  CargoOutstandingImporter,
  CargoPswAuthorization,
  CargoRevenueSummary,
  CargoShipmentReportRow,
} from '../../models/cargo-clearance.models';

@Component({
  selector: 'app-cargo-reports',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    <div class="container-fluid py-3">
      <div class="d-flex flex-wrap justify-content-between align-items-center mb-3 gap-2">
        <div>
          <h4 class="mb-1 fw-bold">CargoClear ERP — Reports, PSW &amp; Notifications</h4>
          <p class="text-muted mb-0 small">Shipment Register, Customer Outstanding, Revenue Summary, PSW Authorizations &amp; Alerts</p>
        </div>
        <div class="d-flex gap-2">
          <a routerLink="/cargo-clearance" class="btn btn-outline-secondary btn-sm">Dashboard</a>
          @if (canFinanceView) {
            <button class="btn btn-outline-primary btn-sm" (click)="exportRegisterCsv()">Export CSV</button>
          }
        </div>
      </div>

      @if (canFinanceView && revenueSummary) {
        <div class="row g-3 mb-4">
          <div class="col-md-3">
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <div class="text-muted small">Shipments ({{ revenueSummary.windowLabel }})</div>
                <div class="fs-4 fw-bold">{{ revenueSummary.totalShipments }}</div>
              </div>
            </div>
          </div>
          <div class="col-md-3">
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <div class="text-muted small">Service Revenue ({{ revenueSummary.windowLabel }})</div>
                <div class="fs-4 fw-bold text-primary">{{ revenueSummary.totalServiceRevenue | currency: revenueSummary.currencyCode : 'code' : '1.0-2' }}</div>
              </div>
            </div>
          </div>
          <div class="col-md-3">
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <div class="text-muted small">Pass-Through Duty ({{ revenueSummary.windowLabel }})</div>
                <div class="fs-4 fw-bold">{{ revenueSummary.totalPassThroughDuty | currency: revenueSummary.currencyCode : 'code' : '1.0-2' }}</div>
              </div>
            </div>
          </div>
          <div class="col-md-3">
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <div class="text-muted small">Gross Profit ({{ revenueSummary.windowLabel }})</div>
                <div class="fs-4 fw-bold text-success">{{ revenueSummary.grossProfit | currency: revenueSummary.currencyCode : 'code' : '1.0-2' }}</div>
              </div>
            </div>
          </div>
        </div>
      }

      <div class="card border-0 shadow-sm mb-4">
        <div class="card-header bg-white d-flex flex-wrap gap-2 align-items-center justify-content-between">
          <h6 class="mb-0 fw-semibold">Shipment Register</h6>
          <div class="d-flex gap-2">
            <input type="date" class="form-control form-control-sm" [(ngModel)]="fromDate" />
            <input type="date" class="form-control form-control-sm" [(ngModel)]="toDate" />
            <button class="btn btn-primary btn-sm" (click)="loadReports()">Apply</button>
          </div>
        </div>
        <div class="table-responsive">
          <table class="table table-sm table-hover align-middle mb-0">
            <thead class="table-light">
              <tr>
                <th>Shipment #</th>
                <th>Importer</th>
                <th>Mode</th>
                <th>Destination</th>
                <th>Status</th>
                @if (canFinanceView) {
                  <th>Invoiced</th>
                  <th>Balance</th>
                }
              </tr>
            </thead>
            <tbody>
              @for (r of register; track r.shipmentId) {
                <tr>
                  <td><a [routerLink]="['/cargo-clearance/shipments', r.shipmentId]">{{ r.shipmentNo }}</a></td>
                  <td>{{ r.importerName }}</td>
                  <td>{{ r.transportMode }}</td>
                  <td>{{ r.destinationCity }}</td>
                  <td><span class="badge bg-primary-subtle text-primary">{{ r.status }}</span></td>
                  @if (canFinanceView) {
                    <td>{{ r.totalInvoiced | currency: r.currencyCode : 'code' : '1.0-2' }}</td>
                    <td class="fw-semibold">{{ r.balanceAmount | currency: r.currencyCode : 'code' : '1.0-2' }}</td>
                  }
                </tr>
              } @empty {
                <tr><td [attr.colspan]="canFinanceView ? 7 : 5" class="text-center text-muted py-3">No shipments in selected range.</td></tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      <div class="row g-3">
        @if (canFinanceView) {
        <div class="col-md-6">
          <div class="card border-0 shadow-sm h-100">
            <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">Customer Outstanding ({{ outstanding.length }})</h6></div>
            <div class="card-body p-0">
              <table class="table table-sm mb-0">
                <thead class="table-light">
                  <tr>
                    <th>Importer</th>
                    <th>Open</th>
                    <th>Outstanding</th>
                  </tr>
                </thead>
                <tbody>
                  @for (o of outstanding; track o.importerId) {
                    <tr>
                      <td>{{ o.importerCode }} — {{ o.companyName }}</td>
                      <td>{{ o.openInvoices }}</td>
                      <td class="fw-semibold text-danger">{{ o.outstandingBalance | currency: o.currencyCode : 'code' : '1.0-2' }}</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="3" class="text-center text-muted py-3">No outstanding balances.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        </div>
        }
        <div class="col-md-6" [class.col-md-12]="!canFinanceView">
          <div class="card border-0 shadow-sm h-100">
            <div class="card-header bg-white"><h6 class="mb-0 fw-semibold">PSW Authorizations ({{ pswAuthorizations.length }}) &amp; Notification Rules ({{ notificationRules.length }})</h6></div>
            <div class="card-body small">
              @for (p of pswAuthorizations; track p.id) {
                <div class="border-bottom py-1 d-flex justify-content-between">
                  <span><strong>{{ p.importerName }}</strong> &middot; PSW: {{ p.pswTraderId }}</span>
                  <span class="badge bg-success-subtle text-dark">{{ p.status }}</span>
                </div>
              } @empty {
                <div class="text-muted mb-2">No PSW Trader authorizations recorded yet.</div>
              }
              <hr />
              @for (n of notificationRules; track n.id) {
                <div class="border-bottom py-1 d-flex justify-content-between">
                  <span>{{ n.eventCode }} &rarr; {{ n.recipientRole }} ({{ n.channel }})</span>
                  <span class="badge" [class.bg-success]="n.isEnabled" [class.bg-secondary]="!n.isEnabled">{{ n.isEnabled ? 'Enabled' : 'Disabled' }}</span>
                </div>
              } @empty {
                <div class="text-muted">No custom notification rules configured.</div>
              }
            </div>
          </div>
        </div>
      </div>
    </div>
  `,
})
export class CargoReportsComponent implements OnInit {
  private readonly cargoService = inject(CargoClearanceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  readonly canFinanceView = this.auth.hasPermission(CARGO_PERMISSIONS.financeView);

  fromDate = '';
  toDate = '';
  register: CargoShipmentReportRow[] = [];
  outstanding: CargoOutstandingImporter[] = [];
  revenueSummary: CargoRevenueSummary | null = null;
  pswAuthorizations: CargoPswAuthorization[] = [];
  notificationRules: CargoNotificationRule[] = [];

  ngOnInit(): void {
    this.loadReports();
  }

  loadReports(): void {
    this.cargoService
      .getShipmentRegisterReport(this.fromDate || undefined, this.toDate || undefined)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(list => (this.register = list));

    if (this.canFinanceView) {
      this.cargoService
        .getRevenueSummaryReport(this.fromDate || undefined, this.toDate || undefined)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe(res => (this.revenueSummary = res));

      this.cargoService
        .getOutstandingReport()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe(list => (this.outstanding = list));
    }

    this.cargoService
      .getPswAuthorizations()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(list => (this.pswAuthorizations = list));

    this.cargoService
      .getNotificationRules()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(list => (this.notificationRules = list));
  }

  exportRegisterCsv(): void {
    if (!this.canFinanceView) return;
    const headers = ['ShipmentNo', 'Importer', 'Mode', 'Destination', 'Status', 'Currency', 'Invoiced', 'Paid', 'Balance'];
    const rows = this.register.map(r => [
      r.shipmentNo,
      `"${r.importerName.replace(/"/g, '""')}"`,
      r.transportMode,
      r.destinationCity,
      r.status,
      r.currencyCode,
      r.totalInvoiced,
      r.totalPaid,
      r.balanceAmount,
    ]);
    const csv = [headers.join(','), ...rows.map(r => r.join(','))].join('\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `cargo-shipment-register-${new Date().toISOString().slice(0, 10)}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }
}
