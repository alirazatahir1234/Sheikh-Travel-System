import { ChangeDetectionStrategy, Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { SgDatePipe } from '../core/format';
import { queryParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';
import { ServiceApi } from './service-api.service';
import { MaintenanceRequestItem, RequestStatus, VehicleOption } from './service.models';
import { kmText } from './service.util';

const CATEGORIES = ['Engine', 'Transmission', 'Brake', 'Tire', 'Electrical', 'Battery', 'AC', 'Body Damage', 'Inspection', 'Oil Change', 'Breakdown', 'Other'];

/** Requests: a request is approved before it becomes a work order (approval is never skipped). */
@Component({
  selector: 'sg-service-requests',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, SgDatePipe, DialogComponent],
  template: `
    <main class="page-body">
      <div class="chips" role="group" aria-label="Filter requests">
        @for (f of filters; track f.label) { <button type="button" class="chip" [attr.aria-pressed]="status() === f.value" (click)="status.set(f.value)">{{ f.label }}</button> }
      </div>
      @if (error()) { <div class="banner bad" role="alert">{{ error() }}</div> }
      <section class="card clip"><div class="tbl-wrap"><table class="tbl">
        <thead><tr><th>Request</th><th>Vehicle</th><th>Issue</th><th>Driver</th><th>Status</th><th>Raised</th><th class="r">Action</th></tr></thead>
        <tbody>
          @for (r of rows(); track r.id) {
            <tr [class.hl]="r.id === highlight()">
              <td><b>{{ r.requestNumber }}</b><div class="muted small">{{ r.priority }} · {{ r.requestType }}</div></td>
              <td><b>{{ r.vehicleRegistration || r.vehicleName }}</b>@if (r.odometerKm) { <div class="muted small">{{ km(r.odometerKm) }}</div> }</td>
              <td><b>{{ r.issueCategory }}</b><div class="muted small">{{ r.description }}</div></td>
              <td>{{ r.driverName ?? '—' }}</td>
              <td><span class="pill sq st">{{ r.status === 'PendingApproval' ? 'Awaiting approval' : r.status }}</span>@if (r.rejectionReason) { <div class="muted small">{{ r.rejectionReason }}</div> }</td>
              <td>{{ r.createdAt | sgDate: 'd MMM, h:mm a' }}</td>
              <td class="r">
                @if (r.workOrderId) { <a class="btn sm" [routerLink]="['/fleet-v2/service/work-orders', r.workOrderId]">Open WO</a> }
                @else if ((r.status === 'Open' || r.status === 'PendingApproval') && canApprove) {
                  <button type="button" class="btn sm" [disabled]="busy()" (click)="approve(r)">Approve</button>
                  <button type="button" class="btn sm ghost" [disabled]="busy()" (click)="rejecting.set(r)">Reject</button>
                } @else if (r.status === 'Approved' && canManageWo) {
                  <button type="button" class="btn sm primary" [disabled]="busy()" (click)="convert(r)">Create work order</button>
                } @else if (r.status === 'Open' || r.status === 'PendingApproval') { <span class="muted small">Waiting for approval</span> }
              </td>
            </tr>
          } @empty { <tr><td colspan="7" class="empty">{{ loading() ? 'Loading…' : 'No requests here.' }}</td></tr> }
        </tbody></table></div></section>
    </main>

    @if (rejecting(); as r) {
      <sg-dialog [title]="'Reject ' + r.requestNumber + '?'" (closed)="rejecting.set(null)">
        <label class="field">Reason<input [(ngModel)]="rejectReason" maxlength="500" /></label>
        <ng-container foot><button type="button" class="btn" (click)="rejecting.set(null)">Cancel</button>
          <button type="button" class="btn primary" [disabled]="!rejectReason.trim() || busy()" (click)="reject(r)">Reject</button></ng-container>
      </sg-dialog>
    }
    @if (creating()) {
      <sg-dialog title="Report an issue" (closed)="closeNew()">
        <label class="field">Vehicle
          <select [(ngModel)]="nVehicle" (blur)="touched.vehicle = true">
            <option [ngValue]="null">Choose a vehicle…</option>
            @for (v of vehicles(); track v.vehicleId) { <option [ngValue]="v.vehicleId">{{ v.registrationNumber || v.vehicleCode || v.name }}{{ v.registrationNumber ? ' · ' + v.name : '' }}</option> }
          </select>
          @if (touched.vehicle && !nVehicle) { <span class="err">Choose a vehicle.</span> }</label>
        <div class="two">
          <label class="field">Issue<select [(ngModel)]="nCategory">@for (c of categories; track c) { <option [value]="c">{{ c }}</option> }</select></label>
          <label class="field">Priority
            <select [(ngModel)]="nPriority" (blur)="touched.priority = true">
              <option value="">Choose…</option><option>Low</option><option>Medium</option><option>High</option><option>Critical</option>
            </select>
            @if (touched.priority && !nPriority) { <span class="err">Choose a priority.</span> }</label>
        </div>
        <label class="field">What is wrong?<textarea rows="3" [(ngModel)]="nText" maxlength="2000" (blur)="touched.text = true"></textarea>
          @if (touched.text && nText.trim().length < 10) { <span class="err">Describe it in at least 10 characters.</span> }</label>
        <label class="field">Odometer (km, optional)<input type="number" min="0" [(ngModel)]="nOdometer" /></label>
        <p class="muted small">The driver is filled in from the vehicle's current assignment. Photos can be added on the work order.</p>
        <ng-container foot><button type="button" class="btn" (click)="closeNew()">Cancel</button>
          <button type="button" class="btn primary" [disabled]="busy() || !newValid()" (click)="create()">Send request</button></ng-container>
      </sg-dialog>
    }`,
  styles: ['.clip{overflow:hidden}.small{font-size:12px}.r{text-align:right;white-space:nowrap}.chips{display:flex;flex-wrap:wrap;gap:6px}.st{background:#F1F5F4;color:var(--sg-ink-2)}tr.hl td{background:var(--sg-selected)}.two{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr);gap:10px}.two input,.two select{min-width:0;width:100%;box-sizing:border-box}.err{color:var(--bad-fg);font-size:12px}'],
})
export class ServiceRequestsPage {
  private readonly api = inject(ServiceApi);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  private readonly newParam = queryParam('new');
  private readonly idParam = queryParam('id');
  readonly canApprove = this.auth.hasPermission('Maintenance.Request.Approve');
  readonly canManageWo = this.auth.hasPermission('Maintenance.WorkOrder.Manage');
  readonly categories = CATEGORIES;
  readonly filters: { label: string; value: RequestStatus | null }[] = [
    { label: 'All', value: null }, { label: 'Open', value: 'Open' }, { label: 'Awaiting approval', value: 'PendingApproval' },
    { label: 'Approved', value: 'Approved' }, { label: 'Converted', value: 'Converted' }, { label: 'Completed', value: 'Completed' }, { label: 'Rejected', value: 'Rejected' },
  ];
  readonly status = signal<RequestStatus | null>(null);
  readonly rows = signal<MaintenanceRequestItem[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly rejecting = signal<MaintenanceRequestItem | null>(null);
  readonly creating = signal(false);
  readonly vehicles = signal<VehicleOption[]>([]);
  readonly highlight = signal<number | null>(null);
  rejectReason = '';
  nVehicle: number | null = null; nCategory = 'Other'; nPriority = ''; nText = ''; nOdometer: number | null = null;
  touched = { vehicle: false, priority: false, text: false };

  constructor() {
    effect(() => { this.status(); this.tenant.version(); untracked(() => this.load()); });
    effect(() => { if (this.newParam()) untracked(() => this.openNew()); });
    effect(() => { const id = Number(this.idParam()); untracked(() => this.highlight.set(id > 0 ? id : null)); });
  }

  load(): void {
    this.loading.set(true); this.error.set(null);
    this.api.requests({ status: this.status(), pageSize: 100 }).subscribe({
      next: (p) => { this.rows.set(p.items); this.loading.set(false); },
      error: (e) => { this.loading.set(false); this.error.set(apiErrorMessage(e)); },
    });
  }

  private act<T>(obs: import('rxjs').Observable<T>, ok: string, then?: (v: T) => void): void {
    this.busy.set(true);
    obs.subscribe({
      next: (v) => { this.busy.set(false); this.toast.show(ok); then ? then(v) : this.load(); },
      error: (e) => { this.busy.set(false); this.toast.error(apiErrorMessage(e)); },
    });
  }

  approve(r: MaintenanceRequestItem): void { this.act(this.api.approveRequest(r.id), `${r.requestNumber} approved`); }
  reject(r: MaintenanceRequestItem): void { this.rejecting.set(null); this.act(this.api.rejectRequest(r.id, this.rejectReason.trim()), `${r.requestNumber} rejected`); this.rejectReason = ''; }
  convert(r: MaintenanceRequestItem): void {
    this.act(this.api.convertRequest(r.id), 'Work order created', (id) => void this.router.navigate(['/fleet-v2/service/work-orders', id]));
  }

  openNew(): void {
    this.creating.set(true);
    if (!this.vehicles().length) this.api.vehicles().subscribe({ next: (v) => this.vehicles.set(v), error: () => this.vehicles.set([]) });
  }
  closeNew(): void {
    this.creating.set(false);
    this.touched = { vehicle: false, priority: false, text: false };
    void this.router.navigate([], { queryParams: { new: null }, queryParamsHandling: 'merge', replaceUrl: true });
  }
  newValid(): boolean { return !!this.nVehicle && !!this.nPriority && this.nText.trim().length >= 10; }
  create(): void {
    if (!this.newValid()) return;
    this.act(this.api.createRequest({
      vehicleId: this.nVehicle!, requestType: this.nCategory === 'Breakdown' ? 'Breakdown' : 'Corrective', priority: this.nPriority,
      issueCategory: this.nCategory, description: this.nText.trim(), odometerKm: this.nOdometer,
    }), 'Request sent', () => { this.nVehicle = null; this.nText = ''; this.nOdometer = null; this.nPriority = ''; this.closeNew(); this.load(); });
  }

  km = kmText;
}
