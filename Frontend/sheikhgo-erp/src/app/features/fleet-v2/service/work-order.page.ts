import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { SgDatePipe, fromLocalInput, toLocalInput } from '../core/format';
import { routeParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';
import { MoveResult, ServiceApi } from './service-api.service';
import { GateRefusal, PartOption, TechnicianOption, WorkOrderBoard, WorkOrderFileKind, WorkOrderPlanPatch, WorkshopOption } from './service.models';
import { MoneyPipe, STAGE_GATE, STAGE_LABEL, STAGE_TONE, kmText } from './service.util';

/**
 * Design screen 4: a work order moves through six stages and each stage has a gate. The screen shows what the
 * next gate is missing (the API decides), and each card saves its own part of the work order.
 */
@Component({
  selector: 'sg-service-work-order',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, MoneyPipe, SgDatePipe, DialogComponent],
  template: `
    <main class="page-body">
      @if (loadError()) { <div class="banner bad" role="alert">{{ loadError() }}</div> }
      @if (wo(); as w) {
        <div class="crumb"><a routerLink="/fleet-v2/service">Maintenance</a> / <a routerLink="/fleet-v2/service/work-orders">Work orders</a> / {{ w.workOrderNumber }}</div>
        <div class="head">
          <div>
            <div class="title-row">
              <h1>{{ w.workOrderNumber }}</h1>
              <span class="pill sq" [style.background]="tone[w.stage].bg" [style.color]="tone[w.stage].fg">{{ label[w.stage] }}</span>
              @if (w.priority) { <span class="pill sq prio">Priority: {{ w.priority }}</span> }
              @if (w.waitingParts) { <span class="pill sq" style="background:var(--warn-bg);color:var(--warn-fg)">Waiting parts</span> }
            </div>
            <p class="muted sub">
              <a [routerLink]="['/fleet-v2/vehicles', w.vehicleId, 'maintenance']"><b>{{ w.plate }}</b></a>@if (w.model) { · {{ w.model }} }
              · {{ w.serviceTypeName ?? 'Service' }}@if (w.maintenanceType) { · {{ w.maintenanceType }} } · odometer {{ km(w.currentMileage) }}
            </p>
          </div>
          @if (canManage && open()) {
            <div class="actions">
              @if (w.previousStage) { <button type="button" class="btn" [disabled]="busy()" (click)="back()">Previous stage</button> }
              @if (w.nextStage && w.nextStage !== 'Approved') {
                <button type="button" class="btn primary" [disabled]="busy() || w.missingForNext.length > 0" (click)="advance()">Move to {{ label[w.nextStage] }}</button>
              }
            </div>
          }
        </div>

        <ol class="steps" aria-label="Work order stages">
          @for (s of w.steps; track s.stage) {
            <li [class]="s.state.toLowerCase()" [attr.aria-current]="s.state === 'Current' ? 'step' : null">
              <span class="s-n">{{ $index + 1 }} · {{ s.state }}</span>
              <b>{{ s.label }}</b>
              <span class="s-g">{{ s.at ? (s.at | sgDate: 'd MMM, h:mm a') : gate[s.stage] }}</span>
            </li>
          }
        </ol>

        @if (w.stage === 'Cancelled') {
          <div class="banner warn">Cancelled@if (w.cancelReason) { : {{ w.cancelReason }} }</div>
        } @else if (w.nextStage) {
          <div class="gate" [class.ready]="w.missingForNext.length === 0">
            <b>To move to “{{ label[w.nextStage] }}”:</b>
            @for (m of w.missingForNext; track m) { <span class="miss">{{ m }}</span> } @empty { <span class="ok-t">Everything is in place.</span> }
          </div>
        }
        @if (refusal(); as r) { <div class="banner bad" role="alert"><b>{{ r.message }}</b></div> }

        <div class="wo-grid">
          <div class="col">
            @if (w.links.length) {
              <section class="card card-pad">
                <h2>Linked issues · fixed in one visit</h2>
                <div class="links">@for (l of w.links; track l.id) { <span class="link"><b>{{ linkLabel(l.type) }}</b><span>{{ l.title }}</span></span> }</div>
              </section>
            }

            <section class="card clip">
              <div class="row-sb pad"><h2>Line items</h2>
                @if (canManage && open()) {
                  <div class="actions"><button type="button" class="btn sm" (click)="lineOpen.set('Labour')">+ Labour</button><button type="button" class="btn sm" (click)="openPart()">+ Part from stock</button></div>
                }
              </div>
              <div class="tbl-wrap"><table class="tbl">
                <thead><tr><th>Task / part</th><th>Type</th><th class="num">Qty</th><th class="num">Rate</th><th class="num">Amount</th><th></th></tr></thead>
                <tbody>
                  @for (l of w.lines; track l.id) {
                    <tr>
                      <td><b>{{ l.description }}</b>
                        @if (l.type === 'Part') { <div class="muted small">{{ l.partNumber }} · {{ l.stockLeft ?? 0 }} left in stock</div> }
                        @else if (l.technicianName) { <div class="muted small">{{ l.technicianName }}</div> }</td>
                      <td>{{ l.type }}</td><td class="num">{{ l.quantity }}{{ l.type === 'Labour' ? ' h' : '' }}</td>
                      <td class="num">{{ l.unitCost | money: w.currencyCode }}{{ l.type === 'Labour' ? '/h' : '' }}</td>
                      <td class="num">{{ l.amount | money: w.currencyCode }}</td>
                      <td class="r">@if (canManage && open()) { <button type="button" class="btn sm ghost" [attr.aria-label]="'Remove ' + l.description" (click)="removeLine(l.id)">Remove</button> }</td>
                    </tr>
                  } @empty { <tr><td colspan="6" class="empty">No parts or labour posted yet.</td></tr> }
                </tbody>
                <tfoot><tr><td colspan="4">Estimate {{ w.estimateTotal | money: w.currencyCode }}@if (w.approvalLimit) { · approval limit {{ w.approvalLimit | money: w.currencyCode }} }</td>
                  <td class="num"><b>{{ w.total | money: w.currencyCode }}</b></td><td></td></tr></tfoot>
              </table></div>
            </section>

            <section class="card card-pad">
              <h2>Activity</h2>
              @for (a of w.activity; track $index) {
                <div class="act"><b>{{ a.actor }}</b> {{ a.action.toLowerCase() }}@if (a.detail) { · {{ a.detail }} }<span class="muted small"> · {{ a.at | sgDate: 'd MMM, h:mm a' }}</span></div>
              } @empty { <p class="muted small">Nothing yet.</p> }
            </section>
          </div>

          <aside class="col">
            @if (w.stage === 'Requested') {
              <section class="card card-pad">
                <h2>Estimate & approval</h2>
                <div class="two">
                  <label class="field">Labour estimate<input type="number" min="0" [(ngModel)]="estLabour" [disabled]="!canManage" /></label>
                  <label class="field">Parts estimate<input type="number" min="0" [(ngModel)]="estParts" [disabled]="!canManage" /></label>
                </div>
                @if (canManage) { <button type="button" class="btn sm" [disabled]="busy()" (click)="save({ estimateLabour: num(estLabour), estimateParts: num(estParts) })">Save estimate</button> }
                <p class="muted small">
                  @if (w.approvedByName) { Approved by <b>{{ w.approvedByName }}</b> · {{ w.approvedAt | sgDate: 'd MMM, h:mm a' }}. }
                  @if (w.needsSecondApproval) { Above the limit: a second, different person must approve. }
                </p>
                @if (canApprove) { <button type="button" class="btn primary" [disabled]="busy() || w.estimateTotal <= 0" (click)="approve()">{{ w.approvedByName && w.needsSecondApproval ? 'Give second approval' : 'Approve estimate' }}</button> }
              </section>
            }

            <section class="card card-pad">
              <h2>Where & when</h2>
              <label class="field">Workshop
                <select [(ngModel)]="workshopId" [disabled]="!canManage || !planEditable()" (ngModelChange)="loadTechs()">
                  <option [ngValue]="null">Choose…</option>
                  @for (o of workshops(); track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }
                </select></label>
              <label class="field">Technician
                <select [(ngModel)]="technicianId" [disabled]="!canManage || !open()">
                  <option [ngValue]="null">Choose…</option>
                  @for (t of techs(); track t.id) { <option [ngValue]="t.id">{{ t.fullName }}</option> }
                </select></label>
              <div class="two">
                <label class="field">Slot from<input type="datetime-local" [(ngModel)]="slotStart" [disabled]="!canManage || !planEditable()" /></label>
                <label class="field">Slot to<input type="datetime-local" [(ngModel)]="slotEnd" [disabled]="!canManage || !planEditable()" /></label>
              </div>
              <div class="two">
                <label class="field">Odometer in (km)<input type="number" min="0" [(ngModel)]="odoIn" [disabled]="!canManage || !odoInEditable()" /></label>
                <label class="field">Odometer out (km)<input type="number" min="0" [(ngModel)]="odoOut" [disabled]="!canManage || !odoOutEditable()" placeholder="At QA" /></label>
              </div>
              @if (canManage && open()) { <button type="button" class="btn sm" [disabled]="busy()" (click)="savePlace()">Save</button> }
              @if (w.stage === 'InShop' && canManage) {
                <label class="check"><input type="checkbox" [ngModel]="w.waitingParts" (ngModelChange)="save({ waitingParts: $event })" /> Waiting for parts</label>
              }
            </section>

            <section class="card card-pad">
              <h2>Impact on operations</h2>
              @if (w.tripsInSlot.length) {
                <p class="small">{{ w.plate }} has {{ w.tripsInSlot.length }} trip{{ w.tripsInSlot.length > 1 ? 's' : '' }} in this slot. It is blocked for new assignments while in the shop.</p>
                @for (t of w.tripsInSlot; track t.tripId) {
                  <div class="li small"><span><b>{{ t.tripNumber }}</b> · {{ t.tripName }}@if (t.driverName) { · {{ t.driverName }} }</span><span class="muted">{{ t.plannedStart | sgDate: 'd MMM, h:mm a' }}</span></div>
                }
                <a class="small" routerLink="/fleet-v2/assignments/list" [queryParams]="{ vehicleId: w.vehicleId }">Reassign in Assignments →</a>
                @if (canManage && planEditable()) {
                  <label class="check"><input type="checkbox" [ngModel]="w.tripsAcknowledged" (ngModelChange)="save({ tripsAcknowledged: $event })" /> Trips are moved or covered</label>
                }
              } @else {
                <p class="muted small">{{ w.slotStart ? 'No trips use this vehicle in the slot.' : 'Book a slot to see the trips it affects.' }} The vehicle is blocked for new assignments while it is in the shop.</p>
              }
            </section>

            <section class="card card-pad">
              <h2>Photos & documents</h2>
              @for (f of w.files; track f.id) {
                <a class="li small" [href]="f.url" target="_blank" rel="noopener"><span>{{ f.fileName }}</span><span class="muted">{{ fileLabel(f.kind) }}</span></a>
              } @empty { <p class="muted small">No files yet.</p> }
              @if (canManage && open()) {
                <div class="uploads">
                  <label class="btn sm">Check-in photo<input type="file" accept="image/*" hidden (change)="upload($event, 'CheckIn')" /></label>
                  <label class="btn sm">Invoice / parts slip<input type="file" accept="image/*,application/pdf" hidden (change)="upload($event, 'Invoice')" /></label>
                </div>
              }
            </section>

            <section class="card card-pad">
              <h2>QA before closing</h2>
              <label class="check"><input type="checkbox" [ngModel]="w.roadTestPassed" [disabled]="!canManage || w.stage !== 'QaCheck'" (ngModelChange)="save({ roadTestPassed: $event })" /> Road test done, no fault</label>
              <label class="check"><input type="checkbox" [ngModel]="w.workChecked" [disabled]="!canManage || w.stage !== 'QaCheck'" (ngModelChange)="save({ workChecked: $event })" /> Work checked against the request</label>
              <label class="check"><input type="checkbox" [checked]="w.odometerOut != null" disabled /> Odometer out recorded</label>
              <label class="check"><input type="checkbox" [checked]="hasInvoice()" disabled /> Invoice or parts slip attached</label>
              <p class="muted small">Closing restarts the linked service tasks from odometer out, completes the linked requests and frees the vehicle.</p>
            </section>

            @if (canManage && w.canCancel) { <button type="button" class="btn danger-ghost" (click)="cancelOpen.set(true)">Cancel work order</button> }
          </aside>
        </div>
      } @else if (!loadError()) { <div class="card card-pad muted">Loading…</div> }
    </main>

    @if (lineOpen(); as kind) {
      <sg-dialog [title]="kind === 'Part' ? 'Add a part from stock' : 'Add labour'" (closed)="lineOpen.set(null)">
        @if (kind === 'Part') {
          <label class="field">Search parts<input [(ngModel)]="partSearch" (ngModelChange)="searchParts()" placeholder="Name or part number" /></label>
          <label class="field">Part
            <select [(ngModel)]="partId">
              <option [ngValue]="null">Choose…</option>
              @for (p of parts(); track p.id) { <option [ngValue]="p.id" [disabled]="p.stockQuantity <= 0">{{ p.partName }} · {{ p.partNumber }} · {{ p.stockQuantity }} in stock</option> }
            </select></label>
          <label class="field">Quantity<input type="number" min="1" step="1" [(ngModel)]="qty" /></label>
        } @else {
          <label class="field">Work done<input [(ngModel)]="labourText" maxlength="500" placeholder="e.g. Oil service + pad replacement" /></label>
          <div class="two"><label class="field">Hours<input type="number" min="0.1" step="0.1" [(ngModel)]="qty" /></label>
            <label class="field">Rate per hour<input type="number" min="0" [(ngModel)]="rate" /></label></div>
          <label class="field">Technician (optional)<input [(ngModel)]="labourTech" maxlength="150" /></label>
        }
        <ng-container foot><button type="button" class="btn" (click)="lineOpen.set(null)">Cancel</button>
          <button type="button" class="btn primary" [disabled]="busy() || !lineValid()" (click)="addLine()">Add</button></ng-container>
      </sg-dialog>
    }
    @if (cancelOpen()) {
      <sg-dialog title="Cancel this work order?" (closed)="cancelOpen.set(false)">
        <label class="field">Why?<input [(ngModel)]="cancelReason" maxlength="500" /></label>
        <ng-container foot><button type="button" class="btn" (click)="cancelOpen.set(false)">Keep it</button>
          <button type="button" class="btn primary" [disabled]="!cancelReason.trim() || busy()" (click)="cancel()">Cancel work order</button></ng-container>
      </sg-dialog>
    }
  `,
  styles: [`
    .crumb{font-size:13px;color:var(--sg-muted)}.crumb a{color:inherit}
    .head{display:flex;flex-wrap:wrap;justify-content:space-between;gap:12px;align-items:flex-end}
    .title-row{display:flex;flex-wrap:wrap;gap:8px;align-items:center}.title-row h1{margin:0;font-size:26px}
    .prio{background:#F1F5F4;color:var(--sg-ink-2)}.sub{margin:4px 0 0;font-size:13px}.sub a{color:inherit}
    .actions{display:flex;gap:8px;flex-wrap:wrap}.small{font-size:12px}.r{text-align:right}.clip{overflow:hidden}.pad{padding:14px 16px}
    .row-sb{display:flex;justify-content:space-between;align-items:center;gap:8px}.row-sb h2{margin:0}
    .steps{list-style:none;margin:0;padding:0;display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:8px}
    .steps li{border:1.5px solid var(--sg-line);border-radius:var(--radius-md);padding:10px 12px;display:flex;flex-direction:column;gap:2px;background:#fff}
    .steps li.done{background:#F2FAF7;color:var(--ok-fg)}.steps li.current{border-color:#1D4ED8;background:#EAF2FF;color:#1D4ED8}
    .s-n{font-size:11px;font-weight:700;text-transform:uppercase;letter-spacing:.04em}.s-g{font-size:12px;color:var(--sg-muted)}
    .gate{display:flex;flex-wrap:wrap;gap:8px 14px;align-items:center;padding:12px 14px;border-radius:var(--radius-md);background:var(--warn-surface);border:1px solid var(--warn-line);font-size:13px;color:var(--warn-fg)}
    .gate.ready{background:#F0FDF4;border-color:#86EFAC;color:var(--ok-fg)}.miss::before{content:'• '}
    .wo-grid{display:grid;grid-template-columns:minmax(0,1fr) 360px;gap:16px;align-items:start}
    @media (max-width:1100px){.wo-grid{grid-template-columns:minmax(0,1fr)}}
    .col{display:flex;flex-direction:column;gap:16px}.col h2{margin:0 0 8px}
    .links{display:flex;flex-wrap:wrap;gap:8px}.link{display:flex;gap:6px;padding:6px 10px;border-radius:8px;background:var(--sg-surface-2);font-size:13px}
    .act{font-size:13px;padding:6px 0;border-top:1px solid var(--sg-line-3)}.act:first-of-type{border-top:0}
    .two{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr);gap:10px}.two input,.two select{min-width:0;width:100%;box-sizing:border-box}
    .check{display:flex;gap:8px;align-items:center;font-size:13px;margin:6px 0;min-height:32px}
    .li{display:flex;justify-content:space-between;gap:10px;padding:6px 0;color:inherit;text-decoration:none;border-top:1px solid var(--sg-line-3)}
    .uploads{display:flex;gap:8px;flex-wrap:wrap;margin-top:8px}.ok-t{font-weight:600}
    tfoot td{font-size:13px;color:var(--sg-muted)}
  `],
})
export class ServiceWorkOrderPage {
  private readonly api = inject(ServiceApi);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  private readonly id = routeParam('id');

