import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../../../../core/services/auth.service';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_PERMISSIONS,
  CargoDelivery,
  CargoInvoice,
  CargoShipmentDetail,
  CargoShipmentProfitability,
  CargoShipmentStatus,
  CustomsChannel,
  CustomsDeclarationDetail,
} from '../../models/cargo-clearance.models';
import { getCargoShipmentTabs } from '../../models/cargo-shipment-tabs';

@Component({
  selector: 'app-cargo-shipment-detail',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    <div class="container-fluid py-3">
      <div class="d-flex justify-content-between align-items-center mb-3">
        <div>
          <a routerLink="/cargo-clearance/shipments" class="small text-decoration-none">&larr; Back to Shipments</a>
          <h4 class="mb-0 fw-bold mt-1">{{ detail?.summary?.shipmentNo || 'Shipment Details' }}</h4>
        </div>
        @if (detail) {
          <span class="badge bg-primary fs-6">{{ detail.summary.status }}</span>
        }
      </div>

      @if (errorMessage) {
        <div class="alert alert-danger py-2 px-3 small d-flex justify-content-between align-items-center mb-3" role="alert">
          <span>{{ errorMessage }}</span>
          @if (detail) {
            <button type="button" class="btn-close btn-sm" aria-label="Close message" (click)="errorMessage = ''"></button>
          } @else if (shipmentId) {
            <button type="button" class="btn btn-outline-danger btn-sm" (click)="load(shipmentId)">Try again</button>
          }
        </div>
      } @else if (loading && !detail) {
        <p class="text-muted small" role="status">Loading shipment...</p>
      }

      @if (detail) {
        <ul class="nav nav-tabs mb-3">
          @for (tab of tabs; track tab.key) {
            <li class="nav-item">
              <button
                type="button"
                class="nav-link"
                [class.active]="activeTab === tab.key"
                (click)="activeTab = tab.key">
                {{ tab.label }}
              </button>
            </li>
          }
        </ul>

        @switch (activeTab) {
          @case ('overview') {
            <div class="row g-3">
              <div class="col-md-6">
                <div class="card border-0 shadow-sm h-100">
                  <div class="card-body">
                    <h6 class="fw-semibold mb-3">Shipment Overview</h6>
                    <dl class="row mb-0 small">
                      <dt class="col-sm-4">Importer</dt>
                      <dd class="col-sm-8">{{ detail.summary.importerName }}</dd>
                      <dt class="col-sm-4">Transport Mode</dt>
                      <dd class="col-sm-8">{{ detail.summary.transportMode }}</dd>
                      <dt class="col-sm-4">Route</dt>
                      <dd class="col-sm-8">{{ detail.summary.originCity }} &rarr; {{ detail.summary.destinationCity }}</dd>
                      <dt class="col-sm-4">Reference</dt>
                      <dd class="col-sm-8">{{ detail.summary.awbNumber || detail.summary.blNumber || detail.summary.roadConsignmentNo || '—' }}</dd>
                      <dt class="col-sm-4">Description</dt>
                      <dd class="col-sm-8">{{ detail.cargoDescription || '—' }}</dd>
                    </dl>
                  </div>
                </div>
              </div>
              <div class="col-md-6">
                <div class="card border-0 shadow-sm h-100">
                  <div class="card-body">
                    <h6 class="fw-semibold mb-3">Update Tracking Status</h6>
                    @if (canManage) {
                      <div class="mb-2">
                        <select class="form-select form-select-sm" [(ngModel)]="newStatus">
                          @for (st of statuses; track st) {
                            <option [value]="st">{{ st }}</option>
                          }
                        </select>
                      </div>
                      <div class="mb-2">
                        <input class="form-control form-control-sm" [(ngModel)]="trackingLocation" placeholder="Location (e.g. Karachi Port / Jinnah Airport)" />
                      </div>
                      <div class="mb-2">
                        <input class="form-control form-control-sm" [(ngModel)]="trackingRemarks" placeholder="Remarks" />
                      </div>
                      <button class="btn btn-primary btn-sm" (click)="addTracking()">Record Status Update</button>
                    } @else {
                      <div class="text-muted small">You have view-only access to tracking.</div>
                    }
                  </div>
                </div>
              </div>
            </div>
          }
          @case ('cargo') {
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <h6 class="fw-semibold mb-3">Cargo Packages ({{ detail.packages.length }})</h6>
                <table class="table table-sm mb-0">
                  <thead>
                    <tr>
                      <th>Type</th>
                      <th>Qty</th>
                      <th>Weight (KG)</th>
                      <th>Volume (CBM)</th>
                      <th>Marks</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (p of detail.packages; track p.id) {
                      <tr>
                        <td>{{ p.packageType }}</td>
                        <td>{{ p.quantity }}</td>
                        <td>{{ p.weightKg ?? '—' }}</td>
                        <td>{{ p.volumeCbm ?? '—' }}</td>
                        <td>{{ p.marksAndNumbers || '—' }}</td>
                      </tr>
                    } @empty {
                      <tr><td colspan="5" class="text-muted text-center py-3">No package breakdown recorded.</td></tr>
                    }
                  </tbody>
                </table>
              </div>
            </div>
          }
          @case ('customs') {
            <div class="card border-0 shadow-sm mb-3">
              <div class="card-body">
                <h6 class="fw-semibold mb-3">File Goods Declaration (GD / SD)</h6>
                @if (canCustomsManage) {
                <div class="row g-2">
                  <div class="col-md-2">
                    <select class="form-select form-select-sm" [(ngModel)]="gdForm.declarationType">
                      <option value="GD">GD</option>
                      <option value="SD">SD</option>
                    </select>
                  </div>
                  <div class="col-md-3">
                    <input class="form-control form-control-sm" [(ngModel)]="gdForm.gdNumber" placeholder="GD / SD Number *" />
                  </div>
                  <div class="col-md-3">
                    <input class="form-control form-control-sm" [(ngModel)]="gdForm.customsStation" placeholder="Station (e.g. KICT / JIAP)" />
                  </div>
                  <div class="col-md-2">
                    <select class="form-select form-select-sm" [(ngModel)]="gdForm.customsChannel">
                      <option value="Green">Green</option>
                      <option value="Yellow">Yellow</option>
                      <option value="Red">Red</option>
                    </select>
                  </div>
                  <div class="col-md-2">
                    <button class="btn btn-primary btn-sm w-100" (click)="fileDeclaration()">File GD</button>
                  </div>
                </div>
                }
              </div>
            </div>

            @for (d of declarations; track d.id) {
              <div class="card border-0 shadow-sm mb-3">
                <div class="card-body">
                  <div class="d-flex justify-content-between align-items-center mb-2">
                    <div>
                      <strong>{{ d.declarationType }}: {{ d.gdNumber }}</strong>
                      <span class="text-muted small ms-2">{{ d.customsStation }} &middot; {{ d.gdDate | date: 'mediumDate' }}</span>
                    </div>
                    <div class="d-flex gap-2">
                      <span class="badge bg-info-subtle text-dark">{{ d.customsChannel }} Channel</span>
                      <span class="badge bg-primary">{{ d.status }}</span>
                    </div>
                  </div>
                  @if (d.release) {
                    <div class="alert alert-success py-2 small mb-0">
                      Released: <strong>{{ d.release.releaseReference }}</strong>
                      @if (d.release.gatePassNo) { &middot; Gate Pass: <strong>{{ d.release.gatePassNo }}</strong> }
                    </div>
                  } @else {
                    @if (canCustomsManage) {
                    <div class="row g-2 mt-2">
                      <div class="col-md-4">
                        <input class="form-control form-control-sm" [(ngModel)]="releaseRef" placeholder="Release Order Reference *" />
                      </div>
                      <div class="col-md-4">
                        <input class="form-control form-control-sm" [(ngModel)]="gatePassNo" placeholder="Gate Pass No" />
                      </div>
                      <div class="col-md-4">
                        <button class="btn btn-success btn-sm" (click)="recordRelease(d.id)">Record Release Order</button>
                      </div>
                    </div>
                    }
                  }
                </div>
              </div>
            } @empty {
              <div class="card border-0 shadow-sm">
                <div class="card-body text-muted small">No customs declarations filed yet.</div>
              </div>
            }
          }
          @case ('documents') {
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <h6 class="fw-semibold mb-3">Import Documents ({{ detail.documents.length }})</h6>
                @for (d of detail.documents; track d.id) {
                  <div class="d-flex justify-content-between align-items-center border-bottom py-2 small">
                    <div>
                      <strong>{{ d.documentType }}</strong> &middot; {{ d.fileName }}
                    </div>
                    <div class="d-flex align-items-center gap-2">
                      <span class="badge bg-secondary">{{ d.verificationStatus }}</span>
                      @if (canDocumentsManage && d.verificationStatus !== 'Verified') {
                        <button class="btn btn-outline-success btn-sm py-0" (click)="verifyDoc(d.id, 'Verified')">Verify</button>
                        <button class="btn btn-outline-danger btn-sm py-0" (click)="verifyDoc(d.id, 'Rejected')">Reject</button>
                      }
                    </div>
                  </div>
                } @empty {
                  <div class="text-muted small">No documents uploaded yet.</div>
                }
              </div>
            </div>
          }
          @case ('duty') {
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <h6 class="fw-semibold mb-3">Customs Duty &amp; Tax Assessments</h6>
                @for (d of declarations; track d.id) {
                  <div class="mb-3">
                    <div class="fw-semibold small mb-2">{{ d.declarationType }} {{ d.gdNumber }}</div>
                    @for (a of d.assessments; track a.id) {
                      <div class="border rounded p-2 mb-2 small">
                        <div class="d-flex justify-content-between">
                          <span>Assessment: <strong>{{ a.assessmentReference || ('#' + a.id) }}</strong></span>
                          <span>Total: <strong>{{ a.totalAssessedAmount | currency: a.currencyCode : 'code' : '1.0-2' }}</strong> ({{ a.status }})</span>
                        </div>
                        <ul class="mb-1 mt-1">
                          @for (l of a.lines; track l.id) {
                            <li>{{ l.taxType }}: {{ l.amount | currency: l.currencyCode : 'code' : '1.0-2' }}</li>
                          }
                        </ul>
                      </div>
                    } @empty {
                      <div class="text-muted small">No assessments recorded for this declaration.</div>
                    }
                  </div>
                } @empty {
                  <div class="text-muted small">File a Goods Declaration in Tab 4 first to record duty &amp; tax assessments.</div>
                }
              </div>
            </div>
          }
          @case ('billing') {
            @if (profitability) {
              <div class="row g-3 mb-3">
                <div class="col-md-3">
                  <div class="card border-0 shadow-sm">
                    <div class="card-body">
                      <div class="text-muted small">Pass-Through Duty/Tax</div>
                      <div class="fs-5 fw-bold">{{ profitability.totalPassThroughCost | currency: profitability.currencyCode : 'code' : '1.0-2' }}</div>
                    </div>
                  </div>
                </div>
                <div class="col-md-3">
                  <div class="card border-0 shadow-sm">
                    <div class="card-body">
                      <div class="text-muted small">Operating Cost</div>
                      <div class="fs-5 fw-bold">{{ profitability.totalOperatingCost | currency: profitability.currencyCode : 'code' : '1.0-2' }}</div>
                    </div>
                  </div>
                </div>
                <div class="col-md-3">
                  <div class="card border-0 shadow-sm">
                    <div class="card-body">
                      <div class="text-muted small">Service Revenue</div>
                      <div class="fs-5 fw-bold text-primary">{{ profitability.totalServiceRevenue | currency: profitability.currencyCode : 'code' : '1.0-2' }}</div>
                    </div>
                  </div>
                </div>
                <div class="col-md-3">
                  <div class="card border-0 shadow-sm">
                    <div class="card-body">
                      <div class="text-muted small">Gross Profit</div>
                      <div class="fs-5 fw-bold text-success">{{ profitability.grossProfit | currency: profitability.currencyCode : 'code' : '1.0-2' }}</div>
                    </div>
                  </div>
                </div>
              </div>
            }
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <h6 class="fw-semibold mb-3">Cargo Invoices ({{ invoices.length }})</h6>
                @for (inv of invoices; track inv.id) {
                  <div class="border rounded p-2 mb-2 small d-flex justify-content-between align-items-center">
                    <div>
                      <strong>{{ inv.invoiceNo }}</strong> ({{ inv.invoiceType }}) &middot; {{ inv.invoiceDate | date: 'mediumDate' }}
                    </div>
                    <div>
                      Total: <strong>{{ inv.totalAmount | currency: inv.currencyCode : 'code' : '1.0-2' }}</strong>
                      &middot; Balance: <strong>{{ inv.balanceAmount | currency: inv.currencyCode : 'code' : '1.0-2' }}</strong>
                      <span class="badge bg-secondary ms-2">{{ inv.status }}</span>
                    </div>
                  </div>
                } @empty {
                  <div class="text-muted small">No invoices generated for this shipment yet.</div>
                }
              </div>
            </div>
          }
          @case ('payments') {
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <h6 class="fw-semibold mb-3">Customer Payments</h6>
                @for (inv of invoices; track inv.id) {
                  <div class="mb-3">
                    <div class="small fw-semibold mb-1">{{ inv.invoiceNo }} (Balance: {{ inv.balanceAmount | currency: inv.currencyCode : 'code' : '1.0-2' }})</div>
                    @for (p of inv.payments; track p.id) {
                      <div class="small border-bottom py-1 d-flex justify-content-between">
                        <span>{{ p.paymentMethod }} &middot; {{ p.referenceNo || '—' }}</span>
                        <span>{{ p.amount | currency: p.currencyCode : 'code' : '1.0-2' }} ({{ p.status }})</span>
                      </div>
                    } @empty {
                      <div class="small text-muted">No payments recorded against this invoice.</div>
                    }
                  </div>
                } @empty {
                  <div class="text-muted small">No invoices found.</div>
                }
              </div>
            </div>
          }
          @case ('delivery') {
            <div class="card border-0 shadow-sm mb-3">
              <div class="card-body">
                <h6 class="fw-semibold mb-3">Schedule Local Delivery</h6>
                @if (canManage) {
                <div class="row g-2">
                  <div class="col-md-4">
                    <input class="form-control form-control-sm" [(ngModel)]="delForm.deliveryAddress" placeholder="Delivery Address *" />
                  </div>
                  <div class="col-md-2">
                    <input class="form-control form-control-sm" [(ngModel)]="delForm.city" placeholder="City" />
                  </div>
                  <div class="col-md-2">
                    <input class="form-control form-control-sm" [(ngModel)]="delForm.vehicleNo" placeholder="Vehicle #" />
                  </div>
                  <div class="col-md-2">
                    <input class="form-control form-control-sm" [(ngModel)]="delForm.driverName" placeholder="Driver Name" />
                  </div>
                  <div class="col-md-2">
                    <button class="btn btn-primary btn-sm w-100" (click)="scheduleDelivery()">Schedule</button>
                  </div>
                </div>
                }
              </div>
            </div>

            @for (del of deliveries; track del.id) {
              <div class="card border-0 shadow-sm mb-2">
                <div class="card-body small">
                  <div class="d-flex justify-content-between align-items-center">
                    <div>
                      <strong>{{ del.deliveryAddress }}</strong> ({{ del.city || '—' }})
                      <div class="text-muted">Vehicle: {{ del.vehicleNo || '—' }} &middot; Driver: {{ del.driverName || '—' }}</div>
                    </div>
                    <span class="badge bg-info-subtle text-dark">{{ del.status }}</span>
                  </div>
                  @if (canManage && del.status !== 'Delivered') {
                    <div class="row g-2 mt-2">
                      <div class="col-md-5">
                        <input class="form-control form-control-sm" [(ngModel)]="receivedBy" placeholder="Received By (Customer Name) *" />
                      </div>
                      <div class="col-md-3">
                        <button class="btn btn-success btn-sm" (click)="completeDelivery(del.id)">Mark Delivered (POD)</button>
                      </div>
                    </div>
                  } @else {
                    <div class="text-success mt-1">Delivered to <strong>{{ del.receivedBy }}</strong> on {{ del.deliveredAt | date: 'medium' }}</div>
                  }
                </div>
              </div>
            } @empty {
              <div class="card border-0 shadow-sm">
                <div class="card-body text-muted small">No deliveries scheduled yet.</div>
              </div>
            }
          }
          @case ('history') {
            <div class="card border-0 shadow-sm">
              <div class="card-body">
                <h6 class="fw-semibold mb-3">Tracking &amp; Activity History</h6>
                @for (ev of detail.trackingHistory; track ev.id) {
                  <div class="border-start border-2 border-primary ps-3 mb-3">
                    <div class="fw-semibold small">{{ ev.newStatus }} <span class="text-muted fw-normal">({{ ev.source }})</span></div>
                    <div class="small text-muted">{{ ev.eventDate | date: 'medium' }} &middot; {{ ev.location || '—' }}</div>
                    @if (ev.remarks) {
                      <div class="small">{{ ev.remarks }}</div>
                    }
                  </div>
                } @empty {
                  <div class="text-muted small">No tracking events recorded.</div>
                }
              </div>
            </div>
          }
          @default {
            <div class="card border-0 shadow-sm">
              <div class="card-body text-muted small">
                International Freight partner details: {{ detail.freightPartnerName || 'Not assigned' }}.
              </div>
            </div>
          }
        }
      }
    </div>
  `,
})
export class CargoShipmentDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly cargoService = inject(CargoClearanceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  detail: CargoShipmentDetail | null = null;
  declarations: CustomsDeclarationDetail[] = [];
  invoices: CargoInvoice[] = [];
  profitability: CargoShipmentProfitability | null = null;
  deliveries: CargoDelivery[] = [];

  shipmentId = 0;
  loading = false;
  errorMessage = '';

  activeTab = 'overview';
  newStatus: CargoShipmentStatus = 'InTransit';
  trackingLocation = '';
  trackingRemarks = '';

  gdForm = {
    declarationType: 'GD',
    gdNumber: '',
    gdDate: new Date().toISOString().slice(0, 10),
    customsStation: 'Karachi Port (KICT)',
    customsChannel: 'Yellow' as CustomsChannel,
  };
  releaseRef = '';
  gatePassNo = '';

  delForm = {
    deliveryAddress: '',
    city: '',
    vehicleNo: '',
    driverName: '',
  };
  receivedBy = '';

  readonly tabs = getCargoShipmentTabs(permission => this.auth.hasPermission(permission));
  readonly canManage = this.auth.hasPermission(CARGO_PERMISSIONS.manage);
  readonly canCustomsManage = this.auth.hasPermission(CARGO_PERMISSIONS.customsManage);
  readonly canDocumentsManage = this.auth.hasPermission(CARGO_PERMISSIONS.documentsManage);

  readonly statuses: CargoShipmentStatus[] = [
    'BookingConfirmed',
    'DocumentsPending',
    'DocumentsVerified',
    'InTransit',
    'Arrived',
    'UnderAssessment',
    'DutyPending',
    'Examination',
    'CustomsApproved',
    'CargoReleased',
    'DeliveryPending',
    'OutForDelivery',
    'Delivered',
    'OnHold',
    'Cancelled',
  ];

  ngOnInit(): void {
    this.shipmentId = Number(this.route.snapshot.paramMap.get('id')) || 0;
    if (this.shipmentId) this.load(this.shipmentId);
    else this.errorMessage = 'This shipment address is not valid. Go back to the list and open it again.';
  }

  load(id: number): void {
    this.loading = true;
    const failed = this.fail('Some details of this shipment could not be loaded. Refresh the page to try again.');

    this.cargoService
      .getShipmentById(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => {
          this.loading = false;
          this.detail = res;
        },
        error: err => {
          this.loading = false;
          this.errorMessage =
            (err as { status?: number })?.status === 404
              ? 'This shipment was not found. It may belong to another company.'
              : this.extractError(err, 'The shipment could not be loaded. Check your connection and try again.');
        },
      });

    this.cargoService
      .getCustomsByShipment(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: list => (this.declarations = list), error: failed });

    if (this.auth.hasPermission(CARGO_PERMISSIONS.financeView)) {
      this.cargoService
        .getInvoicesByShipment(id)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({ next: list => (this.invoices = list), error: failed });

      this.cargoService
        .getProfitability(id)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({ next: res => (this.profitability = res), error: failed });
    }

    this.cargoService
      .getDeliveriesByShipment(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: list => (this.deliveries = list), error: failed });
  }

  addTracking(): void {
    if (!this.detail || !this.canManage) return;
    const id = this.detail.summary.id;
    this.cargoService
      .addTrackingEvent(id, {
        newStatus: this.newStatus,
        location: this.trackingLocation || undefined,
        remarks: this.trackingRemarks || undefined,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.trackingRemarks = '';
          this.load(id);
        },
        error: this.fail('The status could not be changed.'),
      });
  }

  fileDeclaration(): void {
    if (!this.detail || !this.canCustomsManage || !this.gdForm.gdNumber) return;
    const id = this.detail.summary.id;
    this.cargoService
      .createDeclaration({ shipmentId: id, ...this.gdForm })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.gdForm.gdNumber = '';
          this.load(id);
        },
        error: this.fail('The declaration could not be filed.'),
      });
  }

  recordRelease(declarationId: number): void {
    if (!this.detail || !this.canCustomsManage || !this.releaseRef) return;
    const id = this.detail.summary.id;
    this.cargoService
      .recordRelease({
        declarationId,
        releaseReference: this.releaseRef,
        gatePassNo: this.gatePassNo || undefined,
        releaseDate: new Date().toISOString(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.releaseRef = '';
          this.gatePassNo = '';
          this.load(id);
        },
        error: this.fail('The release could not be recorded.'),
      });
  }

  verifyDoc(docId: number, status: 'Verified' | 'Rejected'): void {
    if (!this.detail || !this.canDocumentsManage) return;
    const id = this.detail.summary.id;
    this.cargoService
      .verifyDocument(docId, status)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: () => this.load(id), error: this.fail('The document could not be updated.') });
  }

  scheduleDelivery(): void {
    if (!this.detail || !this.canManage || !this.delForm.deliveryAddress) return;
    const id = this.detail.summary.id;
    this.cargoService
      .scheduleDelivery({ shipmentId: id, ...this.delForm })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.delForm.deliveryAddress = '';
          this.load(id);
        },
        error: this.fail('The delivery could not be scheduled.'),
      });
  }

  completeDelivery(deliveryId: number): void {
    if (!this.detail || !this.canManage || !this.receivedBy) return;
    const id = this.detail.summary.id;
    this.cargoService
      .completeDelivery(deliveryId, { receivedBy: this.receivedBy })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.receivedBy = '';
          this.load(id);
        },
        error: this.fail('The delivery could not be completed.'),
      });
  }

  /** Clears the last message, then shows why the API refused, for example "Duty on this shipment is not fully paid yet." */
  private fail(fallback: string): (err: unknown) => void {
    this.errorMessage = '';
    return err => (this.errorMessage ||= this.extractError(err, fallback));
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
