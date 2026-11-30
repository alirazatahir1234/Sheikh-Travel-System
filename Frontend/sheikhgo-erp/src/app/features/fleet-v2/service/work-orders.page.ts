import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { SgDatePipe } from '../core/format';
import { queryParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { ServiceApi } from './service-api.service';
import { WorkOrderListItem, WorkOrderStage } from './service.models';
import { MoneyPipe, STAGE_LABEL, STAGE_TONE } from './service.util';

/** Work orders by stage. Opening one goes to the stage-gated work order screen. */
@Component({
  selector: 'sg-service-work-orders',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, MoneyPipe, SgDatePipe],
  template: `
    <main class="page-body">
      <div class="bar">
        <div class="chips" role="group" aria-label="Filter by stage">
          <button type="button" class="chip" [attr.aria-pressed]="stage() === null" (click)="pick(null)">Open</button>
          @for (s of stages; track s) { <button type="button" class="chip" [attr.aria-pressed]="stage() === s" (click)="pick(s)">{{ label[s] }}</button> }
        </div>
        <label class="search"><span class="sr-only">Search work orders</span><input [(ngModel)]="search" (keydown.enter)="load()" placeholder="Search WO number or vehicle" /></label>
      </div>
      @if (error()) { <div class="banner bad" role="alert">{{ error() }}</div> }
      <section class="card clip"><div class="tbl-wrap"><table class="tbl">
        <thead><tr><th>Work order</th><th>Vehicle</th><th>Service</th><th>Stage</th><th>Workshop</th><th class="num">Cost</th><th>Created</th></tr></thead>
        <tbody>
          @for (w of rows(); track w.id) {
            <tr>
              <td><a [routerLink]="['/fleet-v2/service/work-orders', w.id]"><b>{{ w.workOrderNumber }}</b></a></td>
              <td><b>{{ w.vehicleRegistration || w.vehicleName }}</b><div class="muted small">{{ w.vehicleRegistration ? w.vehicleName : '' }}</div></td>
              <td>{{ w.serviceTypeName ?? '—' }}<div class="muted small">{{ w.priority }}</div></td>
              <td><span class="pill sq" [style.background]="tone[w.status].bg" [style.color]="tone[w.status].fg">{{ label[w.status] }}</span>
                @if (w.waitingParts) { <div class="small warn-t">Waiting parts</div> }</td>
              <td>{{ w.workshopName ?? '—' }}</td>
              <td class="num">{{ (w.laborCost + w.partsCost) > 0 ? ((w.laborCost + w.partsCost) | money: w.currencyCode) : ((w.estimatedLaborCost + w.estimatedPartsCost) | money: w.currencyCode) }}
                <div class="muted small">{{ (w.laborCost + w.partsCost) > 0 ? 'posted' : 'estimate' }}</div></td>
              <td>{{ w.createdAt | sgDate: 'd MMM, h:mm a' }}</td>
            </tr>
          } @empty { <tr><td colspan="7" class="empty">{{ loading() ? 'Loading…' : 'No work orders here.' }}</td></tr> }
        </tbody></table></div></section>
    </main>`,
  styles: ['.clip{overflow:hidden}.small{font-size:12px}.warn-t{color:var(--warn-fg);font-weight:700}.bar{display:flex;flex-wrap:wrap;gap:10px;justify-content:space-between;align-items:center}.chips{display:flex;flex-wrap:wrap;gap:6px}.search input{height:34px;border:1px solid var(--sg-line-2);border-radius:var(--radius);padding:0 10px;min-width:240px}.sr-only{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0)}'],
})
export class ServiceWorkOrdersPage {
  private readonly api = inject(ServiceApi);
  private readonly tenant = inject(TenantService);
  private readonly stageParam = queryParam('stage');
  private readonly vehicleParam = queryParam('vehicleId');
  readonly label = STAGE_LABEL;
  readonly tone = STAGE_TONE;
  readonly stages: WorkOrderStage[] = ['Requested', 'Approved', 'Scheduled', 'InShop', 'QaCheck', 'Closed', 'Cancelled'];
  readonly stage = signal<WorkOrderStage | null>(null);
  readonly rows = signal<WorkOrderListItem[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  search = '';
  private readonly openStages = computed<WorkOrderStage[]>(() => ['Requested', 'Approved', 'Scheduled', 'InShop', 'QaCheck']);

  constructor() {
    effect(() => { const s = this.stageParam() as WorkOrderStage | undefined; untracked(() => this.stage.set(s && this.stages.includes(s) ? s : null)); });
    effect(() => { this.stage(); this.vehicleParam(); this.tenant.version(); untracked(() => this.load()); });
  }

  pick(s: WorkOrderStage | null): void { this.stage.set(s); }

  load(): void {
    this.loading.set(true); this.error.set(null);
    const s = this.stage();
    this.api.workOrders({ stage: s, stages: s ? undefined : this.openStages(), vehicleId: Number(this.vehicleParam()) || null, search: this.search, pageSize: 100 }).subscribe({
      next: (p) => { this.rows.set(p.items); this.loading.set(false); },
      error: (e) => { this.loading.set(false); this.error.set(apiErrorMessage(e)); },
    });
  }
}