  readonly canManage = this.auth.hasPermission('Maintenance.WorkOrder.Manage');
  readonly canApprove = this.auth.hasPermission('Maintenance.Request.Approve');
  readonly label = STAGE_LABEL;
  readonly tone = STAGE_TONE;
  readonly gate = STAGE_GATE;

  readonly wo = signal<WorkOrderBoard | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly refusal = signal<GateRefusal | null>(null);
  readonly busy = signal(false);
  readonly workshops = signal<WorkshopOption[]>([]);
  readonly techs = signal<TechnicianOption[]>([]);
  readonly parts = signal<PartOption[]>([]);
  readonly lineOpen = signal<'Labour' | 'Part' | null>(null);
  readonly cancelOpen = signal(false);

  readonly open = computed(() => { const s = this.wo()?.stage; return !!s && s !== 'Closed' && s !== 'Cancelled'; });
  readonly planEditable = computed(() => ['Requested', 'Approved', 'Scheduled'].includes(this.wo()?.stage ?? ''));
  readonly odoInEditable = computed(() => ['Requested', 'Approved', 'Scheduled', 'InShop'].includes(this.wo()?.stage ?? ''));
  readonly odoOutEditable = computed(() => ['InShop', 'QaCheck'].includes(this.wo()?.stage ?? ''));
  readonly hasInvoice = computed(() => (this.wo()?.files ?? []).some((f) => f.kind === 'Invoice'));

