import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable, catchError, forkJoin, of, throwError } from 'rxjs';
import { AuthService } from '../../../../core/services/auth.service';
import { ModuleNotInPlanComponent } from '../../../../core/subscription/module-not-in-plan.component';
import { isModuleNotLicensed } from '../../../../core/subscription/subscription.util';
import { apiErrorMessage } from '../../../../core/utils/api-error.util';
import { CargoClearanceService } from '../../services/cargo-clearance.service';
import {
  CARGO_MODULE_CODE,
  CARGO_PERMISSIONS,
  CargoDashboardSummary,
  CargoDemurrageRecord,
  CargoFollowUpTask,
  CargoShipmentListItem,
} from '../../models/cargo-clearance.models';

@Component({
  selector: 'app-cargo-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule, ModuleNotInPlanComponent],
  styleUrl: '../../cargo-clearance.scss',
  template: `
    @if (state === 'not-in-plan') {
      <sgs-module-not-in-plan [module]="moduleCode" />
    } @else {
    <div class="container-fluid py-3">
      <div class="d-flex flex-wrap justify-content-between align-items-center mb-4 gap-2">
        <div>
          <h4 class="mb-1 fw-bold">CargoClear ERP — Operations Dashboard</h4>
          <p class="text-muted mb-0 small">International Cargo, Customs Clearance, Duty &amp; Tax, Release &amp; Delivery</p>
        </div>
        <div class="d-flex flex-wrap gap-2">
          <a routerLink="/cargo-clearance/importers" class="btn btn-outline-secondary btn-sm">Importers</a>
          <a routerLink="/cargo-clearance/follow-ups" class="btn btn-outline-secondary btn-sm">Follow-ups</a>
          <a routerLink="/cargo-clearance/partners" class="btn btn-outline-secondary btn-sm">Partners &amp; Demurrage</a>
          @if (canManage && state === 'ready') {
            <a routerLink="/cargo-clearance/shipments" [queryParams]="{ new: 1 }" class="btn btn-primary btn-sm">+ New Shipment</a>
          }
        </div>
      </div>

      @if (state === 'loading') {
        <div class="text-center text-muted py-5" role="status">
          <span class="spinner-border spinner-border-sm me-2" aria-hidden="true"></span>Loading the cargo dashboard…
        </div>
      }

      @if (state === 'error') {
        <div class="alert alert-warning mb-3 d-flex justify-content-between align-items-center gap-2" role="alert">
          <span>{{ loadError }}</span>
          <button type="button" class="btn btn-outline-secondary btn-sm" (click)="loadAll()">Retry</button>
        </div>
      }

      @if (state === 'ready') {
      <!-- KPI Summary Cards (window labels come from the summary) -->
      <div class="row g-3 mb-4">
        <div class="col-md-4 col-xl-2">
          <div class="card h-100">
            <div class="card-body">
              <div class="text-muted small">Active Shipments ({{ summary.windowLabel }})</div>
              <div class="fs-3 fw-bold mt-1">{{ summary.totalShipments }}</div>
            </div>
          </div>
        </div>
        <div class="col-md-4 col-xl-2">
          <div class="card h-100">
            <div class="card-body">
              <div class="text-muted small">In Transit ({{ summary.windowLabel }})</div>
              <div class="fs-3 fw-bold text-info mt-1">{{ summary.inTransitCount }}</div>
            </div>
          </div>
        </div>
        <div class="col-md-4 col-xl-2">
          <div class="card h-100">
            <div class="card-body">
              <div class="text-muted small">Pending Clearance ({{ summary.windowLabel }})</div>
              <div class="fs-3 fw-bold text-warning mt-1">{{ summary.pendingClearance }}</div>
            </div>
          </div>
        </div>
        <div class="col-md-4 col-xl-2">
          <div class="card h-100">
            <div class="card-body">
              <div class="text-muted small">Released / Delivered ({{ summary.windowLabel }})</div>
              <div class="fs-3 fw-bold text-success mt-1">{{ summary.releasedCargo }}</div>
            </div>
          </div>
        </div>
        <div class="col-md-4 col-xl-2">
          <div class="card h-100">
            <div class="card-body">
              <div class="text-muted small">Demurrage Alerts (Active)</div>
              <div class="fs-3 fw-bold text-danger mt-1">{{ demurrageNote ? '—' : demurrageAlerts.length }}</div>
              @if (demurrageNote) { <div class="small text-muted">{{ demurrageNote }}</div> }
            </div>
          </div>
        </div>
        <div class="col-md-4 col-xl-2">
          <div class="card h-100">
            <div class="card-body">
              <div class="text-muted small">Open Follow-ups ({{ summary.windowLabel }})</div>
              <div class="fs-3 fw-bold text-primary mt-1">{{ summary.openFollowUpTasks }}</div>
            </div>
          </div>
        </div>
      </div>

      <!-- Clearance Lifecycle Pipeline -->
      <div class="card mb-4">
        <div class="card-header d-flex justify-content-between align-items-center">
          <h6 class="mb-0 fw-semibold">Clearance Lifecycle Pipeline</h6>
          <span class="small text-muted">Booked &rarr; In Transit &rarr; Arrived &rarr; Customs &rarr; Released &rarr; Delivered</span>
        </div>
        <div class="card-body">
          <div class="cargo-pipeline">
            @for (stage of pipelineStages; track stage.key) {
              <a routerLink="/cargo-clearance/shipments" class="cargo-pipeline-step text-decoration-none">
                <div class="small text-muted">{{ stage.label }}</div>
                <div class="fs-4 fw-bold mt-1">{{ stage.count }}</div>
              </a>
            }
          </div>
        </div>
      </div>

      <!-- Operational Widgets: Mode Split + Upcoming Follow-ups & Demurrage -->
      <div class="row g-3 mb-4">
        <div class="col-lg-6">
          <div class="card h-100">
            <div class="card-header d-flex justify-content-between align-items-center">
              <h6 class="mb-0 fw-semibold">Transport Mode Split</h6>
              <a routerLink="/cargo-clearance/warehouse" class="small text-decoration-none">Warehouse &amp; Tracking</a>
            </div>
            <div class="card-body">
              @for (m of modeSplit; track m.mode) {
                <div class="mb-3">
                  <div class="d-flex justify-content-between small mb-1">
                    <span class="fw-semibold">{{ m.mode }} Cargo</span>
                    <span class="text-muted">{{ m.count }} ({{ m.percent }}%)</span>
                  </div>
                  <div class="cargo-progress">
                    <div class="cargo-progress-bar" [style.width.%]="m.percent"></div>
                  </div>
                </div>
              }
            </div>
          </div>
        </div>

        <div class="col-lg-6">
          <div class="card h-100">
            <div class="card-header d-flex justify-content-between align-items-center">
              <h6 class="mb-0 fw-semibold">Follow-ups &amp; Demurrage Alerts</h6>
              <div class="d-flex gap-2">
                <a routerLink="/cargo-clearance/follow-ups" class="small text-decoration-none">Follow-ups</a>
                <a routerLink="/cargo-clearance/partners" class="small text-decoration-none">Demurrage</a>
              </div>
            </div>
            <div class="card-body">
              @for (t of openTasks.slice(0, 4); track t.id) {
                <div class="d-flex justify-content-between align-items-center border-bottom py-2 small">
                  <div>
                    <a [routerLink]="['/cargo-clearance/shipments', t.shipmentId]" class="fw-semibold text-decoration-none">{{ t.shipmentNo || ('#' + t.shipmentId) }}</a>
                    &middot; {{ t.taskTitle }}
                  </div>
                  <span class="badge bg-warning-subtle">{{ t.priority }}</span>
                </div>
              } @empty {
                <div class="small text-muted py-2">{{ tasksUnavailable ? 'Follow-up tasks could not be loaded.' : 'No open follow-up tasks right now.' }}</div>
              }

              @if (demurrageAlerts.length > 0) {
                <div class="mt-2">
                  @for (d of demurrageAlerts.slice(0, 2); track d.id) {
                    <div class="d-flex justify-content-between align-items-center py-1 small text-danger">
                      <span>Demurrage: <strong>{{ d.shipmentNo }}</strong> ({{ d.portOrAirport }})</span>
                      <span>{{ d.accruedAmount | currency: d.currencyCode : 'code' : '1.0-2' }}</span>
                    </div>
                  }
                </div>
              }
            </div>
          </div>
        </div>
      </div>

      <!-- Recent Shipments Table with Filters & Actionable Empty State -->
      <div class="card">
        <div class="card-header d-flex flex-wrap justify-content-between align-items-center gap-2">
          <h6 class="mb-0 fw-semibold">Recent Shipments</h6>
          <div class="d-flex flex-wrap gap-2 align-items-center">
            <input
              class="form-control w-auto"
              style="min-width: 200px;"
              [(ngModel)]="search"
              placeholder="Search # / Importer / AWB..." />
            <select class="form-select w-auto" [(ngModel)]="modeFilter">
              <option value="">All Modes</option>
              <option value="Air">Air</option>
              <option value="Sea">Sea</option>
              <option value="Road">Road</option>
            </select>
            <select class="form-select w-auto" [(ngModel)]="statusFilter">
              <option value="">All Statuses</option>
              <option value="BookingConfirmed">Booked</option>
              <option value="InTransit">In Transit</option>
              <option value="Arrived">Arrived</option>
              <option value="UnderAssessment">Under Assessment</option>
              <option value="DutyPending">Duty Pending</option>
              <option value="CargoReleased">Released</option>
              <option value="Delivered">Delivered</option>
            </select>
            <a routerLink="/cargo-clearance/shipments" class="small text-decoration-none">View all</a>
          </div>
        </div>
        <div class="table-responsive">
          <table class="table table-hover mb-0">
            <thead>
              <tr>
                <th>Shipment #</th>
                <th>Importer</th>
                <th>Mode</th>
                <th>Route</th>
                <th>Reference</th>
                <th>Status</th>
                <th>Booking Date</th>
              </tr>
            </thead>
            <tbody>
              @for (s of filteredShipments; track s.id) {
                <tr>
                  <td>
                    <a [routerLink]="['/cargo-clearance/shipments', s.id]" class="fw-semibold text-decoration-none">
                      {{ s.shipmentNo }}
                    </a>
                  </td>
                  <td>{{ s.importerName }}</td>
                  <td><span class="badge bg-secondary">{{ s.transportMode }}</span></td>
                  <td>{{ s.originCity || s.originCountry || 'Origin' }} &rarr; {{ s.destinationCity }}</td>
                  <td class="small text-muted">{{ s.awbNumber || s.blNumber || s.roadConsignmentNo || '—' }}</td>
                  <td><span class="badge bg-primary-subtle">{{ s.status }}</span></td>
                  <td class="small">{{ s.bookingDate | date: 'mediumDate' }}</td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="7" class="text-center py-4">
                    <div class="fw-semibold mb-1">No shipments recorded yet</div>
                    <div class="small text-muted mb-3">Make sure a company is selected in the top bar, then create your first import booking.</div>
                    @if (canManage) {
                      <a routerLink="/cargo-clearance/shipments" [queryParams]="{ new: 1 }" class="btn btn-primary btn-sm">+ New Shipment</a>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>
      }
    </div>
    }
  `,
})
export class CargoDashboardComponent implements OnInit {
  private readonly cargoService = inject(CargoClearanceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);

