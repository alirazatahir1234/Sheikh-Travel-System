import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { EMPTY, of, throwError } from 'rxjs';
import { AiAssistantQueryResponse, AiPlatformService } from '../../../core/services/ai-platform.service';
import { AuthService } from '../../../core/services/auth.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { AiDockService } from '../services/ai-dock.service';
import { AiAssistantResultComponent } from '../shared/ai-assistant-result/ai-assistant-result.component';
import { AiDockComponent } from './ai-dock.component';

describe('AiDockComponent (cards, errors, technical tags)', () => {
  let fixture: ComponentFixture<AiDockComponent>;
  let ai: jasmine.SpyObj<AiPlatformService>;
  let toast: jasmine.SpyObj<UiToastService>;

  const answer = (over: Partial<AiAssistantQueryResponse> = {}): AiAssistantQueryResponse => ({
    answer: 'BWY 217 is parked in Pasrur.',
    period: { start: '', end: '' },
    toolUsed: 'mcp:get_live_positions',
    warnings: [],
    usedLlm: true,
    mode: 'mcp+llm',
    sessionId: 's1',
    correlationId: 'abc123',
    cards: [{
      kind: 'vehicle', vehicleId: 2005, plate: 'BWY 217', name: null, status: 'Parked',
      latitude: null, longitude: null, address: 'Pasrur', speedKmh: 0, ignition: false,
      lastUpdateUtc: new Date().toISOString(),
      actions: [{ kind: 'live_map', label: 'Live Map', route: '/gps-tracking/live', queryParams: { vehicleId: '2005' } }]
    }],
    ...over
  });

  function create(isAdmin: boolean): void {
    ai = jasmine.createSpyObj<AiPlatformService>('AiPlatformService', [
      'assistantQuery', 'assistantQueryWithFiles', 'chat', 'reportFailedAnswer', 'recordFeedback',
      'getChatMessages', 'getPendingAction', 'cancelPendingAction'
    ]);
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error']);
    TestBed.configureTestingModule({
      imports: [AiDockComponent],
      providers: [
        provideRouter([]),
        provideNoopAnimations(),
        { provide: AiPlatformService, useValue: ai },
        { provide: UiToastService, useValue: toast },
        { provide: AuthService, useValue: { hasPermission: (p: string) => isAdmin && p === 'Ai.Manage' } },
        { provide: AiDockService, useValue: { answerLanguage: 'en', answerLanguage$: of('en'), questions$: EMPTY, setLanguage: () => {} } }
      ]
    });
    TestBed.overrideComponent(AiDockComponent, {
      remove: { imports: [AiAssistantResultComponent] },
      add: { schemas: [NO_ERRORS_SCHEMA] }
    });
    fixture = TestBed.createComponent(AiDockComponent);
    fixture.detectChanges();
  }

  function ask(question: string): void {
    fixture.componentInstance.draft = question;
    fixture.componentInstance.send();
    fixture.detectChanges();
  }

  it('shows the vehicle card and hides the tool trace from a normal user', () => {
    create(false);
    ai.assistantQuery.and.returnValue(of(answer()));
    ask('BWY 217 kahan hai');

    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('app-ai-vehicle-card')).not.toBeNull();
    expect(el.textContent).toContain('BWY 217');
    expect(el.querySelector('.trace')).toBeNull();
  });

  it('shows the tool trace to an admin (Ai.Manage), without the "mcp:" prefix', () => {
    create(true);
    ai.assistantQuery.and.returnValue(of(answer()));
    ask('BWY 217 kahan hai');

    const trace = fixture.nativeElement.querySelector('.trace') as HTMLElement;
    expect(trace).not.toBeNull();
    expect(trace.textContent).toContain('Checked live positions');
    expect(trace.textContent).not.toContain('mcp');
  });

  it('turns a failed answer into a friendly card; Retry asks again, Report sends the hidden turn id', () => {
    create(false);
    ai.assistantQuery.and.returnValue(of(answer({
      answer: "I couldn't retrieve that data right now.", mode: 'mcp+llm_error', cards: null, correlationId: 'turn-42'
    })));
    ai.reportFailedAnswer.and.returnValue(of({ recorded: true }));
    ask('BWY 217 kahan hai');

    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('.err-card')).not.toBeNull();
    expect(el.textContent).not.toContain('mcp+llm_error');

    const [retryBtn, reportBtn] = Array.from(el.querySelectorAll<HTMLButtonElement>('.err-card button'));
    reportBtn.click();
    expect(ai.reportFailedAnswer).toHaveBeenCalledWith('turn-42');
    expect(toast.success).toHaveBeenCalledWith('Reported, thanks.');

    ai.assistantQuery.and.returnValue(of(answer()));
    retryBtn.click();
    fixture.detectChanges();
    expect(ai.assistantQuery).toHaveBeenCalledTimes(2);
    expect(ai.assistantQuery.calls.mostRecent().args[0]).toBe('BWY 217 kahan hai');
  });

  it('keeps the quick chip buttons between checks, so pages with charts cannot loop (dashboard freeze)', () => {
    create(false);
    const dock = fixture.componentInstance;
    const buttons = () => Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.quick__chip'));
    const before = buttons();
    const chips = dock.quickChips;

    fixture.detectChanges();
    fixture.detectChanges();

    expect(before.length).toBeGreaterThan(0);
    expect(dock.quickChips).toBe(chips);
    expect(buttons()).toEqual(before);
    buttons().forEach((b, i) => expect(b).toBe(before[i]));

    (dock as any).updateLookingAt('/gps-tracking/history?vehicleId=2005');
    expect(dock.quickChips).not.toBe(chips);
    expect(dock.quickChips[0].send).toBeTrue();
  });

  it('a network error also gets Retry', () => {
    create(false);
    ai.assistantQuery.and.returnValue(throwError(() => ({ status: 500 })));
    ask('Alerts today');
    expect(fixture.nativeElement.querySelector('.err-card')).not.toBeNull();
  });
});
