import { ChangeDetectionStrategy, Component, HostListener, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterOutlet } from '@angular/router';
import { concatMap, from, toArray, catchError, of, map, take, last } from 'rxjs';
import { toZonedDateInput, zonedAddDays } from '../../../core/utils/zoned-time.util';
import { FleetApi } from '../core/fleet-api.service';
import { DUTY, downloadBlob } from '../core/format';
import { DriverProfileData, VehicleGroup } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent, SectionHeaderComponent, SectionTab } from '../shared/ui';

const CSV_COLS = ['FullName', 'Phone', 'Email', 'DateOfBirth', 'Address', 'LicenseNo', 'LicenseExpiresOn', 'Department', 'HireDate', 'EmergencyContact'];
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
/** Same rule as the API's CreateDriverCommandValidator. */
const PHONE = /^\+?\(?[0-9][0-9\s\-()]{6,19}$/;
const DAY = /^\d{4}-\d{2}-\d{2}$/;

/** Latest date of birth for someone 18 on `todayIso` (YYYY-MM-DD). */
export function adultBornBy(todayIso: string): string {
  return `${Number(todayIso.slice(0, 4)) - 18}${todayIso.slice(4, 10)}`;
}

/** Problems that stop a driver from being saved — the API's own rules, checked before the request. */
export function driverFormProblems(name: string, d: DriverProfileData, todayIso: string): string[] {
  const p: string[] = [];
  if (!name.trim()) p.push('Full name is required.');
  if (!d.phone?.trim()) p.push('Phone is required.');
  else if (!PHONE.test(d.phone.trim())) p.push('Phone must be a phone number (digits, +, spaces or dashes).');
  if (!d.email?.trim()) p.push('Email is required.');
  else if (!EMAIL.test(d.email.trim())) p.push('Email is not a valid address.');
  if (!d.dateOfBirth || !DAY.test(d.dateOfBirth)) p.push('Date of birth is required (YYYY-MM-DD).');
  else if (d.dateOfBirth > adultBornBy(todayIso)) p.push('Driver must be at least 18 years old.');
  if (!d.licenseNo?.trim()) p.push('License number is required.');
  if (!d.licenseExpiresOn || !DAY.test(d.licenseExpiresOn)) p.push('License expiry is required (YYYY-MM-DD).');
  else if (d.licenseExpiresOn <= todayIso) p.push('License must not be expired.');
  if (d.hireDate && (!DAY.test(d.hireDate) || d.hireDate > todayIso)) p.push('Hire date cannot be in the future.');
  return p;
}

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
        <form class="d-body form" id="addDriverForm" (ngSubmit)="save()" novalidate>
          <div class="grid">
            <label class="field">Full name *<input name="n" required maxlength="120" [(ngModel)]="name" /></label>
            <label class="field">Phone *<input name="p" required inputmode="tel" placeholder="03XX XXXXXXX" [(ngModel)]="d.phone" /></label>
            <label class="field">Email *<input name="em" required type="email" maxlength="200" [(ngModel)]="d.email" /></label>
            <label class="field">Date of birth *<input name="dob" required type="date" [max]="dobMax" [(ngModel)]="d.dateOfBirth" /></label>
            <label class="field">Address<input name="a" [(ngModel)]="d.address" /></label>
            <label class="field">Department<select name="dep" [(ngModel)]="d.departmentId"><option [ngValue]="null">Not set</option>@for (g of departments(); track g.id) { <option [ngValue]="g.id">{{ g.name }}</option> }</select></label>
            <label class="field">License no. *<input name="l" required maxlength="30" [(ngModel)]="d.licenseNo" placeholder="LHR-D-10002" /></label>
            <label class="field">License expires *<input name="le" required type="date" [min]="tomorrow" [(ngModel)]="d.licenseExpiresOn" /></label>
            <label class="field">Hire date<input name="h" type="date" [max]="today" [(ngModel)]="d.hireDate" /></label>
            <label class="field">Emergency contact<input name="e" [(ngModel)]="d.emergencyContact" /></label>
          </div>
          @if (tried() && problems().length) {
            <ul class="problems" role="alert">@for (p of problems(); track p) { <li>{{ p }}</li> }</ul>
          }
          <p class="muted" style="margin:0;font-size:12px">Upload CNIC and license copies on the driver's profile to send them for verification.</p>
        </form>
        <div class="d-foot"><button type="button" class="btn" (click)="addOpen.set(false)">Cancel</button><span class="spacer"></span>
          <button type="submit" form="addDriverForm" class="btn primary" [disabled]="!name.trim() || saving()">{{ saving() ? 'Saving…' : 'Save driver' }}</button></div>
      </section>
    }
  `,
  styles: [`.form{padding:20px 24px;display:flex;flex-direction:column;gap:14px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:12px}
    .log{margin:0;padding-left:18px;max-height:200px;overflow:auto;font-size:13px}.log li.bad{color:var(--bad-fg)} code{font-size:12px}
    .problems{margin:0;padding-left:18px;color:var(--bad-fg);font-size:13px}`],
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
  departments = signal<VehicleGroup[]>([]);
  tried = signal(false);
  problems = signal<string[]>([]);
  readonly today = toZonedDateInput(new Date());
  readonly tomorrow = toZonedDateInput(zonedAddDays(new Date(), 1));
  readonly dobMax = adultBornBy(this.today);

  constructor() {
    effect(() => {
      this.tenant.version();
      untracked(() => {
        // the tab badge needs no safety scores: first answer only
        this.api.roster({}).pipe(take(1)).subscribe((r) => this.tabs.set(this.makeTabs(r.rows.filter((x) => x.verification === 'Pending').length)));
        this.api.groups().subscribe({ next: (g) => this.departments.set(g), error: () => this.departments.set([]) });
      });
    });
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
    // last(): one file, with safety scores once they are in (or after the scores timeout)
    this.api.roster({}).pipe(last()).subscribe((r) => {
      const head = ['Name', 'Phone', 'Duty', 'Note', 'Vehicle', 'Today drive (min)', 'Today km', 'Safety', 'Events (7d)', 'License', 'License expires', 'Verified'];
      const lines = r.rows.map((x) => [x.name, x.phone, DUTY[x.availability].label, x.availabilityNote, x.vehiclePlate ?? '', x.todayDriveMin, x.todayKm, x.safetyScore,
        x.eventsSummary, x.licenseNo ?? '', x.licenseExpiresOn ?? '', x.verification].map(csvCell).join(','));
      downloadBlob(new Blob(['﻿' + [head.join(','), ...lines].join('\r\n')], { type: 'text/csv;charset=utf-8' }), `drivers-${new Date().toISOString().slice(0, 10)}.csv`);
    });
  }

  template(): void {
    downloadBlob(new Blob([CSV_COLS.join(',') + '\r\nAli Raza,03001234567,ali.raza@example.com,1990-04-12,"Township, Lahore",LHR-D-20001,2028-05-01,Transport,2026-01-15,0300 0000000\r\n'], { type: 'text/csv' }), 'drivers-import-template.csv');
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
      const department = g('Department');
      const departmentId = department ? this.departments().find((x) => x.name.trim().toLowerCase() === department.toLowerCase())?.id ?? null : null;
      return { line: i + 2, name: g('FullName') ?? '', data: { phone: g('Phone'), email: g('Email'), dateOfBirth: g('DateOfBirth'), address: g('Address'), licenseNo: g('LicenseNo'),
        licenseExpiresOn: g('LicenseExpiresOn'), department, departmentId, hireDate: g('HireDate'), emergencyContact: g('EmergencyContact') } as DriverProfileData };
    });
    this.importing.set(true);
    from(rows).pipe(
      concatMap((r) => {
        const problems = driverFormProblems(r.name, r.data, this.today);
        if (r.data.department && r.data.departmentId == null) problems.push(`Department "${r.data.department}" not found`);
        return problems.length ? of({ ok: false, text: `Row ${r.line}: ${problems.join(' ')}` })
          : this.api.createDriver(r.name, r.data).pipe(map(() => ({ ok: true, text: `Row ${r.line}: ${r.name} added` })),
              catchError((e) => of({ ok: false, text: `Row ${r.line}: ${e?.error?.message ?? 'failed'}` })));
      }),
      toArray(),
    ).subscribe((log) => {
      this.importing.set(false); this.importLog.set(log);
      const ok = log.filter((l) => l.ok).length;
      this.toast.show(`${ok} of ${log.length} driver(s) imported`, ok === log.length ? 'ok' : 'info');
      if (ok) this.tenant.version.update((v) => v + 1);
    });
  }

  save(): void {
    const n = this.name.trim();
    const data = Object.fromEntries(Object.entries(this.d).map(([k, v]) => [k, v === '' ? null : v])) as DriverProfileData;
    this.tried.set(true);
    this.problems.set(driverFormProblems(n, data, this.today));
    if (this.problems().length) return;
    this.saving.set(true);
    this.api.createDriver(n, data).subscribe({
      next: (id) => {
        this.saving.set(false); this.addOpen.set(false); this.toast.show(`${n} added`); this.name = ''; this.d = {}; this.tried.set(false); this.problems.set([]);
        this.tenant.version.update((v) => v + 1); void this.router.navigate(['/fleet-v2/drivers', id]);
      },
      error: () => this.saving.set(false),
    });
  }
}