  // form state
  estLabour: number | null = null; estParts: number | null = null;
  workshopId: number | null = null; technicianId: number | null = null;
  slotStart = ''; slotEnd = ''; odoIn: number | null = null; odoOut: number | null = null;
  partSearch = ''; partId: number | null = null; qty: number | null = 1; rate: number | null = null;
  labourText = ''; labourTech = ''; cancelReason = '';

  constructor() {
    effect(() => { const id = Number(this.id()); this.tenant.version(); if (id > 0) untracked(() => this.load(id)); });
    this.api.workshops().subscribe({ next: (w) => this.workshops.set(w.filter((x) => x.isActive)), error: () => this.workshops.set([]) });
  }

  load(id: number): void {
    this.loadError.set(null);
    this.api.board(id).subscribe({ next: (b) => this.apply(b), error: (e) => this.loadError.set(apiErrorMessage(e, 'This work order could not be loaded.')) });
  }

  private apply(b: WorkOrderBoard): void {
    this.wo.set(b);
    this.estLabour = b.estimateLabour || null; this.estParts = b.estimateParts || null;
    this.workshopId = b.workshopId; this.technicianId = b.technicianId;
    this.slotStart = b.slotStart ? toLocalInput(b.slotStart) : ''; this.slotEnd = b.slotEnd ? toLocalInput(b.slotEnd) : '';
    this.odoIn = b.odometerIn; this.odoOut = b.odometerOut;
    this.loadTechs();
  }

