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
        { provide: SubscriptionApiService, useValue: { getPage: () => of({ rows: [] }) } }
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
