import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { WorkOrderListItem } from '../../../core/models/maintenance.model';
import { fmtDate } from '../core/format';
import { queryParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { MaintenanceApi, MoneyPipe } from './maintenance-api.service';
import { ServiceUi, WorkOrderStatusComponent } from './service-ui';

interface StatusFilter { key: string; label: string; statuses: string; }

/** Overview pipeline stage → the work order statuses it counts. */
const STAGE_FILTER: Record<string, string> = {
  AwaitingApproval: 'requested', Approved: 'approved', Scheduled: 'scheduled', InShop: 'inshop',
  WaitingParts: 'parts', QaCheck: 'qa', Done: 'done',
};

const FILTERS: StatusFilter[] = [
  { key: 'active', label: 'All active', statuses: 'Draft,Open,Assigned,InProgress,WaitingParts,Completed' },
  { key: 'requested', label: 'Requested', statuses: 'Draft' },
  { key: 'approved', label: 'Approved', statuses: 'Open' },
  { key: 'scheduled', label: 'Scheduled', statuses: 'Assigned' },
  { key: 'inshop', label: 'In shop', statuses: 'InProgress' },
  { key: 'parts', label: 'Waiting parts', statuses: 'WaitingParts' },
  { key: 'qa', label: 'QA check', statuses: 'Completed' },
  { key: 'done', label: 'Closed', statuses: 'Completed,Closed' },
  { key: 'cancelled', label: 'Cancelled', statuses: 'Cancelled' },
  { key: 'all', label: 'All', statuses: '' },
];

@Component({
  selector: 'sg-service-work-orders',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, RouterOutlet, MoneyPipe, WorkOrderStatusComponent],
  template: `
    <main class="page-body">
      <div class="toolbar">
        <div class="chips">
          @for (f of filters; track f.key) {
            <button type="button" class="chip" [attr.aria-pressed]="filter() === f.key" (click)="pick(f.key)">{{ f.label }}</button>
          }
        </div>
        <span class="spacer"></span>
        <label class="search" style="width:min(320px,100%)"><input type="search" placeholder="WO number, vehicle, service…" [ngModel]="search()" (ngModelChange)="onSearch($event)" aria-label="Search work orders" /></label>
      </div>

      <section class="card clip">
        <div class="tbl-wrap"><table class="tbl" style="min-width:980px">
          <thead><tr><th>Work order</th><th>Vehicle</th><th>Service</th><th>Workshop</th><th>Stage</th><th>Start / ready</th><th class="r">Cost</th></tr></thead>
          <tbody>
            @for (w of items(); track w.id) {
              <tr class="click" [class.sel]="selected() === w.id" (click)="open(w)">
                <td><a class="strong" [routerLink]="[w.id]" (click)="$event.stopPropagation()">{{ w.workOrderNumber }}</a><div class="sub">{{ fmt(w.createdAt) }}</div></td>
                <td><b>{{ w.vehicleRegistration || w.vehicleName }}</b>@if (w.vehicleRegistration) { <div class="sub">{{ w.vehicleName }}</div> }</td>
                <td>{{ w.serviceTypeName || '—' }}<div class="sub">{{ w.maintenanceType || '' }}{{ w.priority ? ' · ' + w.priority : '' }}</div></td>
                <td>{{ w.workshopName || '—' }}@if (w.technicianName) { <div class="sub">{{ w.technicianName }}</div> }</td>
                <td><sg-wo-status [status]="w.status" /></td>
                <td>{{ w.startDate ? fmt(w.startDate) : '—' }}<div class="sub">{{ w.completedAt ? 'done ' + fmt(w.completedAt) : w.estimatedCompletionDate ? 'ready ' + fmt(w.estimatedCompletionDate) : '' }}</div></td>
                <td class="r num">{{ w.totalCost | sgMoney: api.currency() }}</td>
              </tr>
            } @empty {
              <tr><td colspan="7" class="empty">{{ loading() ? 'Loading…' : 'No work orders match.' }}</td></tr>
            }
          </tbody>
        </table></div>
        @if (total() > pageSize) {
          <div class="pager">
            <span class="muted">{{ (page() - 1) * pageSize + 1 }}–{{ min(page() * pageSize, total()) }} of {{ total() }}</span>
            <button type="button" class="btn sm" [disabled]="page() === 1" (click)="go(page() - 1)">Previous</button>
            <button type="button" class="btn sm" [disabled]="page() * pageSize >= total()" (click)="go(page() + 1)">Next</button>
          </div>
        }
      </section>
    </main>
    <router-outlet (deactivate)="selected.set(null)" />`,
  styles: [`
    .toolbar{display:flex;flex-wrap:wrap;gap:10px;align-items:center}.chips{display:flex;flex-wrap:wrap;gap:6px}
    .clip{overflow:hidden}.r{text-align:right}.sub{font-size:12px;color:var(--sg-muted)}
    tr.click{cursor:pointer}.pager{display:flex;gap:8px;align-items:center;justify-content:flex-end;padding:10px 14px;font-size:13px}
  `],
})
export class ServiceWorkOrdersPage {
  api = inject(MaintenanceApi);
  private ui = inject(ServiceUi);
  private router = inject(Router);
  private tenant = inject(TenantService);
  private stage = queryParam('stage');

  filters = FILTERS;
  filter = signal('active');
  search = signal('');
  page = signal(1);
  readonly pageSize = 25;
  items = signal<WorkOrderListItem[]>([]);
  total = signal(0);
  loading = signal(true);
  selected = signal<number | null>(null);
  min = Math.min;
  private searchTimer?: ReturnType<typeof setTimeout>;

  private statuses = computed(() => FILTERS.find((f) => f.key === this.filter())?.statuses ?? '');

  constructor() {
    const st = this.stage();
    if (st && STAGE_FILTER[st]) this.filter.set(STAGE_FILTER[st]);
    effect(() => {
      this.tenant.version(); this.ui.version(); this.statuses(); this.search(); this.page();
      untracked(() => this.load());
    });
    this.api.ensureCurrency();
  }

  load(): void {
    this.loading.set(true);
    this.api.workOrders(this.page(), this.pageSize, { statuses: this.statuses() || undefined, search: this.search().trim() || undefined }).subscribe({
      next: (r) => { this.items.set(r.items ?? []); this.total.set(r.totalCount ?? 0); this.loading.set(false); },
      error: () => this.loading.set(false),
    });
  }

  pick(key: string): void { this.filter.set(key); this.page.set(1); }
  go(p: number): void { this.page.set(p); }
  onSearch(v: string): void {
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => { this.search.set(v); this.page.set(1); }, 300);
  }
  open(w: WorkOrderListItem): void { this.selected.set(w.id); void this.router.navigate(['/fleet-v2/service/work-orders', w.id]); }
  fmt(iso: string): string { return fmtDate(iso, 'd MMM, h:mm a'); }
}