  loadTechs(): void { this.api.technicians(this.workshopId).subscribe({ next: (t) => this.techs.set(t), error: () => this.techs.set([]) }); }

  private run(obs: Observable<MoveResult>, ok?: string): void {
    this.busy.set(true);
    this.refusal.set(null);
    obs.subscribe({
      next: (r) => {
        this.busy.set(false);
        if (r.ok) { this.apply(r.board); if (ok) this.toast.show(ok); }
        else this.refusal.set(r.refusal);
      },
      error: (e) => { this.busy.set(false); this.toast.error(apiErrorMessage(e)); },
    });
  }

  advance(): void { const w = this.wo(); if (w) this.run(this.api.advance(w.id), w.nextStage ? `Moved to ${STAGE_LABEL[w.nextStage]}` : undefined); }
  back(): void { const w = this.wo(); if (w) this.run(this.api.back(w.id), 'Moved back'); }
  approve(): void { const w = this.wo(); if (w) this.run(this.api.approve(w.id), 'Approval recorded'); }
  save(patch: WorkOrderPlanPatch): void { const w = this.wo(); if (w) this.run(this.api.savePlan(w.id, patch), 'Saved'); }
  cancel(): void { const w = this.wo(); if (w) { this.cancelOpen.set(false); this.run(this.api.cancel(w.id, this.cancelReason.trim()), 'Work order cancelled'); } }

