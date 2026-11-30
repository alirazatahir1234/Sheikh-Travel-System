import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, take } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { DOC_STATE, DUTY, fmtDate } from '../core/format';
import { DocumentInfo, DriverAvailability, DriverRow, DutyStatus, SafetyEvent } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';

/* ---------------- Duty board: three columns, one click to change duty ---------------- */
@Component({
  selector: 'sg-duty-board-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <main class="page-body">
      <div class="board">
        @for (col of cols; track col.key) {
          <section class="card col">
            <div class="c-head"><span class="dot" [style.background]="duty(col.key).dot"></span><h2>{{ duty(col.key).label }}</h2><span class="muted">{{ by(col.key).length }}</span></div>
            @for (r of by(col.key); track r.id) {
              <article class="drv">
                <a [routerLink]="['/fleet-v2/drivers', r.id]" class="who"><span class="avatar sm soft">{{ r.initials }}</span><span><b>{{ r.name }}</b><span class="sub">{{ r.vehiclePlate ?? 'No vehicle' }} · {{ r.availabilityNote }}</span></span></a>
                <div class="acts">
                  @if (r.duty !== 'OnDuty') { <button type="button" class="btn sm" (click)="set(r, 'OnDuty')" [disabled]="tenant.isAllCompanies()">On duty</button> }
                  @if (r.duty !== 'OffDuty') { <button type="button" class="btn sm" (click)="set(r, 'OffDuty')" [disabled]="tenant.isAllCompanies()">Off duty</button> }
                  @if (r.duty !== 'OnLeave') { <button type="button" class="btn sm" (click)="set(r, 'OnLeave')" [disabled]="tenant.isAllCompanies()">Leave</button> }
                </div>
              </article>
            } @empty { <p class="muted" style="padding:0 14px 14px;margin:0">Nobody.</p> }
          </section>
        }
      </div>
    </main>`,
  styles: [`.board{display:grid;grid-template-columns:repeat(auto-fit,minmax(280px,1fr));gap:16px;align-items:start}
    .col{overflow:hidden}.c-head{display:flex;align-items:center;gap:8px;padding:14px}.c-head h2{flex:1}.dot{width:10px;height:10px;border-radius:50%}
    .drv{margin:0 10px 10px;padding:10px;border:1px solid var(--sg-line);border-radius:12px;display:flex;flex-direction:column;gap:8px}
    .who{display:flex;gap:10px;align-items:center;color:var(--sg-ink);text-decoration:none}.who b{display:block;font-size:13px}.sub{font-size:12px;color:var(--sg-muted)}
    .acts{display:flex;gap:6px;flex-wrap:wrap}`],
})
export class DutyBoardPage {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  rows = signal<DriverRow[]>([]);
  readonly cols: { key: DriverAvailability }[] = [{ key: 'OnTrip' }, { key: 'Available' }, { key: 'OffDuty' }];
  duty = (a: DriverAvailability) => DUTY[a];
  by = (a: DriverAvailability) => this.rows().filter((r) => r.availability === a);
  constructor() { effect(() => { this.tenant.version(); untracked(() => this.load()); }); }
  load(): void { this.api.roster({}).subscribe((r) => this.rows.set(r.rows)); }
  set(r: DriverRow, d: DutyStatus): void {
    this.api.setDuty(r.id, d).subscribe(() => { this.toast.show(`${r.name}: ${d === 'OnDuty' ? 'on duty' : d === 'OffDuty' ? 'off duty' : 'on leave'}`); this.load(); });
  }
}

/* ---------------- Safety & events ---------------- */
@Component({
  selector: 'sg-safety-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  template: `
    <main class="page-body">
      <div class="kpis">
        @for (k of kinds(); track k.kind) { <div class="kpi"><div class="k-label">{{ k.label }}</div><div class="k-row"><span class="k-val">{{ k.n }}</span><span class="k-sub">last {{ days }} days</span></div></div> }
      </div>
      <section class="card clip">
        <div class="bar"><h2 class="spacer">Events</h2>
          <select class="select" aria-label="Period" [(ngModel)]="days" (ngModelChange)="load()"><option [ngValue]="7">Last 7 days</option><option [ngValue]="30">Last 30 days</option><option [ngValue]="90">Last 90 days</option></select>
        </div>
        <div class="tbl-wrap"><table class="tbl"><thead><tr><th>When</th><th>Event</th><th>Driver</th><th>Vehicle</th><th>Detail</th></tr></thead><tbody>
          @for (e of events(); track e.id) {
            <tr><td>{{ fmt(e.atUtc, 'd MMM, h:mm a') }}</td><td><span class="pill sq" [class.bad]="e.kind === 'Overspeed'" [class.warn]="e.kind !== 'Overspeed'">{{ label(e.kind) }}</span></td>
              <td>{{ e.driverName }}</td><td>{{ e.vehiclePlate }}</td><td>{{ e.detail }}</td></tr>
          } @empty { <tr><td colspan="5" class="empty">No events in this period.</td></tr> }
        </tbody></table></div>
      </section>
    </main>`,
  styles: ['.clip{overflow:hidden}.bar{display:flex;align-items:center;gap:10px;padding:12px 14px;border-bottom:1px solid var(--sg-line)}'],
})
export class SafetyPage {
  private api = inject(FleetApi);
  private tenant = inject(TenantService);
  events = signal<SafetyEvent[]>([]);
  days = 7;
  fmt = fmtDate;
  readonly labels: Record<string, string> = { Overspeed: 'Overspeed', HarshBrake: 'Harsh braking', HarshAccel: 'Harsh accel.', Idling: 'Idling' };
  label = (k: string) => this.labels[k] ?? k;
  kinds = computed(() => Object.keys(this.labels).map((k) => ({ kind: k, label: this.labels[k], n: this.events().filter((e) => e.kind === k).length })));
  constructor() { effect(() => { this.tenant.version(); untracked(() => this.load()); }); }
  load(): void { this.api.safetyEvents(undefined, this.days).subscribe((e) => this.events.set(e)); }
}

/* ---------------- Licenses & documents ---------------- */
@Component({
  selector: 'sg-licenses-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <main class="page-body">
      <section class="card clip">
        <div class="tbl-wrap"><table class="tbl" style="min-width:860px"><thead><tr><th>Driver</th><th>License</th><th>Expires</th><th>CNIC</th><th>License copy</th><th>Background check</th><th>Medical certificate</th></tr></thead><tbody>
          @for (x of rows(); track x.row.id) {
            <tr><td><a class="strong" [routerLink]="['/fleet-v2/drivers', x.row.id, 'documents']">{{ x.row.name }}</a></td>
              <td class="num">{{ x.row.licenseNo ?? '—' }}</td>
              <td><span class="pill sq" [class.ok]="x.row.licenseSeverity === 0" [class.warn]="x.row.licenseSeverity === 1" [class.bad]="x.row.licenseSeverity === 2">{{ x.row.licenseExpiresOn ? fmt(x.row.licenseExpiresOn) : 'Missing' }}</span></td>
              @for (doc of x.docs; track doc.docType) { <td><span class="pill sq" [class]="cls(doc)">{{ doc.state === 'Missing' ? 'Missing' : lab(doc) }}</span></td> }
            </tr>
          } @empty { <tr><td colspan="7" class="empty">Loading…</td></tr> }
        </tbody></table></div>
      </section>
    </main>`,
  styles: ['.clip{overflow:hidden}.strong{font-weight:700;text-decoration:none}'],
})
export class LicensesPage {
  private api = inject(FleetApi);
  private tenant = inject(TenantService);
  rows = signal<{ row: DriverRow; docs: DocumentInfo[] }[]>([]);
  fmt = fmtDate;
  cls = (d: DocumentInfo) => DOC_STATE[d.state].cls || 'neutral';
  lab = (d: DocumentInfo) => (d.state === 'Valid' ? 'Verified' : DOC_STATE[d.state].label);
  constructor() {
    effect(() => {
      this.tenant.version();
      // first answer only: this tab needs no safety scores, and documents are fetched once
      untracked(() => this.api.roster({}).pipe(take(1)).subscribe((r) => {
        if (!r.rows.length) { this.rows.set([]); return; }
        forkJoin(r.rows.map((x) => this.api.driverDocuments(x.id))).subscribe((docs) =>
          this.rows.set(r.rows.map((row, i) => ({ row, docs: docs[i] })).sort((a, b) => b.row.licenseSeverity - a.row.licenseSeverity)));
      }));
    });
  }
}

