import { ChangeDetectionStrategy, Component, HostListener, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Observable, forkJoin } from 'rxjs';
import { Part, TechnicianListItem, WorkOrderDetail, WorkOrderStatus } from '../../../core/models/maintenance.model';
import { fmtDate, fromLocalInput, toLocalInput } from '../core/format';
import { routeParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { toSignal } from '@angular/core/rxjs-interop';
import { DialogComponent } from '../shared/ui';
import { MaintenanceApi, MoneyPipe, kmText } from './maintenance-api.service';
import * as M from './maintenance-models';
import { ServiceUi, WorkOrderStatusComponent } from './service-ui';

/**
 * Work order drawer (design: WorkOrder artboard). The six-stage stepper, the server's gate list for the next
 * stage, lines, check-in / check-out odometer and QA. Every stage change goes through the API gates
 * (WorkOrderLifecycle); this screen only shows what is missing and never skips a stage.
 */
@Component({
  selector: 'sg-work-order-drawer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, MoneyPipe, DialogComponent, WorkOrderStatusComponent],
  template: `
    <div class="scrim" (click)="close()"></div>
    <section class="drawer" role="dialog" aria-modal="true" [attr.aria-label]="'Work order ' + (wo()?.workOrderNumber ?? '')">
      @if (wo(); as w) {
        @if (flow(); as f) {
          <div class="d-head">
            <div class="spacer">
              <div class="h-t"><h2 class="num">{{ w.workOrderNumber }}</h2><sg-wo-status [status]="f.status" />
                @if (w.priority) { <span class="pill" [class.bad]="w.priority === 'Critical' || w.priority === 'High'" [class.neutral]="w.priority === 'Low' || w.priority === 'Medium'">Priority: {{ w.priority }}</span> }
              </div>
              <div class="muted s">
                <a class="strong" [routerLink]="['/fleet-v2/service/vehicles', w.vehicleId]">{{ w.vehicleRegistration || w.vehicleName }}</a>
                · {{ w.serviceTypeName || 'Service' }} · {{ w.maintenanceType || 'Corrective' }}
                · created {{ fmt(w.createdAt) }}@if (f.approvedAt) { · approved {{ fmt(f.approvedAt) }}{{ f.approvedBy ? ' by ' + f.approvedBy : '' }} }
              </div>
            </div>
            <button type="button" class="close-x" aria-label="Close" (click)="close()">×</button>
          </div>

          <div class="d-body body">
            @if (f.status === 'Cancelled') {
              <div class="banner bad">This work order was cancelled.</div>
            } @else {
              <ol class="steps" aria-label="Work order stages">
                @for (s of stages; track s.status; let i = $index) {
                  <li [class.done]="i < cur()" [class.cur]="i === cur()">
                    <span class="st">{{ i + 1 }} · {{ i < cur() ? 'Done' : i === cur() ? (f.status === 'WaitingParts' ? 'Waiting parts' : 'Current') : 'Next' }}</span>
                    <b>{{ s.name }}</b><span class="sub">{{ s.gate }}</span>
                  </li>
                }
              </ol>

              @if (f.nextStatus || needsApproval()) {
                <div class="gate" [class.ready]="!f.missingForNext.length && !needsApproval()">
                  <b>{{ needsApproval() ? 'Waiting for approval' : 'To move to “' + stageName(f.nextStatus) + '”:' }}</b>
                  @if (needsApproval()) { <span>A manager with approval rights approves the job and the estimate.</span> }
                  @for (g of f.missingForNext; track g) { <span class="miss">○ {{ g }}</span> }
                  @if (!f.missingForNext.length && !needsApproval()) { <span>✓ Everything is in place.</span> }
                </div>
              }
            }

            <div class="cols">
              <div class="main-col">
                @if (f.linkedIssues.length) {
                  <section class="card card-pad stack">
                    <h3>Linked issues · fixed in one visit</h3>
                    <div class="linked">
                      @for (l of f.linkedIssues; track l.kind + l.id) {
                        <span class="li" [class.pm]="l.kind === 'Schedule'"><b>{{ l.kind === 'Schedule' ? 'PM due' : 'Issue report' }}</b><span>{{ l.title }}</span>@if (l.detail) { <span class="sub">{{ l.detail }}</span> }</span>
                      }
                    </div>
                  </section>
                }

                <section class="card clip">
                  <div class="sec-head"><h3>Line items</h3>
                    @if (editable()) {
                      <div class="acts">
                        <button type="button" class="btn sm" (click)="openLine('Labor')">+ Labour</button>
                        <button type="button" class="btn sm" (click)="openLine('Part')">+ Part (bought)</button>
                        <button type="button" class="btn sm" (click)="openStock()">+ Part from stock</button>
                        <button type="button" class="btn sm" (click)="openLine('Other')">+ Other</button>
                      </div>
                    }
                  </div>
                  <div class="tbl-wrap"><table class="tbl" style="min-width:600px">
                    <thead><tr><th>Task / part</th><th>Type</th><th class="r">Qty</th><th class="r">Rate</th><th class="r">Amount</th><th></th></tr></thead>
                    <tbody>
                      @for (i of f.items; track i.id) {
                        <tr><td><b>{{ i.description }}</b><div class="sub">{{ fmt(i.createdAt) }}</div></td><td>{{ typeLabel(i.itemType) }}</td>
                          <td class="r num">{{ i.quantity }}</td><td class="r num">{{ i.unitCost | sgMoney: f.currencyCode }}</td><td class="r num">{{ i.totalCost | sgMoney: f.currencyCode }}</td>
                          <td class="r">@if (editable()) { <button type="button" class="btn sm ghost" aria-label="Remove line" (click)="removeLine(i)">×</button> }</td></tr>
                      }
                      @for (p of w.partsUsage ?? []; track $index) {
                        <tr><td><b>{{ p.partName }}</b><div class="sub">From stock</div></td><td>Part</td>
                          <td class="r num">{{ p.quantity }}</td><td class="r num">{{ p.unitCost | sgMoney: f.currencyCode }}</td><td class="r num">{{ p.totalCost | sgMoney: f.currencyCode }}</td><td></td></tr>
                      }
                      @if (!f.items.length && !(w.partsUsage ?? []).length) {
                        <tr><td colspan="6" class="empty">No lines yet. A job cannot be completed without at least one labour or part line.</td></tr>
                      }
                      <tr class="tot"><td colspan="4" class="r muted">Labour {{ w.laborCost | sgMoney: f.currencyCode }} · Parts {{ w.partsCost | sgMoney: f.currencyCode }}</td>
                        <td class="r num big">{{ w.totalCost | sgMoney: f.currencyCode }}</td><td></td></tr>
                    </tbody>
                  </table></div>
                </section>

                <section class="card card-pad stack">
                  <h3>Activity</h3>
                  <ul class="act">
                    <li><b>Created</b> · {{ fmt(w.createdAt) }}</li>
                    @if (f.approvedAt) { <li><b>Approved</b>{{ f.approvedBy ? ' by ' + f.approvedBy : '' }} · {{ fmt(f.approvedAt) }}</li> }
                    @if (f.startDate) { <li><b>Booked</b> for {{ fmt(f.startDate) }}{{ w.workshopName ? ' at ' + w.workshopName : '' }}</li> }
                    @if (f.checkedInAt) { <li><b>Checked in</b> at {{ km(f.odometerIn) }} · {{ fmt(f.checkedInAt) }}</li> }
                    @if (f.completedAt) { <li><b>Work completed</b>{{ f.odometerOut ? ' · out at ' + km(f.odometerOut) : '' }} · {{ fmt(f.completedAt) }}</li> }
                    @if (f.closedAt) { <li><b>Closed</b> after QA · {{ fmt(f.closedAt) }}</li> }
                    @if (w.technicianNotes) { <li><b>Technician notes</b> · {{ w.technicianNotes }}</li> }
                    @if (w.notes) { <li><b>Notes</b> · {{ w.notes }}</li> }
                  </ul>
                </section>
              </div>

              <aside class="side-col">
                <section class="card card-pad stack">
                  <h3>Where &amp; when</h3>
                  <label class="field">Workshop
                    <select [(ngModel)]="workshopId" name="ws" [disabled]="!editable()" (ngModelChange)="loadTechs()">
                      <option [ngValue]="null">Not chosen</option>@for (s of workshops(); track s.id) { <option [ngValue]="s.id">{{ s.name }}</option> }
                    </select>
                  </label>
                  <label class="field">Technician
                    <select [(ngModel)]="technicianId" name="tc" [disabled]="!editable()">
                      <option [ngValue]="null">Not assigned</option>@for (t of techs(); track t.id) { <option [ngValue]="t.id">{{ t.fullName }}</option> }
                    </select>
                  </label>
                  <div class="two">
                    <label class="field">Start<input type="datetime-local" [(ngModel)]="start" name="sd" [disabled]="!editable()" /></label>
                    <label class="field">Ready by<input type="datetime-local" [(ngModel)]="eta" name="eta" [disabled]="!editable()" /></label>
                  </div>
                  <div class="two">
                    <label class="field">Odometer in<input type="number" min="0" [(ngModel)]="odoIn" name="oi" [placeholder]="f.vehicleMileage ? f.vehicleMileage + '' : 'km'" [disabled]="!editable()" />
                      <span class="hint">Vehicle now {{ km(f.vehicleMileage) }}</span></label>
                    <label class="field">Odometer out<input type="number" min="0" [(ngModel)]="odoOut" name="oo" placeholder="At QA" [disabled]="!editable()" />
                      @if (odoOut != null && odoIn != null && odoOut < odoIn) { <span class="err">Must be at least odometer in</span> }</label>
                  </div>
                  @if (editable()) {
                    <button type="button" class="btn primary" [disabled]="saving() || (odoOut != null && odoIn != null && odoOut < odoIn)" (click)="saveWhere()">{{ saving() ? 'Saving…' : 'Save' }}</button>
                  }
                </section>

                @if (cur() >= 3) {
                  <section class="card card-pad stack" [class.qa]="f.status === 'Completed'">
                    <h3>QA before closing</h3>
                    <label class="check"><input type="checkbox" [ngModel]="f.qaRoadTestPassed" (ngModelChange)="qa('road', $event)" [disabled]="!canQa()" name="qr" /> Road test done, fault fixed</label>
                    <label class="check"><input type="checkbox" [checked]="!!f.odometerOut" disabled /> Odometer out recorded</label>
                    <label class="check"><input type="checkbox" [ngModel]="f.qaInvoiceAttached" (ngModelChange)="qa('invoice', $event)" [disabled]="!canQa()" name="qi" /> Invoice or parts slip attached</label>
                    <span class="sub">Completing resets the linked PM schedules from odometer out and closes the linked issue reports.</span>
                  </section>
                }

                <section class="card card-pad stack warnbox">
                  <h3>Impact on operations</h3>
                  <span class="s">While the vehicle is in the workshop it should not be dispatched. Check its assignments before check-in.</span>
                  <a class="s" [routerLink]="['/fleet-v2/vehicles', w.vehicleId, 'assignments']">Open vehicle assignments →</a>
                </section>
              </aside>
            </div>
          </div>

          <div class="d-foot">
            @if (f.status !== 'Closed' && f.status !== 'Cancelled' && api.can('workOrder')) {
              <button type="button" class="btn danger-ghost" (click)="cancelOpen.set(true)" [disabled]="busy()">Cancel work order</button>
            }
            <span class="spacer"></span>
            @if (f.status === 'InProgress' && api.can('workOrder')) { <button type="button" class="btn" [disabled]="busy()" (click)="move('WaitingParts')">Waiting for parts</button> }
            @if (f.status === 'WaitingParts' && api.can('workOrder')) { <button type="button" class="btn" [disabled]="busy()" (click)="move('InProgress')">Parts arrived</button> }
            @if (needsApproval()) {
              <button type="button" class="btn primary" [disabled]="busy() || !api.can('approve') || tenant.readOnly()" (click)="approve()" [title]="api.can('approve') ? '' : 'Needs Maintenance.Request.Approve'">Approve</button>
            } @else if (f.nextStatus && f.status !== 'WaitingParts' && api.can('workOrder')) {
              <button type="button" class="btn primary" [disabled]="busy() || f.missingForNext.length > 0 || tenant.readOnly()" (click)="move(f.nextStatus)">{{ nextLabel() }}</button>
            }
          </div>
        }
      } @else {
        <div class="d-head"><div class="spacer"><div class="skeleton" style="height:28px;width:220px"></div></div><button type="button" class="close-x" aria-label="Close" (click)="close()">×</button></div>
        <div class="d-body body"><div class="skeleton" style="height:120px"></div><div class="skeleton" style="height:260px"></div></div>
      }
    </section>

    @if (line(); as l) {
      <sg-dialog [title]="'Add ' + typeLabel(l).toLowerCase() + ' line'" (closed)="line.set(null)">
        <label class="field">{{ l === 'Labor' ? 'Task' : 'Description' }}<input [(ngModel)]="lineDesc" name="ld" maxlength="300" /></label>
        <div class="two">
          <label class="field">{{ l === 'Labor' ? 'Hours' : 'Quantity' }}<input type="number" min="0.01" step="0.25" [(ngModel)]="lineQty" name="lq" /></label>
          <label class="field">{{ l === 'Labor' ? 'Rate per hour' : 'Unit cost' }} ({{ flow()?.currencyCode || 'amount' }})<input type="number" min="0" step="1" [(ngModel)]="lineCost" name="lc" /></label>
        </div>
        <span class="muted s">Line total: {{ (lineQty || 0) * (lineCost || 0) | sgMoney: flow()?.currencyCode }}</span>
        <ng-container foot><button type="button" class="btn" (click)="line.set(null)">Cancel</button>
          <button type="button" class="btn primary" [disabled]="!lineDesc.trim() || !(lineQty > 0) || lineCost < 0 || busy()" (click)="addLine()">Add line</button></ng-container>
      </sg-dialog>
    }

    @if (stockOpen()) {
      <sg-dialog title="Issue a part from stock" (closed)="stockOpen.set(false)">
        <label class="field">Part
          <select [(ngModel)]="partId" name="pp">
            <option [ngValue]="null">Choose…</option>
            @for (p of parts(); track p.id) { <option [ngValue]="p.id" [disabled]="p.stockQuantity <= 0">{{ p.partName }} · {{ p.partNumber }} · {{ p.stockQuantity }} in stock</option> }
          </select>
        </label>
        <label class="field">Quantity<input type="number" min="1" step="1" [(ngModel)]="partQty" name="pq" /></label>
        <span class="muted s">Stock is reduced and the part cost is added to the work order.</span>
        <ng-container foot><button type="button" class="btn" (click)="stockOpen.set(false)">Cancel</button>
          <button type="button" class="btn primary" [disabled]="!partId || !(partQty >= 1) || busy()" (click)="issuePart()">Issue part</button></ng-container>
      </sg-dialog>
    }

    @if (cancelOpen()) {
      <sg-dialog title="Cancel this work order?" (closed)="cancelOpen.set(false)">
        <label class="field">Reason<textarea rows="3" [(ngModel)]="cancelReason" name="cr" maxlength="500"></textarea></label>
        <ng-container foot><button type="button" class="btn" (click)="cancelOpen.set(false)">Keep it</button>
          <button type="button" class="btn danger-ghost" [disabled]="!cancelReason.trim() || busy()" (click)="cancel()">Cancel work order</button></ng-container>
      </sg-dialog>
    }`,
  styles: [`
    .s{font-size:13px}.sub{font-size:12px;color:var(--sg-muted)}.r{text-align:right}.big{font-size:16px;font-weight:800}
    .h-t{display:flex;flex-wrap:wrap;gap:8px;align-items:center}.h-t h2{margin:0;font-size:22px}
    .body{padding:18px 24px;display:flex;flex-direction:column;gap:16px;background:var(--sg-bg)}
    .steps{list-style:none;margin:0;padding:0;display:grid;grid-template-columns:repeat(auto-fit,minmax(130px,1fr));gap:8px}
    .steps li{display:flex;flex-direction:column;gap:4px;padding:10px 12px;border-radius:12px;border:1px solid var(--sg-line);background:#fff}
    .steps li .st{font-size:12px;font-weight:700;color:var(--sg-muted)}
    .steps li.done{background:#F2FAF7}.steps li.done .st{color:#0F5546}
    .steps li.cur{border-color:#175CD3;background:#EAF2FF}.steps li.cur .st{color:#175CD3}
    .gate{display:flex;flex-wrap:wrap;gap:8px 20px;align-items:center;padding:12px 16px;border-radius:12px;border:1px solid var(--warn-line);background:var(--warn-surface);font-size:13px;color:var(--warn-fg)}
    .gate.ready{border-color:#CFE7DF;background:#F2FAF7;color:#0F5546}
    .cols{display:flex;flex-wrap:wrap;gap:16px;align-items:flex-start}.main-col{flex:999 1 520px;min-width:0;display:flex;flex-direction:column;gap:16px}
    .side-col{flex:1 1 300px;min-width:0;display:flex;flex-direction:column;gap:16px}
    .stack{display:flex;flex-direction:column;gap:12px}h3{margin:0;font-size:15px}
    .clip{overflow:hidden}.sec-head{display:flex;flex-wrap:wrap;gap:8px;justify-content:space-between;align-items:center;padding:14px 16px}
    .acts{display:flex;flex-wrap:wrap;gap:6px}.tot td{border-bottom:0}
    .linked{display:flex;flex-wrap:wrap;gap:10px}.li{flex:1 1 220px;display:flex;flex-direction:column;gap:2px;padding:10px 12px;border-radius:10px;background:#EEF1F0;font-size:13px}
    .li b{color:#3D4A46}.li.pm{background:#EAF2FF}.li.pm b{color:#175CD3}
    .act{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:8px;font-size:13px}
    .two{display:grid;grid-template-columns:1fr 1fr;gap:10px}
    .qa{border-color:#D9CFF5;background:#FAF8FF}.warnbox{border-color:#F3D3A9;background:#FFFBF5}
  `],
})
export class WorkOrderDrawer {
  api = inject(MaintenanceApi);
  tenant = inject(TenantService);
  private ui = inject(ServiceUi);
  private toast = inject(ToastService);
  private router = inject(Router);
  private idParam = routeParam('id');

  readonly stages = M.WO_STAGES;
  wo = signal<WorkOrderDetail | null>(null);
  flow = signal<M.WorkOrderWorkflow | null>(null);
  busy = signal(false);
  saving = signal(false);
  techs = signal<TechnicianListItem[]>([]);
  parts = signal<Part[]>([]);
  workshops = toSignal(this.api.workshops(), { initialValue: [] });

  line = signal<M.WorkOrderItemType | null>(null);
  lineDesc = ''; lineQty = 1; lineCost = 0;
  stockOpen = signal(false);
  partId: number | null = null; partQty = 1;
  cancelOpen = signal(false);
  cancelReason = '';

  workshopId: number | null = null;
  technicianId: number | null = null;
  start = ''; eta = '';
  odoIn: number | null = null;
  odoOut: number | null = null;

  cur = computed(() => { const f = this.flow(); return f ? M.stageIndex(f.status) : 0; });
  needsApproval = computed(() => { const f = this.flow(); return !!f && !f.approvedAt && (f.status === 'Draft' || f.status === 'Open'); });
  editable = computed(() => { const f = this.flow(); return !!f && f.status !== 'Closed' && f.status !== 'Cancelled' && this.api.can('workOrder') && !this.tenant.readOnly(); });
  canQa = computed(() => { const f = this.flow(); return !!f && (f.status === 'Completed' || f.status === 'InProgress' || f.status === 'WaitingParts') && this.editable(); });
  nextLabel = computed(() => {
    const n = this.flow()?.nextStatus;
    return n === 'Assigned' ? 'Book workshop slot' : n === 'InProgress' ? 'Check in vehicle' : n === 'Completed' ? 'Work done → QA' : n === 'Closed' ? 'Close work order' : `Move to ${this.stageName(n)}`;
  });

  constructor() {
    effect(() => { const id = Number(this.idParam()); untracked(() => { if (id > 0) this.load(id); }); });
  }

  @HostListener('document:keydown.escape') esc(): void {
    if (!this.line() && !this.stockOpen() && !this.cancelOpen()) this.close();
  }

  private id(): number { return Number(this.idParam()); }

  load(id = this.id()): void {
    forkJoin({ wo: this.api.workOrder(id), flow: this.api.workflow(id) }).subscribe({
      next: ({ wo, flow }) => {
        this.wo.set(wo); this.flow.set(flow);
        this.workshopId = wo.workshopId ?? null;
        this.technicianId = wo.technicianId ?? null;
        this.start = flow.startDate ? toLocalInput(flow.startDate) : '';
        this.eta = flow.estimatedCompletionDate ? toLocalInput(flow.estimatedCompletionDate) : '';
        this.odoIn = flow.odometerIn ?? null;
        this.odoOut = flow.odometerOut ?? null;
        this.loadTechs(true);
      },
      error: () => this.close(),
    });
  }

  loadTechs(keep = false): void {
    if (!keep) this.technicianId = null;
    this.api.technicians(this.workshopId ?? undefined).subscribe((t) => this.techs.set(t));
  }

  stageName(s: WorkOrderStatus | null | undefined): string {
    return s ? (M.WO_STAGES.find((x) => x.status === s)?.name ?? M.WO_STATUS_META[s]?.label ?? s) : '';
  }

  typeLabel(t: M.WorkOrderItemType | string): string { return t === 'Labor' ? 'Labour' : t === 'Part' ? 'Part' : 'Other'; }
  fmt(iso?: string | null): string { return fmtDate(iso, 'd MMM, h:mm a'); }
  km = kmText;

  /** Save workshop/technician (classic endpoint) and dates/odometer (workflow endpoint) together. */
  saveWhere(): void {
    const w = this.wo(); if (!w) return;
    this.saving.set(true);
    const body: M.UpdateWorkOrderWorkflow = {
      startDate: this.start ? fromLocalInput(this.start) : null,
      estimatedCompletionDate: this.eta ? fromLocalInput(this.eta) : null,
      odometerIn: this.odoIn != null && this.odoIn > 0 ? this.odoIn : null,
      odometerOut: this.odoOut != null && this.odoOut > 0 ? this.odoOut : null,
    };
    const assignChanged = (w.workshopId ?? null) !== this.workshopId || (w.technicianId ?? null) !== this.technicianId;
    const calls: Observable<unknown> = assignChanged
      ? forkJoin([this.api.assign(w.id, this.workshopId, this.technicianId), this.api.updateWorkflow(w.id, body)])
      : forkJoin([this.api.updateWorkflow(w.id, body)]);
    calls.subscribe({
      next: () => { this.saving.set(false); this.toast.show('Saved'); this.changed(); },
      error: () => this.saving.set(false),
    });
  }

  qa(which: 'road' | 'invoice', v: boolean): void {
    const w = this.wo(); if (!w) return;
    this.api.updateWorkflow(w.id, which === 'road' ? { qaRoadTestPassed: v } : { qaInvoiceAttached: v }).subscribe({
      next: () => this.changed(), error: () => this.load(),
    });
  }

  approve(): void {
    const w = this.wo(); if (!w) return;
    this.busy.set(true);
    this.api.approveWorkOrder(w.id).subscribe({
      next: () => { this.busy.set(false); this.toast.show('Approved — book the workshop next'); this.changed(); },
      error: () => this.busy.set(false),
    });
  }

  move(status: WorkOrderStatus): void {
    const w = this.wo(); if (!w) return;
    this.busy.set(true);
    this.api.setStatus(w.id, status).subscribe({
      next: () => { this.busy.set(false); this.toast.show(`Moved to ${M.WO_STATUS_META[status].label}`); this.changed(); },
      error: () => { this.busy.set(false); this.load(); },
    });
  }

  cancel(): void {
    const w = this.wo(); if (!w) return;
    this.busy.set(true);
    this.api.setStatus(w.id, 'Cancelled', this.cancelReason.trim()).subscribe({
      next: () => { this.busy.set(false); this.cancelOpen.set(false); this.toast.show('Work order cancelled'); this.changed(); },
      error: () => this.busy.set(false),
    });
  }

  openLine(t: M.WorkOrderItemType): void { this.lineDesc = ''; this.lineQty = 1; this.lineCost = 0; this.line.set(t); }

  addLine(): void {
    const w = this.wo(), t = this.line(); if (!w || !t) return;
    this.busy.set(true);
    this.api.addItem(w.id, { itemType: t, description: this.lineDesc.trim(), quantity: Number(this.lineQty), unitCost: Number(this.lineCost) || 0 }).subscribe({
      next: () => { this.busy.set(false); this.line.set(null); this.changed(); },
      error: () => this.busy.set(false),
    });
  }

  removeLine(i: M.WorkOrderItem): void {
    const w = this.wo(); if (!w) return;
    this.api.deleteItem(w.id, i.id).subscribe({ next: () => this.changed() });
  }

  openStock(): void {
    this.partId = null; this.partQty = 1; this.stockOpen.set(true);
    this.api.parts().subscribe((p) => this.parts.set(p));
  }

  issuePart(): void {
    const w = this.wo(); if (!w || !this.partId) return;
    this.busy.set(true);
    this.api.usePart(w.id, this.partId, Math.floor(this.partQty)).subscribe({
      next: () => { this.busy.set(false); this.stockOpen.set(false); this.toast.show('Part issued from stock'); this.changed(); },
      error: () => this.busy.set(false),
    });
  }

  close(): void { void this.router.navigate(['/fleet-v2/service/work-orders']); }

  private changed(): void { this.ui.changed(); this.load(); }
}