  savePlace(): void {
    const w = this.wo(); if (!w) return;
    const patch: WorkOrderPlanPatch = {};
    if (this.planEditable()) {
      if (this.workshopId && this.workshopId !== w.workshopId) patch.workshopId = this.workshopId;
      if (this.slotStart) patch.slotStart = fromLocalInput(this.slotStart);
      if (this.slotEnd) patch.slotEnd = fromLocalInput(this.slotEnd);
    }
    if (this.technicianId && this.technicianId !== w.technicianId) patch.technicianId = this.technicianId;
    if (this.odoInEditable() && this.odoIn != null && this.odoIn !== w.odometerIn) patch.odometerIn = this.odoIn;
    if (this.odoOutEditable() && this.odoOut != null && this.odoOut !== w.odometerOut) patch.odometerOut = this.odoOut;
    this.save(patch);
  }

  openPart(): void { this.partId = null; this.qty = 1; this.partSearch = ''; this.searchParts(); this.lineOpen.set('Part'); }
  searchParts(): void { this.api.parts(this.partSearch).subscribe({ next: (p) => this.parts.set(p), error: () => this.parts.set([]) }); }

  lineValid(): boolean {
    if (this.lineOpen() === 'Part') return !!this.partId && !!this.qty && this.qty >= 1 && Number.isInteger(this.qty);
    return !!this.labourText.trim() && !!this.qty && this.qty > 0 && this.rate != null && this.rate >= 0;
  }