/* ---------------- Verification queue ---------------- */
@Component({
  selector: 'sg-verification-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, FormsModule, DialogComponent],
  template: `
    <main class="page-body">
      @for (x of queue(); track x.row.id) {
        <section class="card card-pad item">
          <div class="who"><span class="avatar soft">{{ x.row.initials }}</span><div class="spacer"><b>{{ x.row.name }}</b><div class="muted" style="font-size:12px">{{ x.row.phone }} · license {{ x.row.licenseNo ?? '—' }} · expires {{ x.row.licenseExpiresOn ? fmt(x.row.licenseExpiresOn) : '—' }}</div></div>
            <a class="btn sm" [routerLink]="['/fleet-v2/drivers', x.row.id]">Open profile</a></div>
          <div class="docs">
            @for (doc of x.docs; track doc.docType) {
              <div class="doc"><span>{{ doc.label }}</span>
                @if (doc.fileUrl) { <a [href]="doc.fileUrl" target="_blank" rel="noopener">View file</a> } @else { <span class="muted">Not uploaded</span> }</div>
            }
          </div>
          <div class="acts">
            <button type="button" class="btn danger-ghost" (click)="rejectFor.set(x.row)" [disabled]="tenant.isAllCompanies()">Reject</button>
            <button type="button" class="btn primary" (click)="verify(x.row)" [disabled]="tenant.isAllCompanies()">Verify driver</button>
          </div>
        </section>
      } @empty { <div class="card card-pad empty">Nothing waiting for verification.</div> }
    </main>
    @if (rejectFor(); as r) {
      <sg-dialog title="Reject {{ r.name }}" (closed)="rejectFor.set(null)">
        <label class="field">Reason (shown to the uploader)<textarea rows="3" [(ngModel)]="reason" placeholder="e.g. CNIC copy is blurry, please re-upload"></textarea></label>
        <ng-container foot><button type="button" class="btn" (click)="rejectFor.set(null)">Cancel</button><button type="button" class="btn primary" [disabled]="!reason.trim()" (click)="reject(r)">Reject</button></ng-container>
      </sg-dialog>
    }`,
  styles: ['.item{display:flex;flex-direction:column;gap:12px}.who{display:flex;gap:12px;align-items:center}.docs{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:8px}.doc{display:flex;justify-content:space-between;padding:10px;border:1px solid var(--sg-line);border-radius:10px;font-size:13px}.acts{display:flex;gap:8px;justify-content:flex-end}'],
})
export class VerificationPage {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  queue = signal<{ row: DriverRow; docs: DocumentInfo[] }[]>([]);
  rejectFor = signal<DriverRow | null>(null);
  reason = '';
  fmt = fmtDate;
  constructor() { effect(() => { this.tenant.version(); untracked(() => this.load()); }); }
  load(): void {
    this.api.roster({}).pipe(take(1)).subscribe((r) => {
      const pending = r.rows.filter((x) => x.verification === 'Pending');
      if (!pending.length) { this.queue.set([]); return; }
      forkJoin(pending.map((p) => this.api.driverDocuments(p.id))).subscribe((d) => this.queue.set(pending.map((row, i) => ({ row, docs: d[i] }))));
    });
  }
  verify(r: DriverRow): void { this.api.setVerification(r.id, 'Verified').subscribe(() => { this.toast.show(`${r.name} verified`); this.tenant.version.update((v) => v + 1); }); }
  reject(r: DriverRow): void {
    this.api.setVerification(r.id, 'Rejected', this.reason.trim()).subscribe(() => {
      this.toast.show(`${r.name} rejected`); this.rejectFor.set(null); this.reason = ''; this.tenant.version.update((v) => v + 1);
    });
  }
}