  readonly canManage = this.auth.hasPermission(CARGO_PERMISSIONS.manage);
  /** Demurrage is a finance figure: the API answers 403 without this permission, so it is not asked for. */
  readonly canFinanceView = this.auth.hasPermission(CARGO_PERMISSIONS.financeView);
  readonly moduleCode = CARGO_MODULE_CODE;

  /**
   * One state for the page: figures are shown only when they were loaded ('ready'), never as
   * zeros while loading or after a failure. 'not-in-plan' = the API answered 402
   * MODULE_NOT_LICENSED; nothing of the module is offered then, create actions included.
   */
  state: 'loading' | 'ready' | 'not-in-plan' | 'error' = 'loading';

  summary: CargoDashboardSummary = {
    totalShipments: 0,
    pendingClearance: 0,
    releasedCargo: 0,
    inTransitCount: 0,
    openFollowUpTasks: 0,
    activeImporters: 0,
    windowLabel: 'All time',
  };
  allShipments: CargoShipmentListItem[] = [];
  openTasks: CargoFollowUpTask[] = [];
  demurrageAlerts: CargoDemurrageRecord[] = [];
  loadError = '';
  /** A secondary list that failed says so instead of reading as "none". */
  tasksUnavailable = false;
  /** Why the demurrage figure is a dash, or '' when it is a real count. */
  demurrageNote = '';