  addLine(): void {
    const w = this.wo(); const kind = this.lineOpen(); if (!w || !kind) return;
    const line = kind === 'Part'
      ? { type: 'Part' as const, quantity: this.qty!, partId: this.partId }
      : { type: 'Labour' as const, description: this.labourText.trim(), quantity: this.qty!, unitCost: this.rate, technicianName: this.labourTech.trim() || null };
    this.lineOpen.set(null);
    this.labourText = ''; this.labourTech = ''; this.rate = null; this.qty = 1;
    this.run(this.api.addLine(w.id, line), kind === 'Part' ? 'Part added and taken out of stock' : 'Labour added');
  }

  removeLine(lineId: number): void { const w = this.wo(); if (w) this.run(this.api.removeLine(w.id, lineId), 'Line removed'); }

  upload(ev: Event, kind: WorkOrderFileKind): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0]; input.value = '';
    const w = this.wo(); if (!file || !w) return;
    if (file.size > 10 * 1024 * 1024) { this.toast.error('Files must be 10 MB or smaller.'); return; }
    this.run(this.api.uploadFile(w.id, kind, file), kind === 'Invoice' ? 'Invoice attached' : 'Photo added');
  }

  num(v: number | null): number | undefined { return v == null || Number.isNaN(Number(v)) ? undefined : Number(v); }
  km = kmText;
  linkLabel(t: string): string { return t === 'Schedule' ? 'PM due' : t === 'Inspection' ? 'Inspection' : t === 'Prediction' ? 'AI prediction' : 'Request'; }
  fileLabel(k: WorkOrderFileKind): string { return k === 'CheckIn' ? 'Check-in photo' : k === 'Invoice' ? 'Invoice' : 'File'; }
}
