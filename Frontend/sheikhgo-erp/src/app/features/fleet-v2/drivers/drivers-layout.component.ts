import { ChangeDetectionStrategy, Component, HostListener, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, Router, RouterOutlet } from '@angular/router';
import { last, take } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { TenantBranding, TenantConfigService } from '../../../core/services/tenant-config.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { toZonedDateInput, zonedAddDays } from '../../../core/utils/zoned-time.util';
import { FleetApi } from '../core/fleet-api.service';
import { DUTY, downloadBlob } from '../core/format';
import { DriverProfileData, FormChoices } from '../core/models';
import { queryParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { SectionHeaderComponent, SectionTab } from '../shared/ui';
import { BulkDriverImportDialogComponent } from './bulk-driver-import-dialog/bulk-driver-import-dialog.component';
import { DRIVER_GENDERS, DRIVER_NATIONALITIES } from './driver-choices';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
/** Same rule as the API's CreateDriverCommandValidator. */
const PHONE = /^\+?\(?[0-9][0-9\s\-()]{6,19}$/;
const DAY = /^\d{4}-\d{2}-\d{2}$/;
/** A Pakistani CNIC: 13 digits, dashes optional (35202-1234567-1). */
const CNIC = /^\d{5}-?\d{7}-?\d$/;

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
  // Email is optional (many drivers have none); when given it must be a valid address.
  if (d.email?.trim() && !EMAIL.test(d.email.trim())) p.push('Email is not a valid address.');
  if (!d.dateOfBirth || !DAY.test(d.dateOfBirth)) p.push('Date of birth is required (YYYY-MM-DD).');
  else if (d.dateOfBirth > adultBornBy(todayIso)) p.push('Driver must be at least 18 years old.');
  if (d.cnic?.trim() && !CNIC.test(d.cnic.trim())) p.push('CNIC must be 13 digits, e.g. 35202-1234567-1.');
  if (!d.licenseNo?.trim()) p.push('License number is required.');
  if (!d.licenseExpiresOn || !DAY.test(d.licenseExpiresOn)) p.push('License expiry is required (YYYY-MM-DD).');
  else if (d.licenseExpiresOn <= todayIso) p.push('License must not be expired.');
  if (d.hireDate && (!DAY.test(d.hireDate) || d.hireDate > todayIso)) p.push('Hire date cannot be in the future.');
  return p;
}

/**
 * The company code a driver types in the app when the same phone and password exist in two companies:
 * the selected company's slug for a platform user, else the signed-in user's own company slug from branding.
 * Null (line hidden) for All companies, no company picked, or a stale branding of another company.
 * "default" is shown: it is Sheikh Travel's real slug, and the API accepts it as a typed code.
 */
export function driverAppCompanyCode(
  ctx: Pick<TenantContextService, 'isAllCompanies' | 'canUseSwitcher' | 'currentTenantId' | 'currentTenant'>,
  homeTenantId: number | null | undefined,
  branding: Pick<TenantBranding, 'id' | 'slug'> | null | undefined,
): string | null {
  if (ctx.isAllCompanies) return null;
  let slug: string | null | undefined;
  if (ctx.canUseSwitcher) slug = ctx.currentTenant && ctx.currentTenant.id === ctx.currentTenantId ? ctx.currentTenant.slug : null;
  else slug = branding && homeTenantId != null && branding.id === homeTenantId ? branding.slug : null;
  const code = (slug ?? '').trim().toLowerCase();
  return code || null;
}

function csvCell(v: unknown): string {
  let s = v == null ? '' : String(v);
  if (/^[=+\-@]/.test(s)) s = "'" + s;
  return /[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
}

@Component({
  selector: 'sg-drivers-layout',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, SectionHeaderComponent, FormsModule],
  template: `
    <sg-section-header crumb="Fleet / Drivers" title="Drivers" [tabs]="tabs()">
      @if (canCreate) { <button type="button" class="btn" (click)="openImport()" [disabled]="tenant.isAllCompanies()">Bulk import</button> }
      <button type="button" class="btn" (click)="exportExcel()">Export Excel</button>
      @if (canCreate) { <button type="button" class="btn primary" (click)="addOpen.set(true)" [disabled]="tenant.isAllCompanies()">+ Add driver</button> }
    </sg-section-header>
    @if (companyCode(); as code) { <p class="muted company-code">Driver app company code: <b>{{ code }}</b></p> }
    <router-outlet />

    @if (addOpen()) {
      <div class="scrim" (click)="addOpen.set(false)"></div>
      <section class="drawer narrow" role="dialog" aria-modal="true" aria-label="Add driver">
        <div class="d-head">
          <div class="spacer"><div class="muted" style="font-size:12px">Drivers</div><h2 style="margin:2px 0 0;font-size:20px">Add driver</h2></div>
          <button type="button" class="close-x" aria-label="Close" (click)="addOpen.set(false)">×</button>
        </div>
        <form class="d-body form" id="addDriverForm" (ngSubmit)="save()" novalidate>
          <div class="eyebrow">Personal</div>
          <div class="grid">
            <label class="field">Full name *<input name="n" required maxlength="120" [(ngModel)]="name" /></label>
            <label class="field">Phone *<input name="p" required maxlength="20" inputmode="tel" placeholder="03XX XXXXXXX" [(ngModel)]="d.phone" /></label>
            <label class="field">Email *<input name="em" type="email" required maxlength="200" autocomplete="off" [(ngModel)]="d.email" /></label>
            <label class="field">Date of birth *<input name="dob" type="date" required [max]="dobMax" [(ngModel)]="d.dateOfBirth" /></label>
            <label class="field">Gender<select name="g" [(ngModel)]="d.gender">
              <option [ngValue]="null">Not set</option>
              @for (x of genders; track x) { <option [ngValue]="x">{{ x }}</option> }
            </select></label>
            <label class="field">Nationality<select name="nat" [(ngModel)]="d.nationality">
              <option [ngValue]="null">Not set</option>
              @for (x of nationalities; track x) { <option [ngValue]="x">{{ x }}</option> }
            </select></label>
            <label class="field">CNIC<input name="cnic" inputmode="numeric" maxlength="15" placeholder="35202-1234567-1" autocomplete="off" [(ngModel)]="d.cnic" /></label>
            <label class="field">Address<input name="a" [(ngModel)]="d.address" /></label>
            <label class="field">Emergency contact name<input name="ecn" maxlength="100" [(ngModel)]="d.emergencyContactName" /></label>
            <label class="field">Emergency contact phone<input name="e" inputmode="tel" maxlength="200" [(ngModel)]="d.emergencyContact" /></label>
          </div>
          <div class="eyebrow">License</div>
          <div class="grid">
            <label class="field">License no. *<input name="l" required maxlength="30" [(ngModel)]="d.licenseNo" placeholder="LHR-D-10002" /></label>
            <label class="field">License expires *<input name="le" type="date" required [min]="tomorrow" [(ngModel)]="d.licenseExpiresOn" /></label>
          </div>
          <div class="eyebrow">Organisation</div>
          <div class="grid">
            <label class="field">Branch<select name="br" [(ngModel)]="d.branchId">
              <option [ngValue]="null">Not set</option>
              @for (b of choices().branches; track b.id) { <option [ngValue]="b.id">{{ b.name }}</option> }
            </select></label>
            <label class="field">Department<select name="dep" [(ngModel)]="d.departmentId">
              <option [ngValue]="null">Not set</option>
              @for (x of departmentsFor(d.branchId); track x.id) { <option [ngValue]="x.id">{{ x.name }}</option> }
            </select></label>
            <label class="field">Hire date<input name="h" type="date" [max]="today" [(ngModel)]="d.hireDate" /></label>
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
    .problems{margin:0;padding-left:18px;color:var(--bad-fg);font-size:13px}
    .company-code{margin:0 0 8px;font-size:12px}`],
})
export class DriversLayoutComponent {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  private dialog = inject(MatDialog);
  private auth = inject(AuthService);
  private ctx = inject(TenantContextService);
  private config = inject(TenantConfigService);
  private addParam = queryParam('add');
  /** As the old /drivers/new route required. */
  readonly canCreate = this.auth.hasPermission('Driver.Create');
  readonly genders = DRIVER_GENDERS;
  readonly nationalities = DRIVER_NATIONALITIES;