  search = '';
  modeFilter = '';
  statusFilter = '';

  get filteredShipments(): CargoShipmentListItem[] {
    const q = this.search.trim().toLowerCase();
    return this.allShipments
      .filter(s => !this.modeFilter || s.transportMode === this.modeFilter)
      .filter(s => !this.statusFilter || s.status === this.statusFilter)
      .filter(
        s =>
          !q ||
          s.shipmentNo.toLowerCase().includes(q) ||
          s.importerName.toLowerCase().includes(q) ||
          (s.awbNumber || '').toLowerCase().includes(q) ||
          (s.blNumber || '').toLowerCase().includes(q)
      )
      .slice(0, 10);
  }

  get pipelineStages() {
    const count = (statuses: string[]) =>
      this.allShipments.filter(s => statuses.includes(s.status)).length;
    return [
      { key: 'booked', label: 'Booked', count: count(['Draft', 'BookingConfirmed', 'DocumentsPending', 'DocumentsVerified']) },
      { key: 'transit', label: 'In Transit', count: count(['InTransit']) },
      { key: 'arrived', label: 'Arrived', count: count(['Arrived']) },
      { key: 'customs', label: 'Customs', count: count(['UnderAssessment', 'DutyPending', 'Examination', 'CustomsApproved']) },
      { key: 'released', label: 'Released', count: count(['CargoReleased', 'DeliveryPending', 'OutForDelivery']) },
      { key: 'delivered', label: 'Delivered', count: count(['Delivered']) },
    ];
  }

