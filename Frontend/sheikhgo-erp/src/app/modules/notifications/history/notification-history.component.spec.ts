import { TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AuthService } from '../../../core/services/auth.service';
import { TenantDatePipe } from '../../../shared/pipes/tenant-date.pipe';
import { NotificationHistoryComponent } from './notification-history.component';
import { toParams } from './notification-history.service';

describe('notification delivery history', () => {
  let http: HttpTestingController;

  function create(canManage = true) {
    TestBed.configureTestingModule({
      declarations: [NotificationHistoryComponent],
      imports: [CommonModule, TenantDatePipe],
      providers: [
        provideHttpClient(), provideHttpClientTesting(),
        { provide: AuthService, useValue: { hasPermission: () => canManage } }
      ],
      schemas: [NO_ERRORS_SCHEMA]
    });
    http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(NotificationHistoryComponent);
    f.detectChanges();
    http.expectOne(r => r.url.endsWith('/history/summary')).flush({
      channels: [{ channel: 'Push', sent: 1, failed: 3, notSent: 2, waiting: 0, successRate: 25 }],
      reasons: [{ code: 'network', label: 'Provider did not answer', failed: 3, notSent: 0 }]
    });
    http.expectOne(r => r.url.endsWith('/history/deliveries')).flush({ items: [], page: 1, pageSize: 50, total: 0 });
    http.expectOne(r => r.url.endsWith('/daily-failure-email')).flush(false);
    f.detectChanges();
    return f;
  }

  const button = (el: HTMLElement, css: string) => el.querySelector<HTMLButtonElement>(css)!;

  it('sends From and To as UTC for the company time zone', () => {
    // The default company zone is Asia/Karachi, five hours ahead.
    expect(toParams({ fromDate: '2026-12-22T05:00' }).get('fromDate')).toBe('2026-12-22T00:00:00.000Z');
    expect(toParams({}).has('fromDate')).toBeFalse();
  });

  it('filters the list from a card or a reason without asking for the summary again', () => {
    const f = create();
    button(f.nativeElement, '.hist-reason').click();
    expect(http.expectOne(r => r.url.endsWith('/history/deliveries')).request.params.get('reason')).toBe('network');
    button(f.nativeElement, '.hist-card').click();
    const params = http.expectOne(r => r.url.endsWith('/history/deliveries')).request.params;
    expect(params.get('channel')).toBe('Push');
    expect(params.get('reason')).toBe('network');
    http.verify();
  });

  it('asks for cards and list over the same window when the period changes', () => {
    const f = create();
    f.componentInstance.setPeriod(30);
    const summary = http.expectOne(r => r.url.endsWith('/history/summary')).request.params.get('fromDate');
    const list = http.expectOne(r => r.url.endsWith('/history/deliveries')).request.params.get('fromDate');
    expect(summary).toBe(list);
    expect(f.componentInstance.periodDays()).toBe(30);
    f.componentInstance.setFilter('toDate', '2026-12-22T05:00');
    expect(f.componentInstance.periodDays()).toBeNull();
  });

  it('lets only a manager switch the daily email, and puts the box back when saving fails', () => {
    const f = create();
    const box = f.nativeElement.querySelector('.hist-email input') as HTMLInputElement;
    expect(box.disabled).toBeFalse();
    box.click();
    http.expectOne(r => r.method === 'PUT').flush('no', { status: 500, statusText: 'x' });
    f.detectChanges();
    expect(box.checked).toBeFalse();
    expect(f.nativeElement.textContent).toContain('could not be saved');
    TestBed.resetTestingModule();
    expect((create(false).nativeElement.querySelector('.hist-email input') as HTMLInputElement).disabled).toBeTrue();
  });
});