  pending = signal(0);
  tabs = signal<SectionTab[]>(this.makeTabs(0));
  addOpen = signal(false); saving = signal(false);
  name = '';
  d: DriverProfileData = emptyDriver();
  choices = signal<FormChoices>({ branches: [], departments: [], currencies: [] });
  tried = signal(false);
  problems = signal<string[]>([]);
  /** Read-only hint for the rare driver login that asks for a company code. */
  companyCode = signal<string | null>(null);
  readonly today = toZonedDateInput(new Date());
  readonly tomorrow = toZonedDateInput(zonedAddDays(new Date(), 1));
  readonly dobMax = adultBornBy(this.today);

  constructor() {
    effect(() => {
      this.tenant.version();
      untracked(() => {
        // the tab badge needs no safety scores: first answer only
        this.api.roster({}).pipe(take(1)).subscribe((r) => this.tabs.set(this.makeTabs(r.rows.filter((x) => x.verification === 'Pending').length)));
        this.api.formChoices().subscribe((c) => this.choices.set(c));
        this.config.loadBranding().pipe(take(1)).subscribe((b) =>
          this.companyCode.set(driverAppCompanyCode(this.ctx, this.auth.getCurrentUser()?.tenantId, b)));
      });
    });
    // The old register page's address (/drivers/new) redirects here with ?add=1.
    effect(() => {
      if (this.addParam() !== '1') return;
      untracked(() => {
        if (this.canCreate && !this.tenant.isAllCompanies()) this.addOpen.set(true);
        void this.router.navigate([], { relativeTo: this.route, queryParams: { add: null }, queryParamsHandling: 'merge', replaceUrl: true });
      });
    });
  }

  departmentsFor(branchId?: number | null) {
    const all = this.choices().departments;
    return branchId ? all.filter((x) => !x.branchId || x.branchId === branchId) : all;
  }

  private makeTabs(pending: number): SectionTab[] {
    return [
      { label: 'Roster', link: '/drivers', exact: true },
      { label: 'Duty board', link: '/drivers/duty' },
      { label: 'Safety & events', link: '/drivers/safety' },
      { label: 'Licenses & documents', link: '/drivers/licenses' },
      { label: 'Verification queue', link: '/drivers/verification', badge: pending || null },
      { label: 'Client ratings', link: '/drivers/client-ratings' },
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

  /** The old driver page's import (CSV or Excel, dry run, skip duplicates) through the API's bulk create. */
  openImport(): void {
    this.dialog.open(BulkDriverImportDialogComponent, { width: '800px' }).afterClosed().subscribe((r) => {
      if (r?.created) this.tenant.version.update((v) => v + 1);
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
        this.saving.set(false); this.addOpen.set(false); this.toast.show(`${n} added`); this.name = ''; this.d = emptyDriver(); this.tried.set(false); this.problems.set([]);
        this.tenant.version.update((v) => v + 1); void this.router.navigate(['/drivers', id]);
      },
      error: () => this.saving.set(false),
    });
  }
}

function emptyDriver(): DriverProfileData {
  return { branchId: null, departmentId: null, gender: null, nationality: null };
}
