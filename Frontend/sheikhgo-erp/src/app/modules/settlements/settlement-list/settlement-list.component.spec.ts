import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { DriverService } from '../../../core/services/driver.service';
import { SettlementService } from '../../../core/services/settlement.service';
import { Settlement } from '../../../core/models/settlement.model';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { MoneyExactPipe } from '../../../shared/pipes/money.pipes';
import { SettlementListComponent } from './settlement-list.component';

function makeSettlement(overrides: Partial<Settlement> = {}): Settlement {
  return {
    id: 1,
    driverId: 3,
    driverName: 'Test Driver',
    periodStart: '2026-12-01T00:00:00Z',
    periodEnd: '2026-12-07T00:00:00Z',
    grossCollected: 12000,
    fuelDeducted: 2500.5,
    allowanceAmount: 0,
    adjustments: 0,
    payable: 9499.5,
    status: 'Draft',
    createdAt: '2026-12-08T00:00:00Z',
    ...overrides
  };
}

describe('SettlementListComponent', () => {
  let fixture: ComponentFixture<SettlementListComponent>;
  let component: SettlementListComponent;
  let settlements: jasmine.SpyObj<SettlementService>;
  let toast: jasmine.SpyObj<UiToastService>;
  let router: jasmine.SpyObj<Router>;

  function setup(items: Settlement[] = [], canManage = true): void {
    settlements = jasmine.createSpyObj<SettlementService>('SettlementService', ['getAll', 'generateDraft']);
    settlements.getAll.and.returnValue(of({ items, totalCount: items.length, page: 1, pageSize: 20, totalPages: 1 }));
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error']);
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));

    TestBed.configureTestingModule({
      declarations: [SettlementListComponent],
      imports: [ReactiveFormsModule, MatCardModule, MatTableModule, MoneyExactPipe],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: SettlementService, useValue: settlements },
        {
          provide: DriverService,
          useValue: { getAll: () => of({ items: [{ id: 3, fullName: 'Test Driver' }], totalCount: 1, page: 1, pageSize: 200 }) }
        },
        { provide: AuthService, useValue: { hasPermission: () => canManage } },
        { provide: Router, useValue: router },
        { provide: UiToastService, useValue: toast }
      ]
    });
    fixture = TestBed.createComponent(SettlementListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  function text(selector: string): string[] {
    return Array.from((fixture.nativeElement as HTMLElement).querySelectorAll(selector))
      .map(el => (el.textContent ?? '').trim());
  }

  it('shows the row amounts with the currency label and keeps paise', () => {
    setup([makeSettlement()]);

    expect(text('td.mat-column-grossCollected')).toEqual(['Rs. 12,000']);
    expect(text('td.mat-column-fuelDeducted')).toEqual(['Rs. 2,500.50']);
    expect(text('td.mat-column-payable')).toEqual(['Rs. 9,499.50']);
  });
});
