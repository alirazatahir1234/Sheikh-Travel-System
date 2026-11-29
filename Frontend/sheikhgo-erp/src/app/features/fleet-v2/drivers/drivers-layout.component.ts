import { ChangeDetectionStrategy, Component, HostListener, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterOutlet } from '@angular/router';
import { concatMap, from, toArray, catchError, of, map } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { DUTY, downloadBlob } from '../core/format';
import { DriverProfileData } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent, SectionHeaderComponent, SectionTab } from '../shared/ui';

const CSV_COLS = ['FullName', 'Phone', 'Address', 'LicenseNo', 'LicenseExpiresOn', 'Department', 'HireDate', 'EmergencyContact'];

function csvCell(v: unknown): string {
  let s = v == null ? '' : String(v);
  if (/^[=+\-@]/.test(s)) s = "'" + s;
  return /[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
}
function splitCsv(line: string): string[] {
  const out: string[] = []; let cur = '', q = false;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (q) { if (c === '"' && line[i + 1] === '"') { cur += '"'; i++; } else if (c === '"') q = false; else cur += c; }
    else if (c === '"') q = true; else if (c === ',') { out.push(cur); cur = ''; } else cur += c;
  }
  out.push(cur); return out;
}

@Component({
  selector: 'sg-drivers-layout',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, SectionHeaderComponent, DialogComponent, FormsModule],
  template: `
    <sg-section-header crumb="Fleet / Drivers" title="Drivers" [tabs]="tabs()">
      <button type="button" class="btn" (click)="importOpen.set(true)" [disabled]="tenant.isAllCompanies()">Bulk import</button>
      <button type="button" class="btn" (click)="exportExcel()">Export Excel</button>
      <button type="button" class="btn primary" (click)="addOpen.set(true)" [disabled]="tenant.isAllCompanies()">+ Add driver</button>
    </sg-section-header>
    <router-outlet />

    @if (importOpen()) {
      <sg-dialog title="Bulk import drivers" (closed)="importOpen.set(false); importLog.set([])">
        <p class="muted" style="margin:0">CSV with header: <code>{{ cols }}</code>. Dates as YYYY-MM-DD. New drivers start as <b>Pending verification</b>.</p>
        <button type="button" class="btn sm" (click)="template()">Download template</button>
        <label class="field">CSV file<input type="file" accept=".csv,text/csv" (change)="file = $any($event.target).files?.[0] ?? null" /></label>
        @if (importLog().length) {
          <ul class="log">@for (l of importLog(); track $index) { <li [class.bad]="!l.ok">{{ l.text }}</li> }</ul>
        }
        <ng-container foot>
          <button type="button" class="btn" (click)="importOpen.set(false); importLog.set([])">Close</button>
          <button type="button" class="btn primary" [disabled]="!file || importing()" (click)="runImport()">{{ importing() ? 'Importing…' : 'Import' }}</button>
        </ng-container>
      </sg-dialog>
    }

    @if (addOpen()) {
      <div class="scrim" (click)="addOpen.set(false)"></div>
      <section class="drawer narrow" role="dialog" aria-modal="true" aria-label="Add driver">
        <div class="d-head">
          <div class="spacer"><div class="muted" style="font-size:12px">Drivers</div><h2 style="margin:2px 0 0;font-size:20px">Add driver</h2></div>
          <button type="button" class="close-x" aria-label="Close" (click)="addOpen.set(false)">×</button>
        </div>
        <form class="d-body form" id="addDriverForm" (ngSubmit)="save()">
          <div class="grid">
            <label class="field">Full name *<input name="n" required maxlength="120" [(ngModel)]="name" /></label>
            <label class="field">Phone<input name="p" inputmode="tel" placeholder="03XX XXXXXXX" [(ngModel)]="d.phone" /></label>
            <label class="field">Address<input name="a" [(ngModel)]="d.address" /></label>
            <label class="field">Department<input name="dep" [(ngModel)]="d.department" /></label>
            <label class="field">License no.<input name="l" [(ngModel)]="d.licenseNo" placeholder="LHR-D-10002" /></label>
            <label class="field">License expires<input name="le" type="date" [(ngModel)]="d.licenseExpiresOn" /></label>
            <label class="field">Hire date<input name="h" type="date" [(ngModel)]="d.hireDate" /></label>
            <label class="field">Emergency contact<input name="e" [(ngModel)]="d.emergencyContact" /></label>
          </div>
          <p class="muted" style="margin:0;font-size:12px">Upload CNIC and license copies on the driver's profile to send them for verification.</p>
        </form>
        <div class="d-foot"><button type="button" class="btn" (click)="addOpen.set(false)">Cancel</button><span class="spacer"></span>
          <button type="submit" form="addDriverForm" class="btn primary" [disabled]="!name.trim() || saving()">{{ saving() ? 'Saving…' : 'Save driver' }}</button></div>
      </section>
    }
  `,
  styles: [`.form{padding:20px 24px;display:flex;flex-direction:column;gap:14px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:12px}
    .log{margin:0;padding-left:18px;max-height:200px;overflow:auto;font-size:13px}.log li.bad{color:var(--bad-fg)} code{font-size:12px}`],
})
export class DriversLayoutComponent {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  private router = inject(Router);
  readonly cols = CSV_COLS.join(',');

