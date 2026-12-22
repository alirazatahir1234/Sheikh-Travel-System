import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { of, Subject, throwError } from 'rxjs';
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

  describe('generate draft form', () => {
    function generateButton(): HTMLButtonElement {
      return (fixture.nativeElement as HTMLElement).querySelector('.draft-actions button') as HTMLButtonElement;
    }

    function fill(values: { driverId?: number | null; periodStart?: string; periodEnd?: string; adjustments?: number }): void {
      component.draftForm.patchValue(values);
      fixture.detectChanges();
    }

    it('says what is missing while Generate is disabled', () => {
      setup();

      expect(generateButton().disabled).toBeTrue();
      expect(text('#settlement-draft-status')).toEqual([
        'To generate a draft, select a driver, the period start and the period end.'
      ]);

      fill({ driverId: 3, periodStart: '2026-12-01' });
      expect(generateButton().disabled).toBeTrue();
      expect(text('#settlement-draft-status')).toEqual(['To generate a draft, select the period end.']);

      fill({ periodEnd: '2026-12-07' });
      expect(generateButton().disabled).toBeFalse();
      expect(text('#settlement-draft-status')).toEqual(['']);
    });

    it('shows a message under each required field once the user has left it empty', () => {
      setup();
      expect(text('.draft-grid .stb-error')).toEqual([]);

      component.draftForm.markAllAsTouched();
      fixture.detectChanges();

      expect(text('.draft-grid .stb-error')).toEqual([
        'Select a driver.', 'Choose the period start.', 'Choose the period end.'
      ]);
      const driver = (fixture.nativeElement as HTMLElement).querySelector('#settlement-draft-driver') as HTMLElement;
      expect(driver.getAttribute('aria-invalid')).toBe('true');
      expect(driver.getAttribute('aria-describedby')).toBe('settlement-draft-driver-error');
    });

    it('refuses a period that ends before it starts and keeps Generate disabled', () => {
      setup();
      fill({ driverId: 3, periodStart: '2026-12-07', periodEnd: '2026-12-01' });

      expect(text('#settlement-draft-end-error')).toEqual(['Period end cannot be before period start.']);
      expect(generateButton().disabled).toBeTrue();

      component.generate();
      expect(settlements.generateDraft).not.toHaveBeenCalled();
    });

    it('accepts a one-day period and sends a negative adjustment as a deduction', () => {
      setup();
      settlements.generateDraft.and.returnValue(of(41));
      fill({ driverId: 3, periodStart: '2026-12-01', periodEnd: '2026-12-01', adjustments: -250 });

      expect(generateButton().disabled).toBeFalse();
      component.generate();

      expect(settlements.generateDraft).toHaveBeenCalledOnceWith({
        driverId: 3, periodStart: '2026-12-01', periodEnd: '2026-12-01', adjustments: -250
      });
      expect(toast.success).toHaveBeenCalledWith('Draft settlement created');
      expect(router.navigate).toHaveBeenCalledWith(['/settlements', 41]);
    });

    it('sends one request when Generate is clicked twice while the first is in flight', () => {
      setup();
      const pending = new Subject<number>();
      settlements.generateDraft.and.returnValue(pending.asObservable());
      fill({ driverId: 3, periodStart: '2026-12-01', periodEnd: '2026-12-07' });

      component.generate();
      component.generate();
      fixture.detectChanges();

      expect(settlements.generateDraft).toHaveBeenCalledTimes(1);
      expect(generateButton().disabled).toBeTrue();
    });

    it('shows the reason the server gave when the draft is refused', () => {
      setup();
      settlements.generateDraft.and.returnValue(throwError(() => new HttpErrorResponse({
        status: 404, error: { success: false, message: "Driver with key '3' was not found." }
      })));
      fill({ driverId: 3, periodStart: '2026-12-01', periodEnd: '2026-12-07' });

      component.generate();
      fixture.detectChanges();

      expect(toast.error).toHaveBeenCalledWith("Driver with key '3' was not found.");
      expect(component.generating).toBeFalse();
      expect(generateButton().disabled).toBeFalse();
    });

    it('is not offered to a user who cannot manage settlements', () => {
      setup([], false);

      expect((fixture.nativeElement as HTMLElement).querySelector('.draft-grid')).toBeNull();
    });
  });
});
