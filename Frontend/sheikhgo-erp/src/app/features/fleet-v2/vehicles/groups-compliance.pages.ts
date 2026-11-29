import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { FleetApi } from '../core/fleet-api.service';
import { DOC_STATE, ago, fmtDate } from '../core/format';
import { AlertItem, ComplianceRow, DocumentInfo, VehicleGroup } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DocUploadDialogComponent } from '../shared/doc-upload-dialog.component';
import { DialogComponent } from '../shared/ui';

/* ---------------- Groups & tags ---------------- */
@Component({
  selector: 'sg-groups-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, DialogComponent],
  template: `
    <main class="page-body">
      <section class="card clip">
        <div class="row-sb pad"><h2>Fleet groups</h2><button type="button" class="btn md primary" (click)="open.set(true)" [disabled]="tenant.isAllCompanies()">+ New group</button></div>
        <div class="tbl-wrap"><table class="tbl"><thead><tr><th>Group</th><th>Branch</th><th>Vehicles</th><th></th></tr></thead><tbody>
          @for (g of groups(); track g.id) {
            <tr><td><b>{{ g.name }}</b></td><td>{{ g.branchName ?? '—' }}</td><td class="num">{{ g.vehicles }}</td>
              <td style="text-align:right"><a class="btn sm" routerLink="/fleet-v2/vehicles/register">View in register</a></td></tr>
          } @empty { <tr><td colspan="4" class="empty">No groups yet. Groups organise the live map and reports (e.g. “Airport shuttles”, “Cargo”).</td></tr> }
        </tbody></table></div>
      </section>
      <p class="muted" style="margin:0;font-size:13px">Tip: select vehicles in the Register and use <b>Move to group</b> to fill a group.</p>
    </main>
    @if (open()) {
      <sg-dialog title="New fleet group" (closed)="open.set(false)">
        <label class="field">Name<input [(ngModel)]="name" maxlength="100" (keydown.enter)="create()" /></label>
        <ng-container foot><button type="button" class="btn" (click)="open.set(false)">Cancel</button><button type="button" class="btn primary" [disabled]="!name.trim()" (click)="create()">Create</button></ng-container>
      </sg-dialog>
    }`,
  styles: ['.clip{overflow:hidden}.pad{padding:14px 16px}.row-sb{display:flex;justify-content:space-between;align-items:center}'],
})
export class GroupsPage {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  groups = signal<VehicleGroup[]>([]);
  open = signal(false);
  name = '';
  constructor() { effect(() => { this.tenant.version(); untracked(() => this.load()); }); }
  load(): void { this.api.groups().subscribe((g) => this.groups.set(g)); }
  create(): void {
    const n = this.name.trim(); if (!n) return;
    this.api.createGroup(n).subscribe(() => { this.toast.show(`Group “${n}” created`); this.open.set(false); this.name = ''; this.load(); });
  }
}