  pending = signal(0);
  tabs = signal<SectionTab[]>(this.makeTabs(0));
  importOpen = signal(false); addOpen = signal(false); importing = signal(false); saving = signal(false);
  importLog = signal<{ ok: boolean; text: string }[]>([]);
  file: File | null = null;
  name = '';
  d: DriverProfileData = {};

  constructor() {
    effect(() => { this.tenant.version(); untracked(() => this.api.roster({}).subscribe((r) => this.tabs.set(this.makeTabs(r.rows.filter((x) => x.verification === 'Pending').length)))); });
  }

  private makeTabs(pending: number): SectionTab[] {
    return [
      { label: 'Roster', link: '/fleet-v2/drivers', exact: true },
      { label: 'Duty board', link: '/fleet-v2/drivers/duty' },
      { label: 'Safety & events', link: '/fleet-v2/drivers/safety' },
      { label: 'Licenses & documents', link: '/fleet-v2/drivers/licenses' },
      { label: 'Verification queue', link: '/fleet-v2/drivers/verification', badge: pending || null },
    ];
  }

  @HostListener('document:keydown.escape') esc(): void { this.addOpen.set(false); }

  exportExcel(): void {
    this.api.roster({}).subscribe((r) => {
      const head = ['Name', 'Phone', 'Duty', 'Note', 'Vehicle', 'Today drive (min)', 'Today km', 'Safety', 'Events (7d)', 'License', 'License expires', 'Verified'];
      const lines = r.rows.map((x) => [x.name, x.phone, DUTY[x.availability].label, x.availabilityNote, x.vehiclePlate ?? '', x.todayDriveMin, x.todayKm, x.safetyScore,
        x.eventsSummary, x.licenseNo ?? '', x.licenseExpiresOn ?? '', x.verification].map(csvCell).join(','));
      downloadBlob(new Blob(['﻿' + [head.join(','), ...lines].join('\r\n')], { type: 'text/csv;charset=utf-8' }), `drivers-${new Date().toISOString().slice(0, 10)}.csv`);
    });
  }

  template(): void {
    downloadBlob(new Blob([CSV_COLS.join(',') + '\r\nAli Raza,03001234567,"Township, Lahore",LHR-D-20001,2028-05-01,Transport,2026-01-15,0300 0000000\r\n'], { type: 'text/csv' }), 'drivers-import-template.csv');
  }

  async runImport(): Promise<void> {
    if (!this.file) return;
    const text = (await this.file.text()).replace(/^﻿/, '');
    const lines = text.split(/\r?\n/).filter((l) => l.trim());
    const head = splitCsv(lines[0] ?? '').map((h) => h.trim().toLowerCase());
    const idx = (c: string) => head.indexOf(c.toLowerCase());
    if (idx('FullName') < 0) { this.importLog.set([{ ok: false, text: 'Header must include FullName.' }]); return; }
    const rows = lines.slice(1, 1001).map((l, i) => {
      const f = splitCsv(l); const g = (c: string) => { const j = idx(c); return j >= 0 && f[j]?.trim() ? f[j].trim() : null; };
      return { line: i + 2, name: g('FullName'), data: { phone: g('Phone'), address: g('Address'), licenseNo: g('LicenseNo'), licenseExpiresOn: g('LicenseExpiresOn'),
        department: g('Department'), hireDate: g('HireDate'), emergencyContact: g('EmergencyContact') } as DriverProfileData };
    });
    this.importing.set(true);
    from(rows).pipe(
      concatMap((r) => !r.name ? of({ ok: false, text: `Row ${r.line}: FullName is required` })
        : this.api.createDriver(r.name, r.data).pipe(map(() => ({ ok: true, text: `Row ${r.line}: ${r.name} added` })),
            catchError((e) => of({ ok: false, text: `Row ${r.line}: ${e?.error?.message ?? 'failed'}` })))),
      toArray(),
    ).subscribe((log) => {
      this.importing.set(false); this.importLog.set(log);
      const ok = log.filter((l) => l.ok).length;
      this.toast.show(`${ok} of ${log.length} driver(s) imported`, ok === log.length ? 'ok' : 'info');
      if (ok) this.tenant.version.update((v) => v + 1);
    });
  }

  save(): void {
    const n = this.name.trim(); if (!n) return;
    this.saving.set(true);
    const data = Object.fromEntries(Object.entries(this.d).map(([k, v]) => [k, v === '' ? null : v])) as DriverProfileData;
    this.api.createDriver(n, data).subscribe({
      next: (id) => {
        this.saving.set(false); this.addOpen.set(false); this.toast.show(`${n} added`); this.name = ''; this.d = {};
        this.tenant.version.update((v) => v + 1); void this.router.navigate(['/fleet-v2/drivers', id]);
      },
      error: () => this.saving.set(false),
    });
  }
}
