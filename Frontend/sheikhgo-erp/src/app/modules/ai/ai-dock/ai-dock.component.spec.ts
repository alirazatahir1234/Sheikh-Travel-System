import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { EMPTY, of, throwError } from 'rxjs';
import { AiAssistantQueryResponse, AiPlatformService } from '../../../core/services/ai-platform.service';
import { AuthService } from '../../../core/services/auth.service';
import { GpsTrackingService } from '../../../core/services/gps-tracking.service';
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

  function create(isAdmin: boolean, withFleetStatus = false): void {
    ai = jasmine.createSpyObj<AiPlatformService>('AiPlatformService', [
      'assistantQuery', 'assistantQueryWithFiles', 'chat', 'reportFailedAnswer', 'recordFeedback',
      'getChatMessages', 'getPendingAction', 'cancelPendingAction', 'listChatSessions'
    ]);
    ai.listChatSessions.and.returnValue(of([]));
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error']);
    const providers: unknown[] = [
      provideRouter([]),
      provideNoopAnimations(),
      { provide: AiPlatformService, useValue: ai },
      { provide: UiToastService, useValue: toast },
      { provide: AuthService, useValue: { hasPermission: (p: string) => isAdmin && p === 'Ai.Manage' } },
      { provide: AiDockService, useValue: { answerLanguage: 'en', answerLanguage$: of('en'), questions$: EMPTY, setLanguage: () => {} } }
    ];
    if (withFleetStatus) {
      providers.push({
        provide: GpsTrackingService,
        useValue: {
          getFleetStatusLocal: () => of({
            totalVehicles: 24, online: 18, offline: 6, moving: 9, idle: 4, parked: 5, neverSeen: 0, sos: 0, alertsToday: 2
          })
        }
      });
    }
    TestBed.configureTestingModule({
      imports: [AiDockComponent],
      providers: providers as never[]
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

  it('auto-focuses the composer and scrolls to the bottom when the user starts typing', async () => {
    create(false);
    ai.assistantQuery.and.returnValue(of(answer()));
    ask('First question');
    await fixture.whenStable();

    const host = fixture.nativeElement as HTMLElement;
    const composer = host.querySelector('#sg-ai-ask') as HTMLTextAreaElement;
    const scroller = host.querySelector('.dock__scroll') as HTMLDivElement;

    Object.defineProperty(scroller, 'scrollHeight', { value: 640, configurable: true });
    Object.defineProperty(scroller, 'clientHeight', { value: 200, configurable: true });
    scroller.scrollTop = 0;
    composer.blur();
    expect(document.activeElement).not.toBe(composer);

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'h', bubbles: true, cancelable: true }));
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));

    expect(document.activeElement).toBe(composer);
    expect(scroller.scrollTop).toBe(640);
  });

  it('scrolls to the latest message when typing in the composer without stealing focus from other inputs', async () => {
    create(false);
    ai.assistantQuery.and.returnValue(of(answer()));
    ask('First question');
    await fixture.whenStable();

    const host = fixture.nativeElement as HTMLElement;
    const composer = host.querySelector('#sg-ai-ask') as HTMLTextAreaElement;
    const scroller = host.querySelector('.dock__scroll') as HTMLDivElement;

    Object.defineProperty(scroller, 'scrollHeight', { value: 800, configurable: true });
    Object.defineProperty(scroller, 'clientHeight', { value: 220, configurable: true });
    scroller.scrollTop = 40;
    scroller.dispatchEvent(new Event('scroll'));

    composer.focus();
    composer.value = 'Meri gaari kahan hai';
    composer.dispatchEvent(new Event('input'));
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));

    expect(scroller.scrollTop).toBe(800);

    // Typing inside another input (e.g. search bar) must not jump focus into the AI composer.
    const externalInput = document.createElement('input');
    document.body.appendChild(externalInput);
    try {
      externalInput.focus();
      externalInput.dispatchEvent(new KeyboardEvent('keydown', { key: 'a', bubbles: true, cancelable: true }));
      expect(document.activeElement).toBe(externalInput);
    } finally {
      externalInput.remove();
    }
  });

  it('renders crisp SVG icons in header buttons, shows live fleet overview, and opens chat history', () => {
    create(false, true);
    const host = fixture.nativeElement as HTMLElement;

    const headButtons = Array.from(host.querySelectorAll<HTMLButtonElement>('.dock__head-btn'));
    expect(headButtons.length).toBe(4);
    headButtons.forEach(btn => {
      expect(btn.querySelector('svg')).not.toBeNull();
      expect(btn.getAttribute('aria-label')).toBeTruthy();
    });

    const statValues = Array.from(host.querySelectorAll('.fleet-stat__value')).map(e => e.textContent?.trim());
    expect(statValues).toEqual(['24', '18']);

    // History button toggles recent conversations drawer
    headButtons[0].click();
    fixture.detectChanges();
    expect(host.querySelector('.history-pane')).not.toBeNull();
    expect(ai.listChatSessions).toHaveBeenCalled();
  });
});
