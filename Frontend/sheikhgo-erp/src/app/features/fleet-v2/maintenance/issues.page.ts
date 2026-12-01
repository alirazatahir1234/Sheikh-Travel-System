import { ChangeDetectionStrategy, Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { MaintenanceRequest } from '../../../core/models/maintenance.model';
import { ago, fmtDate } from '../core/format';
import { queryParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';
import { MaintenanceApi } from './maintenance-api.service';
import { ServiceUi } from './service-ui';

const STATUS_FILTERS = [
  { key: 'Open', label: 'New' }, { key: 'PendingApproval', label: 'Pending approval' }, { key: 'Approved', label: 'Approved' },
  { key: 'InProgress', label: 'In progress' }, { key: 'Converted', label: 'Work order made' }, { key: 'Rejected', label: 'Rejected' }, { key: '', label: 'All' },
];

const STATUS_CLS: Record<string, string> = {
  Open: 'warn', PendingApproval: 'warn', Approved: 'teal', InProgress: 'teal', Converted: 'ok', Rejected: 'bad', Cancelled: 'neutral', Closed: 'neutral',
};

/** Issue reports from drivers and staff: triage → approve / reject → one-click work order. */
@Component({
  selector: 'sg-service-issues',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, DialogComponent],
  template: `
    <main class="page-body">
      <div class="toolbar">
        <div class="chips">@for (f of filters; track f.key) { <button type="button" class="chip" [attr.aria-pressed]="status() === f.key" (click)="pick(f.key)">{{ f.label }}</button> }</div>
        <span class="spacer"></span>
        <label class="search" style="width:min(320px,100%)"><input type="search" placeholder="Request number, vehicle, issue…" [ngModel]="search()" (ngModelChange)="onSearch($event)" aria-label="Search requests" /></label>
      </div>

      <section class="card clip">
        <div class="tbl-wrap"><table class="tbl" style="min-width:960px">
          <thead><tr><th>Request</th><th>Vehicle</th><th>Issue</th><th>Priority</th><th>Reported by</th><th>Status</th><th class="r">Action</th></tr></thead>
          <tbody>
            @for (r of items(); track r.id) {
              <tr>
                <td><button type="button" class="linkish" (click)="openDetail(r)">{{ r.requestNumber }}</button><div class="sub">{{ agoTxt(r.requestDate || r.createdAt) }}</div></td>
                <td><a class="strong" [routerLink]="['/fleet-v2/service/vehicles', r.vehicleId]">{{ r.vehicleRegistration || r.vehicleName }}</a></td>
                <td><b>{{ r.issueCategory }}</b>{{ r.requestType === 'Breakdown' ? ' · breakdown' : '' }}<div class="sub clamp">{{ r.description }}</div></td>
                <td><span class="pill sq" [class.bad]="r.priority === 'Critical' || r.priority === 'High'" [class.warn]="r.priority === 'Medium'" [class.neutral]="r.priority === 'Low'">{{ r.priority }}</span></td>
                <td>{{ r.driverName || '—' }}</td>
                <td><span class="pill sq" [class]="cls(r.status)">{{ label(r.status) }}</span></td>
                <td class="r acts">
                  @if (r.workOrderId) { <a class="btn sm" [routerLink]="['/fleet-v2/service/work-orders', r.workOrderId]">Open WO</a> }
                  @else if (canApprove(r)) {
                    <button type="button" class="btn sm" [disabled]="busy() === r.id || tenant.readOnly()" (click)="rejectOpen.set(r)">Reject</button>
                    <button type="button" class="btn sm primary" [disabled]="busy() === r.id || tenant.readOnly()" (click)="approve(r)">Approve</button>
                  } @else if (canConvert(r)) {
                    <button type="button" class="btn sm primary" [disabled]="busy() === r.id || tenant.readOnly()" (click)="convert(r)">Create WO</button>
                  }
                </td>
              </tr>
            } @empty { <tr><td colspan="7" class="empty">{{ loading() ? 'Loading…' : 'No issue reports here.' }}</td></tr> }
          </tbody>
        </table></div>
        @if (total() > pageSize) {
          <div class="pager"><span class="muted">{{ (page() - 1) * pageSize + 1 }}–{{ min(page() * pageSize, total()) }} of {{ total() }}</span>
            <button type="button" class="btn sm" [disabled]="page() === 1" (click)="page.set(page() - 1)">Previous</button>
            <button type="button" class="btn sm" [disabled]="page() * pageSize >= total()" (click)="page.set(page() + 1)">Next</button></div>
        }
      </section>
    </main>

    @if (detail(); as r) {
      <sg-dialog [title]="r.requestNumber + ' · ' + r.issueCategory" (closed)="closeDetail()" width="min(620px, calc(100vw - 32px))">
        <dl class="kv">
          <div><dt>Vehicle</dt><dd>{{ r.vehicleRegistration || r.vehicleName }}</dd></div>
          <div><dt>Status</dt><dd>{{ label(r.status) }}</dd></div>
          <div><dt>Reported</dt><dd>{{ fmt(r.requestDate || r.createdAt) }}{{ r.driverName ? ' by ' + r.driverName : '' }}</dd></div>
          <div><dt>Priority · type</dt><dd>{{ r.priority }} · {{ r.requestType }}</dd></div>
          @if (r.breakdownLocation) { <div><dt>Location</dt><dd>{{ r.breakdownLocation }}</dd></div> }
          @if (r.approvedAt) { <div><dt>Approved</dt><dd>{{ fmt(r.approvedAt) }}{{ r.approvedBy ? ' by ' + r.approvedBy : '' }}</dd></div> }
          @if (r.rejectionReason) { <div><dt>Rejected because</dt><dd>{{ r.rejectionReason }}</dd></div> }
        </dl>
        <div class="desc">{{ r.description }}</div>
        @if (r.driverRemarks) { <div class="muted s">Driver remarks: {{ r.driverRemarks }}</div> }
        @if (photos(r).length) {
          <div class="photos">@for (u of photos(r); track u) { <a [href]="u" target="_blank" rel="noopener"><img [src]="u" alt="Issue photo" /></a> }</div>
        }
        <ng-container foot>
          <button type="button" class="btn" (click)="closeDetail()">Close</button>
          @if (canApprove(r)) {
            <button type="button" class="btn danger-ghost" [disabled]="tenant.readOnly()" (click)="rejectOpen.set(r)">Reject</button>
            <button type="button" class="btn primary" [disabled]="busy() === r.id || tenant.readOnly()" (click)="approve(r)">Approve</button>
          } @else if (canConvert(r) && !r.workOrderId) {
            <button type="button" class="btn primary" [disabled]="busy() === r.id || tenant.readOnly()" (click)="convert(r)">Create work order</button>
          }
        </ng-container>
      </sg-dialog>
    }

    @if (rejectOpen(); as r) {
      <sg-dialog [title]="'Reject ' + r.requestNumber" (closed)="rejectOpen.set(null)">
        <label class="field">Reason (the reporter sees this)<textarea rows="3" [(ngModel)]="reason" name="rr" maxlength="500"></textarea></label>
        <ng-container foot><button type="button" class="btn" (click)="rejectOpen.set(null)">Cancel</button>
          <button type="button" class="btn danger-ghost" [disabled]="reason.trim().length < 3 || busy() === r.id" (click)="reject(r)">Reject</button></ng-container>
      </sg-dialog>
    }`,
  styles: [`
    .toolbar{display:flex;flex-wrap:wrap;gap:10px;align-items:center}.chips{display:flex;flex-wrap:wrap;gap:6px}
    .clip{overflow:hidden}.r{text-align:right}.sub{font-size:12px;color:var(--sg-muted)}.s{font-size:13px}
    .clamp{max-width:360px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
    .acts{white-space:nowrap}.acts .btn{margin-left:6px}
    .linkish{background:none;border:0;padding:0;font-weight:700;color:var(--sg-primary);cursor:pointer}
    .pager{display:flex;gap:8px;align-items:center;justify-content:flex-end;padding:10px 14px;font-size:13px}
    .desc{white-space:pre-wrap;font-size:14px;padding:12px;border-radius:10px;background:var(--sg-surface-2)}
    .photos{display:flex;flex-wrap:wrap;gap:8px}.photos img{width:120px;height:90px;object-fit:cover;border-radius:8px;border:1px solid var(--sg-line)}
  `],
})
export class ServiceIssuesPage {
  api = inject(MaintenanceApi);
  tenant = inject(TenantService);
  private ui = inject(ServiceUi);
  private toast = inject(ToastService);
  private router = inject(Router);
  private openParam = queryParam('open');

  filters = STATUS_FILTERS;
  status = signal('Open');
  search = signal('');
  page = signal(1);
  readonly pageSize = 25;
  items = signal<MaintenanceRequest[]>([]);
  total = signal(0);
  loading = signal(true);
  busy = signal<number | null>(null);
  detail = signal<MaintenanceRequest | null>(null);
  rejectOpen = signal<MaintenanceRequest | null>(null);
  reason = '';
  agoTxt = ago;
  min = Math.min;
  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    effect(() => { this.tenant.version(); this.ui.version(); this.status(); this.search(); this.page(); untracked(() => this.load()); });
    // ?open=<id> from the overview queue opens that report straight away
    effect(() => {
      const id = Number(this.openParam());
      if (id > 0) untracked(() => this.api.request(id).subscribe((r) => this.detail.set(r)));
    });
  }

  load(): void {
    this.loading.set(true);
    this.api.requests(this.page(), this.pageSize, this.status() || undefined, this.search().trim() || undefined).subscribe({
      next: (r) => { this.items.set(r.items ?? []); this.total.set(r.totalCount ?? 0); this.loading.set(false); },
      error: () => this.loading.set(false),
    });
  }

  pick(k: string): void { this.status.set(k); this.page.set(1); }
  onSearch(v: string): void { clearTimeout(this.timer); this.timer = setTimeout(() => { this.search.set(v); this.page.set(1); }, 300); }
  openDetail(r: MaintenanceRequest): void { this.detail.set(r); }
  closeDetail(): void {
    this.detail.set(null);
    if (this.openParam()) void this.router.navigate([], { queryParams: { open: null }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  cls(s: string): string { return STATUS_CLS[s] ?? 'neutral'; }
  label(s: string): string { return STATUS_FILTERS.find((f) => f.key === s)?.label ?? s; }
  fmt(iso?: string | null): string { return fmtDate(iso, 'd MMM, h:mm a'); }
  canApprove(r: MaintenanceRequest): boolean { return (r.status === 'Open' || r.status === 'PendingApproval') && this.api.can('approve'); }
  canConvert(r: MaintenanceRequest): boolean { return (r.status === 'Approved' || r.status === 'InProgress') && this.api.can('workOrder'); }

  photos(r: MaintenanceRequest): string[] {
    try { const v = r.photosJson ? JSON.parse(r.photosJson) : []; return Array.isArray(v) ? v.filter((x): x is string => typeof x === 'string' && /^(https?:)?\//.test(x)) : []; }
    catch { return []; }
  }

  approve(r: MaintenanceRequest): void {
    this.busy.set(r.id);
    this.api.approveRequest(r.id).subscribe({
      next: () => { this.busy.set(null); this.toast.show(`${r.requestNumber} approved — create the work order when ready`); this.detail.set(null); this.ui.changed(); },
      error: () => this.busy.set(null),
    });
  }

  reject(r: MaintenanceRequest): void {
    this.busy.set(r.id);
    this.api.rejectRequest(r.id, this.reason.trim()).subscribe({
      next: () => { this.busy.set(null); this.rejectOpen.set(null); this.detail.set(null); this.reason = ''; this.toast.show(`${r.requestNumber} rejected`); this.ui.changed(); },
      error: () => this.busy.set(null),
    });
  }

  convert(r: MaintenanceRequest): void {
    this.busy.set(r.id);
    this.api.convertRequest(r.id).subscribe({
      next: (id) => { this.busy.set(null); this.detail.set(null); this.ui.changed(); void this.router.navigate(['/fleet-v2/service/work-orders', id]); },
      error: () => this.busy.set(null),
    });
  }
}