/* ---------------- Documents & compliance ---------------- */
@Component({
  selector: 'sg-compliance-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DocUploadDialogComponent],
  template: `
    <main class="page-body">
      <div class="kpis">
        <div class="kpi"><div class="k-label">All valid</div><div class="k-row"><span class="k-val" style="color:#15803D">{{ count('ok') }}</span><span class="k-sub">vehicles</span></div></div>
        <div class="kpi" [class.warn]="count('attention') > 0"><div class="k-label">Needs attention</div><div class="k-row"><span class="k-val">{{ count('attention') }}</span><span class="k-sub">missing, expiring or pending</span></div></div>
        <div class="kpi" [class.bad]="count('expired') > 0"><div class="k-label">Expired</div><div class="k-row"><span class="k-val">{{ count('expired') }}</span><span class="k-sub">blocks dispatch</span></div></div>
      </div>
      <section class="card clip">
        <div class="tbl-wrap"><table class="tbl" style="min-width:900px"><thead><tr><th>Vehicle</th>@for (h of headers(); track h) { <th>{{ h }}</th> }<th>Overall</th></tr></thead><tbody>
          @for (r of rows(); track r.vehicleId) {
            <tr><td><a class="strong" [routerLink]="['/fleet-v2/vehicles', r.vehicleId, 'documents']">{{ r.plate }}</a></td>
              @for (d of r.documents; track d.docType) {
                <td>@if (d.state === 'Missing') { <button type="button" class="btn sm dashed-primary" (click)="up.set({ id: r.vehicleId, doc: d })" [disabled]="tenant.isAllCompanies()">+ Upload</button> }
                    @else { <span class="pill sq" [class]="cls(d)">{{ label(d) }}</span> }</td>
              }
              <td><span class="pill sq" [class.ok]="r.overall === 'ok'" [class.warn]="r.overall === 'attention'" [class.bad]="r.overall === 'expired'">{{ r.overall === 'ok' ? 'All valid' : r.overall === 'expired' ? 'Expired' : 'Attention' }}</span></td></tr>
          } @empty { <tr><td colspan="6" class="empty">Loading…</td></tr> }
        </tbody></table></div>
      </section>
    </main>
    @if (up(); as u) { <sg-doc-upload-dialog owner="vehicle" [ownerId]="u.id" [docType]="u.doc.docType" [label]="u.doc.label" (closed)="up.set(null)" (uploaded)="up.set(null); load()" /> }`,
  styles: ['.clip{overflow:hidden}.strong{font-weight:700;text-decoration:none}'],
})
export class CompliancePage {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  rows = signal<ComplianceRow[]>([]);
  up = signal<{ id: number; doc: DocumentInfo } | null>(null);
  headers = computed(() => this.rows()[0]?.documents.map((d) => d.label) ?? ['Insurance', 'Registration book', 'Fitness certificate', 'Route permit']);
  constructor() { effect(() => { this.tenant.version(); untracked(() => this.load()); }); }
  load(): void { this.api.compliance().subscribe((r) => this.rows.set(r)); }
  count(k: ComplianceRow['overall']): number { return this.rows().filter((r) => r.overall === k).length; }
  cls = (d: DocumentInfo) => DOC_STATE[d.state].cls;
  label = (d: DocumentInfo) => d.state === 'Valid' && d.expiresOn ? `to ${fmtDate(d.expiresOn)}` : d.state === 'ExpiringSoon' ? `Expires ${fmtDate(d.expiresOn, 'd MMM')}` : DOC_STATE[d.state].label;
}

/* ---------------- Alerts (top-bar bell) ---------------- */
@Component({
  selector: 'sg-alerts-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <div class="page-head"><div class="row"><div><div class="crumb">Fleet / Alerts</div><h1>Alerts</h1></div></div><div style="height:14px"></div></div>
    <main class="page-body">
      <section class="card">
        <ul class="feed">
          @for (a of items(); track a.id) {
            <li><span class="pill sq" [class.bad]="a.severity === 'danger'" [class.warn]="a.severity !== 'danger'">{{ a.kind }}</span>
              <span class="spacer"><b>{{ a.vehiclePlate }}</b> · {{ a.text }}{{ a.driverName ? ' · ' + a.driverName : '' }}</span>
              <span class="muted" style="font-size:12px">{{ agoTxt(a.atUtc) }}</span></li>
          } @empty { <li class="empty">No alerts in the last 24 hours.</li> }
        </ul>
      </section>
      <a routerLink="/fleet-v2/vehicles" class="muted" style="font-size:13px">← Back to live map</a>
    </main>`,
  styles: ['.feed{list-style:none;margin:0;padding:0 16px}.feed li{display:flex;align-items:center;gap:12px;padding:14px 0;border-top:1px solid var(--sg-line-3);font-size:13px}.feed li:first-child{border-top:0}'],
})
export class AlertsPage {
  private api = inject(FleetApi);
  private tenant = inject(TenantService);
  items = signal<AlertItem[]>([]);
  agoTxt = ago;
  constructor() { effect(() => { this.tenant.version(); untracked(() => this.api.alerts().subscribe((a) => this.items.set(a))); }); }
}
