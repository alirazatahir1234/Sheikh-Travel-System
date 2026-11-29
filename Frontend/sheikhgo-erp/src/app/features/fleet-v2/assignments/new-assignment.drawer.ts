import { queryParam } from '../core/route-signals';
import { ChangeDetectionStrategy, Component, DestroyRef, HostListener, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { combineLatest, debounceTime, filter, switchMap } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { STATUS, fromLocalInput, toLocalInput } from '../core/format';
import { AssignmentType, CheckState, DriverCandidate, FuelLevel, Readiness, VehicleCandidate } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { IconComponent } from '../shared/icon.component';

const TYPES: AssignmentType[] = ['Permanent', 'Temporary', 'Trip', 'Rental', 'Transfer'];
const TAG = { Available: ['#DCFCE7', '#166534'], Busy: ['#FEF3C7', '#92400E'], Blocked: ['#FEE2E2', '#991B1B'] } as const;
const ICON: Record<CheckState, { i: string; bg: string; fg: string }> = {
  Ok: { i: '✓', bg: '#15803D', fg: '#5B6B69' }, Blocked: { i: '✕', bg: '#B91C1C', fg: '#991B1B' }, Warning: { i: '!', bg: '#B45309', fg: '#92400E' },
};

function nextHalfHour(): Date { const d = new Date(Date.now() + 30 * 60000); d.setMinutes(d.getMinutes() < 30 ? 30 : 60, 0, 0); return d; }
function defaultReturn(): Date { const d = new Date(Date.now() + 3 * 86400000); d.setHours(18, 0, 0, 0); return d; }

@Component({
  selector: 'sg-new-assignment-drawer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, IconComponent],
  template: `
    <div class="scrim" (click)="close()"></div>
    <section class="drawer na" role="dialog" aria-modal="true" aria-label="New assignment">
      <div class="d-head">
        <div class="spacer"><div class="muted eyebrow-s">Assignments</div><h2>New assignment</h2></div>
        <button type="button" class="close-x" aria-label="Close" (click)="close()">×</button>
      </div>
      <ol class="steps">
        @for (s of steps(); track s.n; let last = $last) {
          <li [class.done]="s.state === 'done'" [class.cur]="s.state === 'cur'"><span class="c">{{ s.state === 'done' ? '✓' : s.n }}</span>{{ s.label }}</li>
          @if (!last) { <li class="dash" aria-hidden="true">—</li> }
        }
      </ol>

      <div class="d-body">
        <div class="cols">
          <div class="main">
            <div>
              <div class="eyebrow">Vehicle</div>
              @if (vehicle() && !pickVehicle()) {
                <div class="vsel">
                  <span class="vt" [style.background]="st(vehicle()!.status).bg" [style.color]="st(vehicle()!.status).fg"><sg-icon name="truck" [size]="20" /></span>
                  <span class="spacer"><b class="blk">{{ vehicle()!.plate }} · {{ vehicle()!.model }}</b><span class="muted s">{{ vehicle()!.note }}</span></span>
                  <button type="button" class="btn sm" (click)="pickVehicle.set(true)">Change</button>
                </div>
              } @else {
                <label class="search" style="margin-top:8px"><sg-icon name="search" [size]="16" /><input aria-label="Find vehicle" placeholder="Plate…" [ngModel]="vq()" (ngModelChange)="vq.set($event)" /></label>
                <div class="vlist" role="listbox" aria-label="Vehicles">
                  @for (v of vehicleList(); track v.id) {
                    <button type="button" role="option" class="vopt" [disabled]="!v.assignable" (click)="chooseVehicle(v)">
                      <span class="vt sm" [style.background]="st(v.status).bg" [style.color]="st(v.status).fg"><sg-icon name="truck" [size]="16" /></span>
                      <span class="spacer"><b class="blk">{{ v.plate }} · {{ v.model || 'Draft' }}</b><span class="muted s">{{ v.assignable ? v.note : 'Not assignable — add tracker and documents first' }}</span></span>
                    </button>
                  } @empty { <div class="muted s" style="padding:10px">Loading vehicles…</div> }
                </div>
              }
            </div>

            <div>
              <div class="row-sb"><span class="eyebrow">Choose driver</span><span class="muted s">Sorted by availability, then safety score</span></div>
              <div class="dlist" role="radiogroup" aria-label="Driver">
                @if (type() === 'Rental') {
                  <button type="button" role="radio" class="dopt" [attr.aria-checked]="driverId() === null" [class.on]="driverId() === null" (click)="driverId.set(null)">
                    <span class="radio"><span [style.background]="driverId() === null ? '#0B7A70' : 'transparent'"></span></span>
                    <span class="spacer"><b class="blk">No driver yet</b><span class="muted s">Self-drive rental or driver assigned at pickup</span></span>
                  </button>
                }
                @for (d of drivers(); track d.id) {
                  <button type="button" role="radio" class="dopt" [attr.aria-checked]="driverId() === d.id" [class.on]="driverId() === d.id" [class.blk-d]="!d.selectable"
                          (click)="driverId.set(d.id)" [disabled]="!vehicle()">
                    <span class="radio"><span [style.background]="driverId() === d.id ? '#0B7A70' : 'transparent'"></span></span>
                    <span class="avatar soft" style="width:34px;height:34px;font-size:12px">{{ d.initials }}</span>
                    <span class="spacer" style="min-width:0"><b class="blk">{{ d.name }}</b><span class="muted s">{{ d.note }}</span></span>
                    <span class="tag2" [style.background]="tag(d)[0]" [style.color]="tag(d)[1]">{{ d.tag }}</span>
                    <span class="sc num">{{ d.safetyScore }}</span>
                  </button>
                } @empty { <div class="muted s" style="padding:10px">{{ vehicle() ? 'Loading drivers…' : 'Choose a vehicle first.' }}</div> }
              </div>
            </div>

            <div>
              <div class="eyebrow">Type &amp; schedule</div>
              <div class="types" role="radiogroup" aria-label="Assignment type">
                @for (t of types; track t) {
                  <button type="button" role="radio" [attr.aria-checked]="type() === t" [class.on]="type() === t" (click)="type.set(t)">{{ t }}</button>
                }
              </div>
              <div class="two">
                <label class="field">Start<input type="datetime-local" [ngModel]="start()" (ngModelChange)="start.set($event)" /></label>
                @if (type() !== 'Permanent') {
                  <label class="field">Expected return<input type="datetime-local" [ngModel]="end()" (ngModelChange)="end.set($event)" [min]="start()" /></label>
                } @else { <div class="field"><span>Expected return</span><span class="muted s" style="padding-top:12px">Open-ended (permanent)</span></div> }
                <label class="field span2">Purpose<input [(ngModel)]="purpose" maxlength="200" placeholder="e.g. Staff pick-and-drop, Sialkot route" /></label>
              </div>
              @if (periodError()) { <div class="err s">{{ periodError() }}</div> }
            </div>

            <div>
              <div class="eyebrow">Handover</div>
              <div class="two">
                <label class="field">Odometer at handover<input type="number" min="0" [(ngModel)]="odometer" placeholder="Auto from tracker" /></label>
                <label class="field">Fuel level
                  <select [(ngModel)]="fuel"><option value="Full">Full</option><option value="ThreeQuarter">3/4</option><option value="Half">1/2</option><option value="Quarter">1/4</option><option value="NotChecked">Not checked</option></select>
                </label>
              </div>
              <div class="checks">
                <label class="check"><input type="checkbox" [(ngModel)]="photos" />Require 4 handover photos in driver app</label>
                <label class="check"><input type="checkbox" [(ngModel)]="whatsapp" />Notify driver on WhatsApp</label>
              </div>
            </div>
          </div>

          <aside class="side">
            <div class="ready">
              <div class="row-sb"><b>Readiness check</b>
                <span class="sum" [style.background]="sumColors()[0]" [style.color]="sumColors()[1]">{{ checking() ? 'Checking…' : readiness()?.summary ?? '—' }}</span></div>
              <ul>
                @for (c of readiness()?.checks ?? []; track c.key) {
                  <li><span class="ic" [style.background]="icon(c.state).bg">{{ icon(c.state).i }}</span>
                    <span><b class="blk">{{ c.title }}</b><span class="s" [style.color]="icon(c.state).fg">{{ c.detail }}</span></span></li>
                } @empty { <li class="muted s">Pick a vehicle and driver to run the checks.</li> }
              </ul>
            </div>
            <div class="note">A vehicle can have only one active driver at a time. Creating this assignment completes any open one on {{ vehicle()?.plate ?? 'the vehicle' }} (and the driver's other vehicle) automatically.
              @if (readiness()?.willClose?.length) { <br /><b>Will close: {{ readiness()!.willClose.join(', ') }}</b> }</div>
          </aside>
        </div>
      </div>

      <div class="d-foot">
        <button type="button" class="btn lg" (click)="close()">Cancel</button>
        <span class="spacer"></span>
        <button type="button" class="btn lg" [disabled]="!vehicle() || saving() || !!periodError()" (click)="save(true)">Save as draft</button>
        <button type="button" class="btn lg" [class.primary]="canCreate()" [class.disabled-look]="!canCreate()" [attr.aria-disabled]="!canCreate()" [disabled]="!canCreate() || saving()" (click)="save(false)">
          {{ saving() ? 'Creating…' : readiness()?.blocked ? 'Resolve checks to continue' : 'Create assignment' }}</button>
      </div>
    </section>
  `,
  styles: [`
    .na { width: min(940px, 100vw); }
    .d-head h2 { margin: 2px 0 0; font-size: 20px; font-weight: 800; }
    .eyebrow-s { font-size: 12px; font-weight: 600; }
    .steps { list-style: none; margin: 0; padding: 14px 24px; display: flex; flex-wrap: wrap; gap: 8px; border-bottom: 1px solid var(--sg-line); background: var(--sg-surface-2); }
    .steps li { display: flex; align-items: center; gap: 8px; font-size: 13px; font-weight: 600; color: var(--sg-muted); }
    .steps .c { width: 24px; height: 24px; border-radius: 50%; border: 1px solid var(--sg-dashed); display: flex; align-items: center; justify-content: center; font-size: 12px; }
    .steps li.done, .steps li.cur { color: var(--sg-primary-dark); font-weight: 700; }
    .steps li.done .c { background: var(--sg-primary); border-color: var(--sg-primary); color: #fff; }
    .steps li.cur .c { background: var(--sg-primary-dark); border-color: var(--sg-primary-dark); color: #fff; }
    .steps .dash { color: var(--sg-dashed); }
    .cols { display: flex; flex-wrap: wrap; align-items: flex-start; }
    .main { flex: 999 1 480px; min-width: 0; padding: 20px 24px; display: flex; flex-direction: column; gap: 22px; }
    .side { flex: 1 1 280px; min-width: 0; padding: 20px 24px 20px 0; position: sticky; top: 0; }
    @media (max-width: 760px) { .side { padding: 0 24px 20px; } }
    .blk { display: block; } .s { font-size: 12px; } .row-sb { display: flex; justify-content: space-between; align-items: center; gap: 10px; }
    .vsel { margin-top: 8px; display: flex; align-items: center; gap: 12px; padding: 12px; border-radius: 12px; border: 1px solid var(--sg-primary); background: var(--sg-selected); }
    .vt { width: 40px; height: 40px; border-radius: 10px; display: flex; align-items: center; justify-content: center; flex-shrink: 0; }
    .vt.sm { width: 32px; height: 32px; }
    .vlist { margin-top: 8px; display: flex; flex-direction: column; gap: 6px; max-height: 260px; overflow-y: auto; }
    .vopt { display: flex; align-items: center; gap: 10px; padding: 8px 10px; border-radius: 10px; border: 1px solid var(--sg-line); background: #fff; text-align: left; cursor: pointer; }
    .vopt:hover:not(:disabled) { border-color: var(--sg-primary); } .vopt:disabled { opacity: .55; cursor: not-allowed; }
    .dlist { margin-top: 8px; display: flex; flex-direction: column; gap: 8px; }
    .dopt { display: flex; align-items: center; gap: 12px; padding: 10px 12px; border-radius: 12px; border: 1px solid var(--sg-line); background: #fff; text-align: left; cursor: pointer; color: var(--sg-ink); }
    .dopt.on { border: 2px solid var(--sg-primary); background: var(--sg-selected); padding: 9px 11px; }
    .dopt:disabled { opacity: .5; cursor: not-allowed; }
    .radio { width: 18px; height: 18px; border-radius: 50%; border: 2px solid var(--sg-dashed); display: flex; align-items: center; justify-content: center; flex-shrink: 0; }
    .dopt.on .radio { border-color: var(--sg-primary); }
    .radio span { width: 8px; height: 8px; border-radius: 50%; }
    .tag2 { padding: 3px 8px; border-radius: 6px; font-size: 11px; font-weight: 700; white-space: nowrap; }
    .sc { width: 40px; text-align: right; font-weight: 800; }
    .types { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 8px; }
    .types button { height: 34px; padding: 0 12px; border-radius: 9px; border: 1px solid var(--sg-line-2); background: #fff; font-size: 13px; font-weight: 600; cursor: pointer; }
    .types button.on { border-color: var(--sg-primary-dark); background: var(--sg-primary-dark); color: #fff; }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; margin-top: 12px; }
    .span2 { grid-column: span 2; }
    .two .field input, .two .field select { height: 38px; font-size: 13px; }
    .checks { display: flex; flex-wrap: wrap; gap: 16px; margin-top: 12px; }
    .err { color: var(--bad-fg); margin-top: 8px; font-weight: 600; }
    .ready { padding: 16px; border-radius: 14px; background: var(--sg-surface-2); border: 1px solid var(--sg-line); }
    .ready b { font-size: 14px; }
    .ready ul { list-style: none; margin: 12px 0 0; padding: 0; display: flex; flex-direction: column; gap: 10px; }
    .ready li { display: flex; gap: 10px; font-size: 13px; line-height: 1.35; }
    .ready li b { font-size: 13px; font-weight: 600; }
    .ic { width: 20px; height: 20px; border-radius: 50%; color: #fff; display: flex; align-items: center; justify-content: center; font-size: 12px; font-weight: 800; flex-shrink: 0; }
    .sum { padding: 3px 8px; border-radius: 6px; font-size: 12px; font-weight: 700; white-space: nowrap; }
    .note { margin-top: 12px; padding: 12px 14px; border-radius: 12px; background: var(--sg-primary-tint); font-size: 12px; color: var(--sg-primary-dark); line-height: 1.45; }
  `],
})
export class NewAssignmentDrawer {
  private api = inject(FleetApi);
  private tenant = inject(TenantService);
  private toast = inject(ToastService);
  private router = inject(Router);
  private destroy = inject(DestroyRef);

  vehicleIdParam = queryParam('vehicleId');
  driverIdParam = queryParam('driverId');

  readonly types = TYPES;
  vehicles = signal<VehicleCandidate[]>([]);
  vehicleId = signal<number | null>(null);
  pickVehicle = signal(false);
  drivers = signal<DriverCandidate[]>([]);
  driverId = signal<number | null>(null);
  type = signal<AssignmentType>('Temporary');
  start = signal(toLocalInput(nextHalfHour().toISOString()));
  end = signal(toLocalInput(defaultReturn().toISOString()));
  readiness = signal<Readiness | null>(null);
  checking = signal(false);
  saving = signal(false);
  vq = signal('');
  purpose = '';
  odometer: number | null = null;
  fuel: FuelLevel = 'Full';
  photos = true;
  whatsapp = true;

  vehicle = computed(() => this.vehicles().find((v) => v.id === this.vehicleId()) ?? null);
  vehicleList = computed(() => { const q = this.vq().trim().toLowerCase(); return this.vehicles().filter((v) => !q || v.plate.toLowerCase().includes(q)); });
  startIso = computed(() => fromLocalInput(this.start()));
  endIso = computed(() => (this.type() === 'Permanent' ? null : fromLocalInput(this.end())));
  periodError = computed(() => {
    const e = this.endIso();
    if (this.type() !== 'Permanent' && !this.end()) return 'Set the expected return.';
    if (e && new Date(e) <= new Date(this.startIso())) return 'Expected return must be after the start.';
    return null;
  });
  driverChosen = computed(() => this.driverId() !== null || this.type() === 'Rental');
  canCreate = computed(() => !!this.vehicle() && this.driverChosen() && !this.periodError() && !!this.readiness() && !this.readiness()!.blocked && !this.checking());
  steps = computed(() => {
    const v = !!this.vehicle(), d = v && this.driverChosen(), s = d && !this.periodError();
    const state = (done: boolean, cur: boolean) => (done ? 'done' : cur ? 'cur' : 'todo');
    return [
      { n: 1, label: 'Vehicle', state: state(v, !v) },
      { n: 2, label: 'Driver', state: state(d, v && !d) },
      { n: 3, label: 'Schedule & type', state: state(s, d && !s) },
      { n: 4, label: 'Handover', state: state(false, s) },
    ];
  });
  sumColors = computed(() => {
    const r = this.readiness();
    if (!r) return ['#EEF2F1', '#33433F'];
    return r.blocked ? ['#FEE2E2', '#991B1B'] : r.warnings ? ['#FEF3C7', '#92400E'] : ['#DCFCE7', '#166534'];
  });

  st = (s: keyof typeof STATUS) => STATUS[s];
  tag = (d: DriverCandidate) => TAG[d.tag];
  icon = (s: CheckState) => ICON[s];

  constructor() {
    this.api.vehicleCandidates().subscribe((v) => {
      this.vehicles.set(v);
      const id = Number(this.vehicleIdParam());
      if (id && v.some((x) => x.id === id && x.assignable)) this.vehicleId.set(id);
      else this.pickVehicle.set(true);
    });
    effect(() => { const d = Number(this.driverIdParam()); if (d) untracked(() => this.driverId.set(d)); });

    // drivers for the chosen vehicle + period
    combineLatest([toObservable(this.vehicleId), toObservable(this.startIso), toObservable(this.endIso)]).pipe(
      debounceTime(200), filter(([v]) => !!v),
      switchMap(([v, s, e]) => this.api.driverCandidates(v!, s, e)), takeUntilDestroyed(this.destroy),
    ).subscribe((d) => {
      this.drivers.set(d);
      // like the design: pre-select the best available driver (first in the sorted list) unless one was chosen
      if (this.driverId() === null && this.type() !== 'Rental') {
        const best = d.find((x) => x.tag === 'Available');
        if (best) this.driverId.set(best.id);
      }
    });

    // readiness re-runs on every relevant change (server is the source of truth)
    combineLatest([toObservable(this.vehicleId), toObservable(this.driverId), toObservable(this.type), toObservable(this.startIso), toObservable(this.endIso)]).pipe(
      debounceTime(250), filter(([v]) => !!v),
      switchMap(([vehicleId, driverId, type, startUtc, expectedReturnUtc]) => {
        this.checking.set(true);
        return this.api.readiness({ vehicleId: vehicleId!, driverId, type, startUtc, expectedReturnUtc });
      }), takeUntilDestroyed(this.destroy),
    ).subscribe({ next: (r) => { this.readiness.set(r); this.checking.set(false); }, error: () => this.checking.set(false) });
  }

  chooseVehicle(v: VehicleCandidate): void { this.vehicleId.set(v.id); this.pickVehicle.set(false); }

  @HostListener('document:keydown.escape') close(): void { void this.router.navigate(['/fleet-v2/assignments'], { queryParamsHandling: '' }); }

  save(draft: boolean): void {
    const v = this.vehicle(); if (!v) return;
    if (!draft && !this.canCreate()) return;
    this.saving.set(true);
    this.api.createAssignment({
      vehicleId: v.id, driverId: this.driverId(), type: this.type(), startUtc: this.startIso(), expectedReturnUtc: this.endIso(),
      purpose: this.purpose.trim() || null, odometerOutKm: this.odometer, fuelOut: this.fuel, requireHandoverPhotos: this.photos,
      notifyDriverWhatsApp: this.whatsapp, saveAsDraft: draft,
    }).subscribe({
      next: (r) => {
        this.saving.set(false);
        this.toast.show(draft ? `${r.number} saved as draft — waiting for approval` : `${r.number} created${r.closed.length ? ' · closed ' + r.closed.join(', ') : ''}`);
        this.tenant.version.update((x) => x + 1);
        void this.router.navigate(['/fleet-v2/assignments', r.id]);
      },
      error: () => this.saving.set(false),
    });
  }
}