  get modeSplit() {
    const total = this.allShipments.length || 1;
    return (['Air', 'Sea', 'Road'] as const).map(mode => {
      const count = this.allShipments.filter(s => s.transportMode === mode).length;
      return { mode, count, percent: this.allShipments.length ? Math.round((count / total) * 100) : 0 };
    });
  }

  ngOnInit(): void {
    this.loadAll();
  }

  loadAll(): void {
    this.state = 'loading';
    this.loadError = '';
    // The summary and the shipments carry the page; follow-ups and demurrage are extras that
    // may fail on their own.
    forkJoin({
      summary: this.cargoService.getDashboardSummary(),
      shipments: this.cargoService.getShipments(),
      tasks: this.optional(this.cargoService.getFollowUpTasks(undefined, 'Open')),
      demurrage: this.canFinanceView
        ? this.optional(this.cargoService.getDemurrageRecords('Active'))
        : of<CargoDemurrageRecord[]>([]),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => {
          this.summary = res.summary;
          this.allShipments = res.shipments;
          this.openTasks = res.tasks ?? [];
          this.tasksUnavailable = res.tasks === null;
          this.demurrageAlerts = res.demurrage ?? [];
          this.demurrageNote = !this.canFinanceView
            ? 'Needs the cargo finance permission'
            : res.demurrage === null ? 'Could not be loaded' : '';
          this.state = 'ready';
        },
        error: err => {
          if (isModuleNotLicensed(err)) {
            this.state = 'not-in-plan';
            return;
          }
          this.loadError = apiErrorMessage(err, 'The cargo dashboard could not be loaded. Please try again.');
          this.state = 'error';
        },
      });
  }

  /** Null when the list failed. "Not in the plan" is never swallowed: it decides the whole page. */
  private optional<T>(source: Observable<T[]>): Observable<T[] | null> {
    return source.pipe(catchError(err => (isModuleNotLicensed(err) ? throwError(() => err) : of(null))));
  }
}
