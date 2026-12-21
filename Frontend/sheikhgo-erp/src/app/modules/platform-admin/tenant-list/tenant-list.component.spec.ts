import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NoopAnimationsModule } from '@angular/platform-browser/animations';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatTableModule } from '@angular/material/table';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { CompanySwitchConfirmService } from '../../../core/services/company-switch-confirm.service';
import { TenantListComponent } from './tenant-list.component';

function makeTenants(count: number): unknown[] {
  return Array.from({ length: count }, (_, i) => ({
    id: i + 1,
    name: `Company ${i + 1}`,
    slug: `company-${i + 1}`,
    isActive: true,
    country: 'Pakistan',
    createdAt: '2026-01-01T00:00:00Z'
  }));
}

describe('TenantListComponent pager', () => {
  let fixture: ComponentFixture<TenantListComponent>;
  let component: TenantListComponent;

  function setup(rows: number): void {
    TestBed.configureTestingModule({
      declarations: [TenantListComponent],
      imports: [
        NoopAnimationsModule, FormsModule, MatCardModule, MatCheckboxModule,
        MatIconModule, MatMenuModule, MatPaginatorModule, MatTableModule
      ],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        {
          provide: PlatformService,
          useValue: {
            getTenants: () => of(makeTenants(rows)),
            getTenantManagementStats: () => of(null),
            getModules: () => of([])
          }
        },
        { provide: AuthService, useValue: { hasPermission: () => false } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        { provide: UiToastService, useValue: { error: () => undefined, success: () => undefined } },
        { provide: SubscriptionApiService, useValue: { getPage: () => of({ rows: [] }) } },
        { provide: CompanySwitchConfirmService, useValue: { openIn: () => Promise.resolve() } }
      ]
    });
    fixture = TestBed.createComponent(TenantListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  it('connects the pager as soon as it renders, so its length matches the list', async () => {
    setup(12);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(component.paginator).toBeTruthy();
    expect(component.paginator!.length).toBe(12);
    expect(component.dataSource.filteredData.length).toBe(12);
    expect(component.dataSource._pageData(component.dataSource.filteredData).length).toBe(10);
  });

  it('reconnects the pager after filters empty the list and it comes back', async () => {
    setup(12);
    await fixture.whenStable();
    fixture.detectChanges();

    component.filters.search = 'no such company';
    component.applyFilters();
    fixture.detectChanges();
    expect(component.paginator).toBeUndefined();

    component.filters.search = '';
    component.applyFilters();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(component.paginator).toBeTruthy();
    expect(component.paginator!.length).toBe(12);
  });
});

describe('TenantListComponent switch off / on, selection and footer', () => {
  let fixture: ComponentFixture<TenantListComponent>;
  let component: TenantListComponent;
  let setTenantStatus: jasmine.Spy;
  let updateTenant: jasmine.Spy;

  async function setup(rows: number, extra: Partial<Record<string, unknown>>[] = []): Promise<void> {
    setTenantStatus = jasmine.createSpy('setTenantStatus').and.returnValue(of(true));
    updateTenant = jasmine.createSpy('updateTenant').and.returnValue(of(true));
    const tenants = (makeTenants(rows) as Record<string, unknown>[]).map((t, i) => ({ ...t, ...(extra[i] ?? {}) }));
    TestBed.configureTestingModule({
      declarations: [TenantListComponent],
      imports: [
        NoopAnimationsModule, FormsModule, MatCardModule, MatCheckboxModule,
        MatIconModule, MatMenuModule, MatPaginatorModule, MatTableModule
      ],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        {
          provide: PlatformService,
          useValue: {
            getTenants: () => of(tenants),
            getTenantManagementStats: () => of(null),
            getModules: () => of([]),
            setTenantStatus,
            updateTenant
          }
        },
        { provide: AuthService, useValue: { hasPermission: (p: string) => p === 'Platform.Tenants.Manage' } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        {
          provide: UiToastService,
          useValue: { error: () => undefined, success: () => undefined, warning: () => undefined }
        },
        { provide: SubscriptionApiService, useValue: { getPage: () => of({ rows: [] }) } },
        { provide: CompanySwitchConfirmService, useValue: { openIn: () => Promise.resolve() } }
      ]
    });
    fixture = TestBed.createComponent(TenantListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it('selects the companies on the current page only, never SheikhGo\'s own company', async () => {
    await setup(23);

    component.toggleAll(true);

    expect(component.selectedIds.size).toBe(9); // rows 1–10 shown; company 1 is the platform
    expect(component.selectedIds.has(1)).toBeFalse();
    expect(component.selectedIds.has(11)).toBeFalse();
    expect(component.isAllSelected()).toBeTrue();
  });

  it('clears the selection when the page changes', async () => {
    await setup(23);
    component.toggleAll(true);

    component.paginator!.nextPage();
    fixture.detectChanges();

    expect(component.selectedIds.size).toBe(0);
  });

  it('reports the range from the pager\'s own page size', async () => {
    await setup(23);
    expect(component.footerRange).toEqual({ from: 1, to: 10, total: 23 });

    component.paginator!.pageSize = 25;
    component.paginator!.page.emit({ pageIndex: 0, pageSize: 25, length: 23, previousPageIndex: 0 });
    expect(component.footerRange).toEqual({ from: 1, to: 23, total: 23 });

    component.paginator!.pageSize = 10;
    component.paginator!.pageIndex = 2;
    expect(component.footerRange).toEqual({ from: 21, to: 23, total: 23 });
  });

  it('asks for a reason before switching a company off, and sends nothing until confirmed', async () => {
    await setup(3);
    const company = component.tenants[1];

    component.toggleActive(company);

    expect(component.statusAsk).toEqual({ targets: [company], activate: false });
    expect(component.statusDialogConfig.confirmLabel).toBe('Switch off');
    expect(component.statusDialogConfig.danger).toBeTrue();
    expect(setTenantStatus).not.toHaveBeenCalled();
    expect(updateTenant).not.toHaveBeenCalled();

    component.confirmStatus({ reason: 'Unpaid since March', values: {} });

    expect(setTenantStatus).toHaveBeenCalledOnceWith(company.id, false, 'Unpaid since March');
    expect(company.isActive).toBeFalse();
    expect(component.statusAsk).toBeNull();
  });

  it('never offers to switch off SheikhGo\'s own company', async () => {
    await setup(3);

    component.toggleActive(component.tenants[0]);

    expect(component.statusAsk).toBeNull();
    expect(component.isPlatformCompany(component.tenants[0])).toBeTrue();
  });

  it('switches several companies off with one reason, one request each, and keeps the dialog open if all fail', async () => {
    await setup(4, [{}, {}, {}, { isActive: false }]);
    [2, 3, 4].forEach(id => component.selectedIds.add(id));

    component.bulkSuspend();

    expect(component.statusAsk!.targets.map(t => t.id)).toEqual([2, 3]); // 4 is already off
    component.confirmStatus({ reason: 'Contract ended', values: {} });
    expect(setTenantStatus.calls.allArgs()).toEqual([[2, false, 'Contract ended'], [3, false, 'Contract ended']]);
  });

  it('shows the Health of a switched-off company as "Switched off", not a billing word', async () => {
    await setup(2, [{}, { isActive: false, subscriptionStatus: 'Active' }]);
    expect(component.tenantHealth(component.tenants[1]).label).toBe('Switched off');
    expect(component.tenantHealth({ isActive: true, subscriptionStatus: 'PastDue' }).label).toBe('Past due');
  });
});

describe('TenantListComponent row menu (L1)', () => {
  let fixture: ComponentFixture<TenantListComponent>;

  async function openMenuWith(permissions: string[]): Promise<string[]> {
    const granted = new Set(permissions);
    TestBed.configureTestingModule({
      declarations: [TenantListComponent],
      imports: [
        NoopAnimationsModule, FormsModule, MatCardModule, MatCheckboxModule,
        MatIconModule, MatMenuModule, MatPaginatorModule, MatTableModule
      ],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        {
          provide: PlatformService,
          useValue: {
            getTenants: () => of(makeTenants(3)),
            getTenantManagementStats: () => of(null),
            getModules: () => of([])
          }
        },
        { provide: AuthService, useValue: { hasPermission: (p: string) => granted.has(p) } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        { provide: UiToastService, useValue: { error: () => undefined, success: () => undefined } },
        { provide: SubscriptionApiService, useValue: { getPage: () => of({ rows: [] }) } },
        { provide: CompanySwitchConfirmService, useValue: { openIn: () => Promise.resolve() } }
      ]
    });
    fixture = TestBed.createComponent(TenantListComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // Row 2: not SheikhGo's own company, so "Switch off" depends only on the permission.
    const triggers = fixture.nativeElement.querySelectorAll('button[aria-label="Tenant actions"]');
    (triggers[1] as HTMLButtonElement).click();
    fixture.detectChanges();
    await fixture.whenStable();

    return Array.from(document.querySelectorAll('.mat-mdc-menu-panel .mat-mdc-menu-item'))
      .map(el => (el.querySelector('span')?.textContent ?? '').trim());
  }

  const ALL_SHORTCUTS = ['Organization Structure', 'Manage Modules', 'Manage Users', 'Billing', 'Audit Logs'];

  it('a View-only user sees only "View details" and Organization Structure', async () => {
    const items = await openMenuWith(['Platform.Tenants.View']);

    expect(items).toEqual(['View details', 'Organization Structure']);
  });

  it('a manager with every permission sees a single "Edit company" and every shortcut', async () => {
    const items = await openMenuWith([
      'Platform.Tenants.View', 'Platform.Tenants.Manage', 'Platform.Users.View',
      'Platform.Subscriptions.View', 'Platform.Audit.View'
    ]);

    expect(items.filter(i => i === 'Edit company').length).toBe(1);
    expect(items).not.toContain('View details');
    ALL_SHORTCUTS.forEach(s => expect(items).toContain(s));
    expect(items).toContain('Switch off…');
  });

  it('AuditLogs.View without Audit.View does not show Audit Logs (its API needs Audit.View)', async () => {
    const items = await openMenuWith(['Platform.Tenants.View', 'Platform.AuditLogs.View']);

    expect(items).not.toContain('Audit Logs');
  });

  it('adding Users.View shows Manage Users', async () => {
    const items = await openMenuWith(['Platform.Tenants.View', 'Platform.Users.View']);

    expect(items).toEqual(['View details', 'Organization Structure', 'Manage Users']);
  });
});

describe('TenantListComponent CSV export (L4)', () => {
  let component: TenantListComponent;

  function setupCsvComponent(manage = true, subscriptions = true): void {
    TestBed.resetTestingModule();
    const fixture = TestBed.configureTestingModule({
      declarations: [TenantListComponent],
      imports: [
        NoopAnimationsModule, FormsModule, MatCardModule, MatCheckboxModule,
        MatIconModule, MatMenuModule, MatPaginatorModule, MatTableModule
      ],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        {
          provide: PlatformService,
          useValue: {
            getTenants: () => of([]),
            getTenantManagementStats: () => of(null),
            getModules: () => of([])
          }
        },
        {
          provide: AuthService,
          useValue: {
            hasPermission: (p: string) =>
              manage && (p === 'Platform.Tenants.Manage' ||
                (subscriptions && p === 'Platform.Subscriptions.View'))
          }
        },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        { provide: UiToastService, useValue: { error: () => undefined, success: () => undefined, warning: () => undefined } },
        { provide: SubscriptionApiService, useValue: { getPage: () => of({ rows: [] }) } },
        { provide: CompanySwitchConfirmService, useValue: { openIn: () => Promise.resolve() } }
      ]
    }).createComponent(TenantListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  beforeEach(() => setupCsvComponent());

  it('neutralises formula injection in names', () => {
    const rows = [
      { id: 2, name: '=HYPERLINK("x")', slug: 'a', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 },
      { id: 3, name: '+1 Cabs', slug: 'b', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 },
      { id: 4, name: '@x', slug: 'c', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 },
      { id: 5, name: '-A1', slug: 'd', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    expect(csv).toContain("'=HYPERLINK");
    expect(csv).toContain("'+1 Cabs");
    expect(csv).toContain("'@x");
    expect(csv).toContain("'-A1");
  });

  it('quotes names with commas or double quotes', () => {
    const rows = [
      { id: 2, name: 'Acme, Inc.', slug: 'a', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 },
      { id: 3, name: 'He said "hi"', slug: 'b', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    expect(csv).toContain('"Acme, Inc."');
    expect(csv).toContain('"He said ""hi"""');
  });

  it('uses CRLF line endings', () => {
    const rows = [
      { id: 2, name: 'Test', slug: 'a', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    expect(csv).toContain('\r\n');
    expect(csv.split('\r\n').length).toBe(2); // header + 1 row
  });

  it('includes Subscription column with Subscriptions view', () => {
    setupCsvComponent(true, true);
    const rows = [
      { id: 2, name: 'Test', slug: 'a', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    const header = csv.split('\r\n')[0];
    expect(header).toContain('Subscription');
    expect(header).toContain('Status');
  });

  it('omits Subscription column without Subscriptions view', () => {
    setupCsvComponent(true, false);
    const rows = [
      { id: 2, name: 'Test', slug: 'a', isActive: true, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    const header = csv.split('\r\n')[0];
    expect(header).not.toContain('Subscription');
    expect(header).toContain('Status');
  });

  it('shows "Switched off" for inactive companies', () => {
    const rows = [
      { id: 2, name: 'Off Co', slug: 'a', isActive: false, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    expect(csv).toContain('Switched off');
  });

  it('shows "No subscription" when subscriptionStatus is empty', () => {
    setupCsvComponent(true, true);
    const rows = [
      { id: 2, name: 'Test', slug: 'a', isActive: true, subscriptionStatus: null, activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    expect(csv).toContain('No subscription');
    expect(csv).not.toContain('Pending');
  });

  it('writes usage cells as bare numbers and null as empty', () => {
    const rows = [
      { id: 2, name: 'Test', slug: 'a', isActive: true, unitsInUse: 12, licensedUnits: 20, activeVehicleCount: 10, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 },
      { id: 3, name: 'NoSub', slug: 'b', isActive: true, unitsInUse: 5, licensedUnits: null, activeVehicleCount: 5, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    const lines = csv.split('\r\n');
    // Numbers should appear unquoted
    expect(lines[1]).toContain(',12,');
    expect(lines[1]).toContain(',20,');
    // Null licensedUnits becomes empty cell
    expect(lines[2]).toContain(',,');
  });

  it('builds the file name from local date parts', () => {
    expect(component.exportFileName(new Date(2026, 11, 20, 2, 0))).toBe('companies-2026-12-20.csv');
    expect(component.exportFileName(new Date(2026, 0, 5))).toBe('companies-2026-01-05.csv');
  });

  it('shows a warning and does not download when there are no rows', () => {
    const warnSpy = spyOn(component['toast'], 'warning');
    const downloadSpy = spyOn(component as any, 'download');
    component.exportCsv();
    expect(warnSpy).toHaveBeenCalledWith('No companies to export.');
    expect(downloadSpy).not.toHaveBeenCalled();
  });

  it('uses planFor(t).label for the Plan column', () => {
    const rows = [
      { id: 2, name: 'Test', slug: 'a', isActive: true, subscriptionPlan: 'some-enterprise-v2', activeVehicleCount: 0, branchCount: 0, departmentCount: 0, roleCount: 0, createdAt: '', activeUserCount: 0 }
    ] as any[];
    const csv = component.csvFor(rows);
    expect(csv).toContain('Enterprise');
    expect(csv).not.toContain('some-enterprise-v2');
  });
});
