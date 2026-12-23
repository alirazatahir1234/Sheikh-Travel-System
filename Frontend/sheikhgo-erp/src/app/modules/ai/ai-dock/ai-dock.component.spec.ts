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
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error', 'info']);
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

  it('offers guided choices as buttons on the latest answer only; a disabled choice cannot be picked', () => {
    create(false);
    ai.assistantQuery.and.returnValue(of(answer({
      answer: 'Which vehicle should this tracker go on?',
      cards: null,
      choices: [
        { label: 'BWY 217', detail: 'Ali · Motor car', value: 'Use vehicle: BWY 217 (ID 2005)', kind: 'primary', enabled: true },
        { label: 'LEB-8825', detail: 'Already has a tracker', value: 'Use vehicle: LEB-8825 (ID 2)', kind: 'primary', enabled: false },
        { label: 'Skip, assign later', value: 'Skip vehicle and register tracker directly', kind: 'secondary', enabled: true }
      ]
    })));
    ask('BWY 217 kahan hai');

    const el: HTMLElement = fixture.nativeElement;
    const buttons = Array.from(el.querySelectorAll<HTMLButtonElement>('.choice'));
    expect(buttons.length).toBe(3);
    expect(buttons[0].textContent).toContain('BWY 217');
    expect(buttons[1].disabled).toBeTrue();
    expect(buttons[2].classList.contains('choice--secondary')).toBeTrue();

    ai.assistantQuery.calls.reset();
    ai.assistantQuery.and.returnValue(of(answer({ answer: 'Now pick a driver.', cards: null })));
    buttons[0].click();
    fixture.detectChanges();

    expect(ai.assistantQuery.calls.mostRecent().args[0]).toBe('Use vehicle: BWY 217 (ID 2005)');
    // The first answer's options are stale once a newer answer arrives.
    expect(el.querySelectorAll('.choice').length).toBe(0);
  });

  it('a failed answer offers no choices', () => {
    create(false);
    ai.assistantQuery.and.returnValue(of(answer({
      mode: 'mcp+llm_error',
      cards: null,
      choices: [{ label: 'BWY 217', value: 'Use vehicle: BWY 217 (ID 2005)', kind: 'primary', enabled: true }]
    })));
    ask('BWY 217 kahan hai');

    expect(fixture.nativeElement.querySelectorAll('.choice').length).toBe(0);
  });

  it('shows the chatbot mark in the header', () => {
    create(false);
    expect(fixture.nativeElement.querySelector('.dock__head app-sg-ai-robot')).not.toBeNull();
  });

  it('renders a language dropdown and updates token consumption per request beside it', () => {
    create(false);
    const el: HTMLElement = fixture.nativeElement;
    const select = el.querySelector<HTMLSelectElement>('select.lang-select');
    expect(select).not.toBeNull();
    expect(Array.from(select!.options).map(o => o.value)).toEqual(['en', 'ur', 'roman-ur']);

    ai.assistantQuery.and.returnValue(of(answer({
      tokenUsage: { promptTokens: 900, completionTokens: 340, totalTokens: 1240 }
    })));
    ask('BWY 217 kahan hai');

    const pill = el.querySelector<HTMLElement>('.token-pill');
    expect(pill).not.toBeNull();
    expect(pill!.textContent).toContain('1.2k tok/req');
    expect(el.querySelector('.meta__tokens')?.textContent).toContain('1,240 tok');
  });
});
