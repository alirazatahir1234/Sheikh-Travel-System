import { routeParam } from '../core/route-signals';
import { ChangeDetectionStrategy, Component, HostListener, computed, effect, inject, signal, untracked, Signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { FleetApi } from '../core/fleet-api.service';
import { TYPE_LABEL, fmtDate, fromLocalInput, toLocalInput } from '../core/format';
import { AssignmentDetail, DriverCandidate, FuelLevel, VehicleCondition } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { IconComponent } from '../shared/icon.component';
import { DialogComponent } from '../shared/ui';

const TYPE_PILL: Record<string, [string, string]> = {
  Permanent: ['#E6F5F3', '#0E3D3A'], Manual: ['#E6F5F3', '#0E3D3A'], Temporary: ['#CCFBF1', '#0B7A70'], Transfer: ['#CCFBF1', '#0B7A70'],
  Trip: ['#DBEAFE', '#1D4ED8'], Rental: ['#EDE9FE', '#6D28D9'],
};

@Component({
  selector: 'sg-assignment-detail-drawer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, FormsModule, DecimalPipe, IconComponent, DialogComponent],
  template: `
    <div class="scrim" (click)="close()"></div>
    <section class="drawer ad" role="dialog" aria-modal="true" [attr.aria-label]="'Assignment ' + (a()?.brief?.number ?? '')">
      @if (a(); as a) {
        <div class="d-head">
          <div class="spacer">
            <div class="h-t">
              <h2 class="num">{{ a.brief.number }}</h2>
              <span class="pill" [class.bad]="a.brief.isOverdue" [class.teal]="!a.brief.isOverdue && a.brief.status === 'Active'" [class.warn]="a.brief.status === 'Draft' || a.brief.status === 'Scheduled'"
                    [class.neutral]="a.brief.status === 'Completed' || a.brief.status === 'Cancelled'">{{ statusText() }}</span>
              <span class="pill" [style.background]="typePill()[0]" [style.color]="typePill()[1]">{{ typeLabel() }}</span>
            </div>
            <div class="muted s" style="margin-top:4px">{{ a.purpose ?? typeLabel() + ' dispatch' }} · created {{ fmt(a.createdUtc) }} by {{ a.createdBy }}</div>
          </div>
          <span class="pop-wrap">
            <button type="button" class="close-x" aria-label="More actions" (click)="more.set(!more())"><sg-icon name="more" /></button>
            @if (more()) {
              <div class="pop menu" role="menu">
                <a role="menuitem" [routerLink]="['/fleet-v2/vehicles', a.brief.vehicleId]">Open vehicle</a>
                @if (a.brief.driverId) { <a role="menuitem" [routerLink]="['/fleet-v2/drivers', a.brief.driverId]">Open driver</a> }
                <button role="menuitem" type="button" (click)="copyLink(); more.set(false)">Copy link</button>
              </div>
            }
          </span>
          <button type="button" class="close-x" aria-label="Close" (click)="close()">×</button>
        </div>

        <div class="d-body body">
          @if (a.conflict) {
            <div class="alert"><div class="al-t">Return is {{ a.daysOverdue }} day{{ a.daysOverdue === 1 ? '' : 's' }} overdue</div><div class="al-d">{{ a.conflict }}</div></div>
          }

          <div class="pair">
            <a class="ent" [routerLink]="['/fleet-v2/vehicles', a.brief.vehicleId]">
              <span class="ico"><sg-icon name="truck" [size]="20" /></span>
              <span><span class="lbl">Vehicle</span><b class="blk">{{ a.brief.vehiclePlate }} · {{ a.vehicleModel }}</b><span class="muted s">{{ a.vehicleState }}</span></span>
            </a>
            <span class="swap" aria-hidden="true">⇄</span>
            @if (a.brief.driverId) {
              <a class="ent" [routerLink]="['/fleet-v2/drivers', a.brief.driverId]">
                <span class="avatar soft" style="width:42px;height:42px">{{ a.driverInitials }}</span>
                <span><span class="lbl">Driver</span><b class="blk">{{ a.brief.driverName }}</b><span class="muted s">{{ a.driverLicense }} · {{ a.driverNote }}</span></span>
              </a>
            } @else { <div class="ent"><span class="avatar soft" style="width:42px;height:42px">—</span><span><span class="lbl">Driver</span><b class="blk">Not set</b><span class="muted s">rental / assign at pickup</span></span></div> }
          </div>

          <div>
            <div class="eyebrow">Lifecycle</div>
            <ol class="life">
              @for (s of a.lifecycle; track s.key) {
                <li [class]="s.state"><div class="bar"></div><div class="l-t">{{ s.label }}</div><div class="l-d" [class.amber]="s.detail === 'no odometer'">{{ s.detail }}</div></li>
              }
            </ol>
          </div>

          <div class="facts">
            <dl class="kv box">
              <div><dt>Planned</dt><dd>{{ planned() }}</dd></div>
              <div><dt>Duration</dt><dd>{{ duration() }}</dd></div>
              <div><dt>Pickup</dt><dd [class.amber]="!a.pickup">{{ a.pickup ?? 'Not recorded' }}</dd></div>
              <div><dt>Drop-off</dt><dd [class.amber]="!a.dropoff">{{ a.dropoff ?? 'Not recorded' }}</dd></div>
              <div><dt>Odometer out</dt><dd [class.amber]="a.odometerOutKm == null">{{ a.odometerOutKm != null ? (a.odometerOutKm | number: '1.0-0') + ' km' : 'Not recorded' }}</dd></div>
              <div><dt>Created by</dt><dd>{{ a.createdBy }}</dd></div>
              @if (a.brief.returnedUtc) {
                <div><dt>Returned</dt><dd>{{ fmt(a.brief.returnedUtc, 'd MMM, h:mm a') }}</dd></div>
                <div><dt>Odometer in</dt><dd>{{ a.odometerInKm != null ? (a.odometerInKm | number: '1.0-0') + ' km' : '—' }}</dd></div>
              }
            </dl>
            @if (a.gps; as g) {
              <div class="gps">
                <b>From GPS · {{ gpsWindow() }}</b>
                <div class="g3"><div><b class="num">{{ g.km | number: '1.0-0' }}</b><span>km driven</span></div><div><b>{{ g.engineOnHours }} h</b><span>engine on</span></div><div><b>{{ g.safetyEvents }}</b><span>safety events</span></div></div>
                @if (g.lastIgnitionOffUtc) { <div class="muted s" style="margin-top:10px">Odometer at {{ fmt(g.lastIgnitionOffUtc, 'd MMM, h:mm a') }} (last ignition off): read from tracker history.</div> }
              </div>
            }
          </div>

          @if (isOpen() && a.canWrite) {
            <div class="ret">
              <b class="r-t">Record return</b>
              <div class="two">
                <label class="field">Returned at<input type="datetime-local" [(ngModel)]="retAt" [max]="nowLocal" /></label>
                <label class="field">Odometer at return<input type="number" min="0" [(ngModel)]="retOdo" placeholder="From tracker history" /></label>
                <label class="field">Fuel level
                  <select [(ngModel)]="retFuel"><option value="NotChecked">Not checked</option><option value="Full">Full</option><option value="ThreeQuarter">3/4</option><option value="Half">1/2</option><option value="Quarter">1/4</option></select></label>
                <label class="field">Condition
                  <select [(ngModel)]="retCond"><option value="NoDamage">No damage reported</option><option value="MinorDamage">Minor damage</option><option value="NeedsInspection">Needs inspection</option></select></label>
                <label class="field span2">Note<textarea rows="2" [(ngModel)]="retNote" maxlength="500" [placeholder]="a.brief.isOverdue ? 'Why was this closed late?' : 'Anything to note about the handback'"></textarea></label>
              </div>
            </div>
          }

          <div>
            <div class="eyebrow">Activity</div>
            <ol class="act">
              @for (x of a.activity; track $index) { <li><span class="muted num">{{ fmt(x.atUtc, 'd MMM') }}</span><span>{{ x.text }}</span></li> }
            </ol>
          </div>
        </div>

        <div class="d-foot">
          @if (isOpen() && a.canWrite) {
            <button type="button" class="btn lg danger-ghost" (click)="cancelOpen.set(true)">Cancel assignment</button>
            <span class="spacer"></span>
            @if (a.brief.status === 'Draft') {
              <button type="button" class="btn lg primary" (click)="approve()" [disabled]="busy()">Approve</button>
            } @else {
              <button type="button" class="btn lg" (click)="openExtend()" [disabled]="busy() || a.brief.type === 'Permanent' || a.brief.type === 'Manual'">Extend</button>
              <button type="button" class="btn lg" (click)="openTransfer()" [disabled]="busy()">Transfer</button>
              <button type="button" class="btn lg primary" (click)="recordReturn()" [disabled]="busy() || !retAt">{{ busy() ? 'Saving…' : 'Close assignment' }}</button>
            }
          } @else {
            <span class="muted s">{{ a.canWrite ? 'This assignment is closed.' : 'Read-only in this view.' }}</span><span class="spacer"></span>
            <button type="button" class="btn lg" (click)="close()">Close</button>
          }
        </div>
      } @else if (missing()) {
        <div class="d-body body"><div class="empty">Assignment not found. <a routerLink="/fleet-v2/assignments">Back to timeline</a></div></div>
      } @else { <div class="d-body body"><div class="skeleton" style="height:90px"></div><div class="skeleton" style="height:240px"></div></div> }
    </section>

    @if (extendOpen()) {
      <sg-dialog title="Extend {{ a()?.brief?.number }}" (closed)="extendOpen.set(false)">
        <label class="field">New expected return<input type="datetime-local" [(ngModel)]="extendTo" /></label>
        <ng-container foot><button type="button" class="btn" (click)="extendOpen.set(false)">Cancel</button><button type="button" class="btn primary" [disabled]="!extendTo || busy()" (click)="extend()">Extend</button></ng-container>
      </sg-dialog>
    }
    @if (transferOpen()) {
      <sg-dialog title="Transfer {{ a()?.brief?.vehiclePlate }} to another driver" (closed)="transferOpen.set(false)">
        <label class="field">New driver
          <select [(ngModel)]="toDriver"><option [ngValue]="null">— choose —</option>
            @for (d of candidates(); track d.id) { <option [ngValue]="d.id" [disabled]="!d.selectable || d.id === a()?.brief?.driverId">{{ d.name }} · {{ d.tag }} · {{ d.safetyScore }}</option> }
          </select></label>
        <label class="field">Note<input [(ngModel)]="transferNote" maxlength="200" /></label>
        <p class="muted s" style="margin:0">Closes {{ a()?.brief?.number }} now and opens a new assignment on the same vehicle.</p>
        <ng-container foot><button type="button" class="btn" (click)="transferOpen.set(false)">Cancel</button><button type="button" class="btn primary" [disabled]="!toDriver || busy()" (click)="transfer()">Transfer</button></ng-container>
      </sg-dialog>
    }
    @if (cancelOpen()) {
      <sg-dialog title="Cancel {{ a()?.brief?.number }}?" (closed)="cancelOpen.set(false)">
        <p style="margin:0">Use this for assignments that never happened. If the vehicle was used, record the return instead.</p>
        <label class="field">Reason<input [(ngModel)]="cancelReason" maxlength="200" /></label>
        <ng-container foot><button type="button" class="btn" (click)="cancelOpen.set(false)">Keep it</button><button type="button" class="btn danger-ghost" [disabled]="busy()" (click)="cancel()">Cancel assignment</button></ng-container>
      </sg-dialog>
    }
  `,
  styles: [`
    .ad { width: min(820px, 100vw); }
    .h-t { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; } .h-t h2 { margin: 0; font-size: 20px; font-weight: 800; } .h-t .pill { padding: 4px 10px; }
    .s { font-size: 12px; } .blk { display: block; } .amber { color: #B45309 !important; }
    .pop-wrap { position: relative; display: inline-flex; }
    .pop { position: absolute; top: calc(100% + 6px); right: 0; z-index: 80; min-width: 180px; background: #fff; border: 1px solid var(--sg-line); border-radius: 12px; box-shadow: var(--shadow-pop); padding: 6px; display: flex; flex-direction: column; }
    .menu a, .menu button { text-align: left; padding: 8px 10px; border-radius: 8px; border: 0; background: transparent; color: var(--sg-ink); text-decoration: none; font-size: 13px; cursor: pointer; }
    .menu a:hover, .menu button:hover { background: var(--sg-selected); }
    .body { padding: 20px 24px; display: flex; flex-direction: column; gap: 20px; }
    .alert { padding: 14px 16px; border-radius: 12px; background: #FEF2F2; border: 1px solid #FECACA; }
    .al-t { font-size: 14px; font-weight: 700; color: #991B1B; } .al-d { font-size: 13px; color: #7F1D1D; margin-top: 4px; line-height: 1.45; }
    .pair { display: flex; flex-wrap: wrap; align-items: stretch; gap: 12px; }
    .ent { flex: 1 1 260px; display: flex; align-items: center; gap: 12px; padding: 12px 14px; border-radius: 12px; border: 1px solid var(--sg-line); color: var(--sg-ink); text-decoration: none; line-height: 1.35; }
    a.ent:hover { border-color: var(--sg-primary); }
    .ico { width: 42px; height: 42px; border-radius: 10px; background: #DBEAFE; color: #1D4ED8; display: flex; align-items: center; justify-content: center; }
    .lbl { display: block; font-size: 12px; color: var(--sg-muted); }
    .swap { display: flex; align-items: center; color: var(--sg-dashed); font-size: 20px; }
    .life { list-style: none; margin: 12px 0 0; padding: 0; display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 6px; }
    .life .bar { height: 6px; border-radius: 3px; background: var(--sg-line); }
    .life .done .bar, .life .current .bar { background: var(--sg-primary); }
    .life .current .bar { background: repeating-linear-gradient(45deg, #0B7A70 0 6px, #5EC4B8 6px 12px); }
    .life .late .bar { background: repeating-linear-gradient(45deg, #B91C1C 0 6px, #FCA5A5 6px 12px); }
    .l-t { font-size: 12px; font-weight: 700; margin-top: 8px; } .l-d { font-size: 12px; color: var(--sg-muted); }
    .life .late .l-t, .life .late .l-d { color: #991B1B; }
    .life .pending .l-t { color: var(--sg-muted); }
    .facts { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 16px; }
    .box { padding: 14px 16px; border-radius: 12px; border: 1px solid var(--sg-line); }
    .gps { padding: 14px 16px; border-radius: 12px; background: var(--sg-surface-2); border: 1px solid var(--sg-line); font-size: 13px; }
    .g3 { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; margin-top: 10px; }
    .g3 div { display: flex; flex-direction: column; } .g3 b { font-size: 18px; font-weight: 800; } .g3 span { font-size: 11px; color: var(--sg-muted); }
    .ret { padding: 16px; border-radius: 14px; border: 2px solid var(--sg-primary); }
    .r-t { font-size: 15px; }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; margin-top: 12px; }
    .two .field input, .two .field select { height: 38px; font-size: 13px; }
    .span2 { grid-column: span 2; }
    .act { list-style: none; margin: 10px 0 0; padding: 0; display: flex; flex-direction: column; gap: 8px; font-size: 13px; }
    .act li { display: flex; gap: 12px; } .act li span:first-child { width: 52px; flex-shrink: 0; }
  `],
})
export class AssignmentDetailDrawer {
  private api = inject(FleetApi);
  private tenant = inject(TenantService);
  private toast = inject(ToastService);
  private router = inject(Router);

  id = routeParam('id') as Signal<string>;
  a = signal<AssignmentDetail | null>(null);
  missing = signal(false);
  busy = signal(false);
  more = signal(false); extendOpen = signal(false); transferOpen = signal(false); cancelOpen = signal(false);
  candidates = signal<DriverCandidate[]>([]);
  readonly nowLocal = toLocalInput(new Date().toISOString());

  retAt = ''; retOdo: number | null = null; retFuel: FuelLevel = 'NotChecked'; retCond: VehicleCondition = 'NoDamage'; retNote = '';
  extendTo = ''; toDriver: number | null = null; transferNote = ''; cancelReason = '';

  isOpen = computed(() => ['Draft', 'Scheduled', 'Active', 'Overdue'].includes(this.a()?.brief.status ?? ''));
  typeLabel = computed(() => TYPE_LABEL[this.a()?.brief.type ?? 'Trip']);
  typePill = computed(() => TYPE_PILL[this.a()?.brief.type ?? 'Trip']);
  statusText = computed(() => {
    const a = this.a(); if (!a) return '';
    if (a.brief.isOverdue) return `Overdue · ${a.daysOverdue} days`;
    return { Draft: 'Awaiting approval', Scheduled: 'Upcoming', Active: 'Active', Completed: 'Completed', Cancelled: 'Cancelled', Overdue: 'Overdue' }[a.brief.status];
  });
  planned = computed(() => {
    const b = this.a()?.brief; if (!b) return '';
    if (!b.expectedReturnUtc) return `${fmtDate(b.startUtc)} – open`;
    return `${fmtDate(b.startUtc, 'd MMM').replace(/^0/, '')} – ${fmtDate(b.expectedReturnUtc)}`;
  });
  duration = computed(() => {
    const b = this.a()?.brief; if (!b) return '';
    const end = b.returnedUtc ?? b.expectedReturnUtc; if (!end) return `${Math.floor((Date.now() - new Date(b.startUtc).getTime()) / 86400000)} days so far`;
    const d = Math.round((new Date(end).getTime() - new Date(b.startUtc).getTime()) / 86400000);
    return d < 1 ? `${Math.round((new Date(end).getTime() - new Date(b.startUtc).getTime()) / 3600000)} h` : `${d} days`;
  });
  gpsWindow = computed(() => {
    const a = this.a(); if (!a) return '';
    const end = a.brief.returnedUtc ?? a.conflictingAssignment?.startUtc ?? new Date().toISOString();
    return `${fmtDate(a.brief.startUtc, 'd MMM').replace(/^0/, '')} – ${fmtDate(end, 'd MMM')}`;
  });

  fmt = fmtDate;

  constructor() {
    effect(() => { const id = Number(this.id()); this.tenant.version(); untracked(() => this.load(id)); });
  }

  private load(id: number): void {
    this.missing.set(false);
    this.api.assignment(id).subscribe({
      next: (a) => {
        this.a.set(a);
        const suggested = a.suggestedReturnUtc ?? new Date().toISOString();
        this.retAt = toLocalInput(new Date(Math.min(Date.now(), new Date(suggested).getTime())).toISOString());
        this.retOdo = a.gps?.odometerAtLastIgnitionOffKm != null ? Math.round(a.gps.odometerAtLastIgnitionOffKm) : null;
      },
      error: (e) => { if (e.status === 404) this.missing.set(true); },
    });
  }

  @HostListener('document:keydown.escape') esc(): void { if (!this.extendOpen() && !this.transferOpen() && !this.cancelOpen()) this.close(); }
  close(): void { void this.router.navigate(['/fleet-v2/assignments']); }

  private done(msg: string): void { this.busy.set(false); this.toast.show(msg); this.tenant.version.update((v) => v + 1); }

  recordReturn(): void {
    const a = this.a(); if (!a || !this.retAt) return;
    this.busy.set(true);
    this.api.recordReturn(a.brief.id, { returnedUtc: fromLocalInput(this.retAt), odometerInKm: this.retOdo, fuel: this.retFuel, condition: this.retCond, note: this.retNote.trim() || null })
      .subscribe({ next: () => { this.done(`${a.brief.number} closed`); this.close(); }, error: () => this.busy.set(false) });
  }

  openExtend(): void {
    const a = this.a(); if (!a) return;
    const base = Math.max(Date.now(), new Date(a.brief.expectedReturnUtc ?? Date.now()).getTime());
    this.extendTo = toLocalInput(new Date(base + 2 * 86400000).toISOString());
    this.extendOpen.set(true);
  }
  extend(): void {
    const a = this.a(); if (!a) return;
    this.busy.set(true);
    this.api.extend(a.brief.id, fromLocalInput(this.extendTo)).subscribe({ next: () => { this.extendOpen.set(false); this.done(`${a.brief.number} extended`); }, error: () => this.busy.set(false) });
  }

  openTransfer(): void {
    const a = this.a(); if (!a) return;
    this.api.driverCandidates(a.brief.vehicleId, new Date().toISOString(), a.brief.expectedReturnUtc).subscribe((c) => this.candidates.set(c));
    this.transferOpen.set(true);
  }
  transfer(): void {
    const a = this.a(); if (!a || !this.toDriver) return;
    this.busy.set(true);
    this.api.transfer(a.brief.id, this.toDriver, null, this.transferNote.trim() || undefined).subscribe({
      next: (r) => { this.transferOpen.set(false); this.done(`Transferred · ${r.number} created`); void this.router.navigate(['/fleet-v2/assignments', r.id]); },
      error: () => this.busy.set(false),
    });
  }

  cancel(): void {
    const a = this.a(); if (!a) return;
    this.busy.set(true);
    this.api.cancel(a.brief.id, this.cancelReason.trim() || undefined).subscribe({ next: () => { this.cancelOpen.set(false); this.done(`${a.brief.number} cancelled`); this.close(); }, error: () => this.busy.set(false) });
  }

  approve(): void {
    const a = this.a(); if (!a) return;
    this.busy.set(true);
    this.api.approve(a.brief.id).subscribe({ next: () => this.done(`${a.brief.number} approved`), error: () => this.busy.set(false) });
  }

  async copyLink(): Promise<void> {
    try { await navigator.clipboard.writeText(location.href); this.toast.show('Link copied'); } catch { /* ignore */ }
  }
}
