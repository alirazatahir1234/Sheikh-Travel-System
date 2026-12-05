import {
  AfterViewChecked,
  AfterViewInit,
  ChangeDetectorRef,
  Component,
  DestroyRef,
  ElementRef,
  EventEmitter,
  HostListener,
  Input,
  NgZone,
  OnChanges,
  OnDestroy,
  OnInit,
  Output,
  SimpleChanges,
  ViewChild,
  inject
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { NavigationEnd, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable, Subscription, TimeoutError } from 'rxjs';
import { filter, timeout } from 'rxjs/operators';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import {
  AiAnswerCard,
  AiAnswerLanguage,
  AiAssistantQueryResponse,
  AiChatSession,
  AiChatTurnResponse,
  AiPendingAction,
  AiPlatformService,
  AiTurnOptions
} from '../../../core/services/ai-platform.service';
import { GpsFleetStatusLocal } from '../../../core/models/gps-tracking.model';
import { GpsTrackingService } from '../../../core/services/gps-tracking.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { AuthService } from '../../../core/services/auth.service';
import { AiVehicleCardComponent } from '../shared/ai-vehicle-card/ai-vehicle-card.component';
import { AiAssistantResultComponent } from '../shared/ai-assistant-result/ai-assistant-result.component';
import { polishAssistantEmojis } from '../shared/ai-assistant-ui.constants';
import { extractFollowUps } from '../shared/assistant-answer.util';
import {
  isCargoContext,
  isFailedMode,
  isFallbackFailureAnswer,
  looksLikeActionRequest,
  pageContextFromUrl,
  pageVehicleIdFromUrl,
  quickChips,
  QuickChip,
  traceLabel
} from '../shared/ai-dock.util';

/** Give up on an answer after this long; the server stops its own turn at 90 s. */
export const AI_DOCK_REQUEST_TIMEOUT_MS = 120_000;
import { AiDockService } from '../services/ai-dock.service';

/** One message in the dock. */
export interface AiDockBubble {
  role: 'user' | 'assistant';
  content: string;
  at: Date;
  language: AiAnswerLanguage;
  toolUsed?: string | null;
  data?: unknown;
  warnings?: string[];
  mode?: string;
  trace?: string | null;
  followUps?: string[];
  rated?: 'up' | 'down';
  /** Result of an approved plan ("Done in 2.4 s"). */
  outcome?: 'done' | 'failed' | 'cancelled';
  attachments?: string[];
  /** Vehicle cards (plate, status, mini map, Live Map / Playback / Alerts). */
  cards?: AiAnswerCard[];
  /** Turn id for "Report"; never shown. */
  correlationId?: string | null;
  /** The question a failed answer was for, so Retry can ask it again. */
  question?: string;
  reported?: boolean;
}

export interface AiStarterPrompt {
  text: string;
  icon: 'truck' | 'offline' | 'gauge' | 'bell' | 'fuel' | 'wrench' | 'route' | 'user';
}

function resolveOptionalGps(): GpsTrackingService | null {
  try {
    return inject(GpsTrackingService, { optional: true });
  } catch {
    return null;
  }
}

/** Permission that shows the technical trace ("Checked live positions · 1.2 s") and the answer mode. */
export const AI_TECHNICAL_DETAILS_PERMISSION = 'Ai.Manage';

const ATTACH_ACCEPT = '.txt,.md,.csv,.json,.log,.tsv,.png,.jpg,.jpeg,.webp,.gif,.pdf';
const ATTACH_MAX_FILES = 3;
const ATTACH_MAX_BYTES = 2 * 1024 * 1024;

/** Minimal typing for the browser Speech Recognition API (Chrome / Edge / Safari). */
interface SpeechRecognitionLike {
  lang: string;
  interimResults: boolean;
  continuous: boolean;
  onresult: ((e: { results: ArrayLike<ArrayLike<{ transcript: string }>> }) => void) | null;
  onend: (() => void) | null;
  onerror: (() => void) | null;
  start(): void;
  stop(): void;
}

/**
 * Docked SheikhGo AI (design canvas screens 1 and 3): ask anything about the page you are on,
 * answer in English or Urdu, and approve any change before it runs.
 */
@Component({
  selector: 'app-ai-dock',
  standalone: true,
  imports: [CommonModule, FormsModule, MatIconModule, MatTooltipModule, AiAssistantResultComponent, AiVehicleCardComponent],
  templateUrl: './ai-dock.component.html',
  styleUrls: ['./ai-dock.component.scss']
})
export class AiDockComponent implements OnInit, OnChanges, AfterViewInit, AfterViewChecked, OnDestroy {
  private readonly ai = inject(AiPlatformService);
  private readonly toast = inject(UiToastService);
  private readonly dock = inject(AiDockService);
  private readonly router = inject(Router);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);
  private readonly ngZone = inject(NgZone);
  private readonly hostEl = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly gps = resolveOptionalGps();

  /** Admins (Ai.Manage) see which tools ran and the answer mode; everyone else sees the answer only. */
  readonly showTechnical = this.auth.hasPermission(AI_TECHNICAL_DETAILS_PERMISSION);

  /** `dock` = side panel over the ERP; `embedded` = inside the full AI workspace. */
  @Input() variant: 'dock' | 'embedded' = 'dock';
  /** Open an existing conversation (workspace sidebar). `null` = new chat. */
  @Input() sessionId: string | null = null;

  @Output() closeDock = new EventEmitter<void>();
  @Output() expand = new EventEmitter<void>();
  /** A new conversation was created or the active one changed. */
  @Output() sessionChange = new EventEmitter<string | null>();
  /** Latest assistant answer (workspace report pane). */
  @Output() answer = new EventEmitter<AiDockBubble>();

  @ViewChild('scroller') scroller?: ElementRef<HTMLDivElement>;
  @ViewChild('scrollContent') scrollContent?: ElementRef<HTMLDivElement>;
  @ViewChild('scrollAnchor') scrollAnchor?: ElementRef<HTMLDivElement>;
  @ViewChild('composer') composer?: ElementRef<HTMLTextAreaElement>;
  @ViewChild('fileInput') fileInput?: ElementRef<HTMLInputElement>;

  /** Keep pinned to latest message unless the user scrolls up to read history. */
  private stickToBottom = true;
  private resizeObserver?: ResizeObserver;
  private observedContent: HTMLElement | null = null;
  private observedScroller: HTMLElement | null = null;
  private initFocusTimer?: ReturnType<typeof setTimeout>;

  readonly attachAccept = ATTACH_ACCEPT;
  readonly greeting = this.computeGreeting();
  messages: AiDockBubble[] = [];
  draft = '';
  sending = false;
  approving = false;
  pendingAction: AiPendingAction | null = null;
  pendingFiles: File[] = [];
  lookingAt = 'Dashboard';
  language: AiAnswerLanguage = 'en';
  accessDenied: string | null = null;
  listening = false;
  langMenuOpen = false;
  historyOpen = false;
  historyLoading = false;
  historyError = false;
  recentSessions: AiChatSession[] = [];
  fleetOverview: GpsFleetStatusLocal | null = null;
  fleetOverviewLoading = false;
  readonly speechSupported = typeof window !== 'undefined'
    && !!((window as unknown as Record<string, unknown>)['SpeechRecognition']
      || (window as unknown as Record<string, unknown>)['webkitSpeechRecognition']);
  private recognition: SpeechRecognitionLike | null = null;
  /** Page the user was on when the dock opened (the workspace itself is not a useful context). */
  private lastErpPage = 'Dashboard';
  /** Vehicle selected on that page (`?vehicleId=`), so "gaari kahan hai" means that vehicle. */
  private lastErpVehicleId: number | null = null;
  /** The answer being waited for — Stop / New chat cancel it (the browser aborts the request). */
  private inFlight: Subscription | null = null;
  /** Session this dock is currently showing (survives the parent echoing the input back). */
  private ownSessionId: string | null = null;
  /** The question being answered, for Retry on a failed answer. */
  private lastQuestion = '';

  ngOnInit(): void {
    this.language = this.dock.answerLanguage;
    this.updateLookingAt(this.router.url);
    this.router.events
      .pipe(filter((e): e is NavigationEnd => e instanceof NavigationEnd), takeUntilDestroyed(this.destroyRef))
      .subscribe(e => this.updateLookingAt(e.urlAfterRedirects));
    this.dock.answerLanguage$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(l => (this.language = l));
    this.dock.questions$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(q => {
      this.draft = q;
      this.send();
    });
    if (this.sessionId) this.loadSession(this.sessionId);
    this.loadFleetOverview();
  }

  ngAfterViewInit(): void {
    this.ensureResizeObserver();
    this.focusComposer({ scrollToLatest: true, ensureVisible: true });
    if (this.variant === 'dock') {
      this.ngZone.runOutsideAngular(() => {
        this.initFocusTimer = setTimeout(() => {
          const active = typeof document !== 'undefined' ? document.activeElement : null;
          if (!active || active === document.body) {
            this.focusComposer({ scrollToLatest: true, ensureVisible: true });
          }
        }, 220);
      });
    }
  }

  ngAfterViewChecked(): void {
    this.ensureResizeObserver();
  }

  ngOnDestroy(): void {
    if (this.initFocusTimer) {
      clearTimeout(this.initFocusTimer);
      this.initFocusTimer = undefined;
    }
    this.resizeObserver?.disconnect();
    this.resizeObserver = undefined;
    this.observedContent = null;
    this.observedScroller = null;
  }

  ngOnChanges(changes: SimpleChanges): void {
    const c = changes['sessionId'];
    if (c && !c.firstChange) {
      // The parent is echoing back a session this dock just created — keep the live thread.
      if (this.sessionId === this.ownSessionId) return;
      if (this.sessionId) this.loadSession(this.sessionId);
      else {
        this.reset();
        this.focusComposer({ scrollToLatest: true, ensureVisible: true });
      }
    }
  }

  /**
   * Auto-focus the message composer and scroll to the latest message whenever the user starts
   * typing while viewing SheikhGo AI (without stealing keys from search inputs or open dialogs).
   */
  @HostListener('document:keydown', ['$event'])
  onDocumentKeydown(event: KeyboardEvent): void {
    if (this.accessDenied || this.approving) return;
    if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey || event.isComposing) return;
    if (!event.key || event.key.length !== 1) return;
    if (this.hostEl.nativeElement.closest?.('[hidden], .mat-mdc-tab-body:not(.mat-mdc-tab-body-active)')) return;

    const composerEl = this.composer?.nativeElement;
    if (!composerEl || composerEl.disabled) return;

    const active = (typeof document !== 'undefined' ? document.activeElement : null) as HTMLElement | null;
    if (active === composerEl) return;
    if (active) {
      const tag = active.tagName;
      if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || active.isContentEditable) {
        return;
      }
      if (event.key === ' ' && active.matches?.('button, a, [role="button"], [tabindex]')) {
        return;
      }
    }
    if (
      typeof document !== 'undefined'
      && document.querySelector('.cdk-overlay-pane [role="dialog"], .cdk-overlay-pane [role="menu"], .cdk-overlay-pane [role="listbox"]')
    ) {
      return;
    }

    composerEl.focus({ preventScroll: true });
    const end = composerEl.value.length;
    composerEl.setSelectionRange(end, end);
    this.stickToBottom = true;
    this.ensureComposerVisible();
    this.scrollToBottom();
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (!this.langMenuOpen) return;
    const target = event.target as HTMLElement | null;
    if (!target?.closest('.lang-picker')) {
      this.langMenuOpen = false;
    }
  }

  onScrollerScroll(): void {
    const el = this.scroller?.nativeElement;
    if (!el) return;
    const distanceFromBottom = el.scrollHeight - el.scrollTop - el.clientHeight;
    this.stickToBottom = distanceFromBottom < 96;
  }

  onComposerFocus(): void {
    this.langMenuOpen = false;
    this.stickToBottom = true;
    this.ensureComposerVisible();
    this.scrollToBottom();
  }

  onComposerInput(): void {
    this.syncComposerHeight();
    this.stickToBottom = true;
    this.ensureComposerVisible();
    this.scrollToBottom();
  }

  get starterPrompts(): AiStarterPrompt[] {
    if (!this.promptsCache || this.promptsCache.page !== this.lastErpPage) {
      const items = this.computeStarterPrompts(this.lastErpPage);
      this.promptsCache = { page: this.lastErpPage, items, texts: items.map(i => i.text) };
    }
    return this.promptsCache.items;
  }

  get suggestions(): string[] {
    void this.starterPrompts;
    return this.promptsCache!.texts;
  }
  private promptsCache: { page: string; items: AiStarterPrompt[]; texts: string[] } | null = null;

  private computeStarterPrompts(rawPage: string): AiStarterPrompt[] {
    const page = rawPage.toLowerCase();
    if (page.includes('cargo')) {
      return [
        { text: 'How many active importers are in Cargo & Customs?', icon: 'user' },
        { text: 'Show pending cargo shipments and clearance status', icon: 'truck' },
        { text: 'Are there any active demurrage or port delay alerts?', icon: 'bell' },
        { text: 'Show open or overdue cargo follow-up tasks', icon: 'route' }
      ];
    }
    if (page.includes('vehicle') || page.includes('map') || page.includes('gps') || page.includes('fleet') || page.includes('geofence')) {
      return [
        { text: 'Which vehicles haven’t moved today?', icon: 'truck' },
        { text: 'Which vehicles are offline right now?', icon: 'offline' },
        { text: 'Show vehicle utilization summary', icon: 'gauge' },
        { text: 'Show recent fleet alerts', icon: 'bell' }
      ];
    }
    if (page.includes('driver')) {
      return [
        { text: 'Who is the best performing driver this week?', icon: 'user' },
        { text: 'Which drivers have licences expiring soon?', icon: 'bell' },
        { text: 'Which drivers are currently unassigned?', icon: 'truck' },
        { text: 'Show driver safety alerts today', icon: 'gauge' }
      ];
    }
    if (page.includes('fuel')) {
      return [
        { text: 'Compare fuel cost per km this month', icon: 'fuel' },
        { text: 'Any unusual fuel entries this week?', icon: 'bell' },
        { text: 'Which vehicle used the most fuel?', icon: 'truck' },
        { text: 'Show fleet fuel efficiency overview', icon: 'gauge' }
      ];
    }
    if (page.includes('maintenance') || page.includes('service')) {
      return [
        { text: 'Which vehicles need maintenance?', icon: 'wrench' },
        { text: 'Show open work orders', icon: 'truck' },
        { text: 'What service is due in the next 7 days?', icon: 'bell' },
        { text: 'Compare maintenance spend this month', icon: 'gauge' }
      ];
    }
    if (page.includes('trip') || page.includes('booking')) {
      return [
        { text: "Show today's trips", icon: 'route' },
        { text: 'Show pending bookings', icon: 'bell' },
        { text: 'Which trips are running late?', icon: 'truck' },
        { text: 'Show vehicle utilization today', icon: 'gauge' }
      ];
    }
    return [
      { text: 'How healthy is my fleet today?', icon: 'gauge' },
      { text: 'Which vehicles are offline right now?', icon: 'offline' },
      { text: 'Which vehicles need maintenance?', icon: 'wrench' },
      { text: 'Compare fuel costs this month', icon: 'fuel' }
    ];
  }

  get isCargoPage(): boolean {
    return isCargoContext(this.lastErpPage);
  }

  get footerDisclaimer(): string {
    return this.isCargoPage
      ? 'AI responses are based on authorized cargo & customs data.'
      : 'AI responses are based on authorized fleet data.';
  }

  /** One-tap questions above the input; on Cargo pages shows Cargo chips, otherwise Fleet/GPS chips. */
  get quickChips(): QuickChip[] {
    // Same array until the page vehicle or page context changes: a new array on every change detection makes *ngFor
    // rebuild the buttons, and on pages with Chart.js (whose DOM observer runs in the Angular zone)
    // that rebuild triggers the next change detection — the tab froze on the dashboard.
    if (!this.chipsCache || this.chipsCache.vehicleId !== this.lastErpVehicleId || this.chipsCache.page !== this.lastErpPage) {
      this.chipsCache = {
        vehicleId: this.lastErpVehicleId,
        page: this.lastErpPage,
        chips: quickChips(this.lastErpVehicleId, this.lastErpPage)
      };
    }
    return this.chipsCache.chips;
  }
  private chipsCache: { vehicleId: number | null; page: string; chips: QuickChip[] } | null = null;

  useQuickChip(chip: QuickChip): void {
    if (chip.send) {
      this.useSuggestion(chip.text);
      return;
    }
    this.draft = chip.text;
    this.focusComposer({ scrollToLatest: true, ensureVisible: true, syncHeight: true });
  }

  /** Ask a failed question again. */
  retry(m: AiDockBubble): void {
    if (!m.question || this.sending) return;
    this.draft = m.question;
    this.send();
  }

  /** Report a failed answer: admins find it by its hidden turn id. */
  report(m: AiDockBubble): void {
    if (m.reported) return;
    m.reported = true;
    this.ai.reportFailedAnswer(m.correlationId).subscribe({
      next: () => this.toast.success('Reported, thanks.'),
      error: () => {
        m.reported = false;
        this.toast.error('Could not send the report. Please try again.');
      }
    });
  }

  get composerPlaceholder(): string {
    return this.language === 'en'
      ? 'Ask SheikhGo AI anything…'
      : 'SheikhGo AI se kuch bhi poochein…';
  }

  get languageCodeLabel(): string {
    if (this.language === 'ur') return 'اردو';
    if (this.language === 'roman-ur') return 'Roman';
    return 'EN';
  }

  toggleLangMenu(event: Event): void {
    event.stopPropagation();
    this.langMenuOpen = !this.langMenuOpen;
  }

  setLanguage(lang: AiAnswerLanguage): void {
    this.langMenuOpen = false;
    this.dock.setLanguage(lang);
    this.focusComposer({ scrollToLatest: false, ensureVisible: true });
  }

  toggleHistory(): void {
    this.langMenuOpen = false;
    this.historyOpen = !this.historyOpen;
    if (this.historyOpen) this.loadRecentSessions();
  }

  openHistorySession(session: AiChatSession): void {
    this.historyOpen = false;
    this.loadSession(session.id);
    this.sessionChange.emit(session.id);
  }

  sessionStamp(session: AiChatSession): string {
    const raw = session.updatedAt || session.createdAt;
    if (!raw) return '';
    const d = new Date(raw);
    if (Number.isNaN(d.getTime())) return '';
    const today = new Date();
    if (d.toDateString() === today.toDateString()) {
      return d.toLocaleTimeString(undefined, { hour: 'numeric', minute: '2-digit' });
    }
    return d.toLocaleDateString(undefined, { month: 'short', day: 'numeric' });
  }

  newChat(): void {
    this.historyOpen = false;
    this.langMenuOpen = false;
    this.reset();
    this.sessionChange.emit(null);
    this.focusComposer({ scrollToLatest: true, ensureVisible: true });
  }

  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
      event.preventDefault();
      this.send();
    }
  }

  useSuggestion(text: string): void {
    this.historyOpen = false;
    this.draft = text;
    this.send();
  }

  send(): void {
    const text = this.draft.trim();
    const files = [...this.pendingFiles];
    if ((!text && !files.length) || this.sending || this.approving || this.accessDenied) return;

    this.historyOpen = false;
    this.langMenuOpen = false;

    const question = text || `Analyze the attached file${files.length > 1 ? 's' : ''}`;
    this.messages.push({
      role: 'user',
      content: question,
      at: new Date(),
      language: this.language,
      attachments: files.map(f => f.name)
    });
    this.draft = '';
    // ngModel can miss text that arrives just before Enter (paste, voice, fast typing) and then
    // sees '' → '' as "no change", leaving the old question in the box. Clear the element too.
    if (this.composer) {
      this.composer.nativeElement.value = '';
      this.composer.nativeElement.style.height = '';
    }
    this.pendingFiles = [];
    this.sending = true;
    this.lastQuestion = question;
    this.scrollToBottom();
    this.focusComposer({ scrollToLatest: true, ensureVisible: true });

    const opts: AiTurnOptions = {
      language: this.language,
      pageContext: this.lastErpPage,
      pageVehicleId: this.lastErpVehicleId
    };
    const started = performance.now();

    if (!files.length && looksLikeActionRequest(question)) {
      this.inFlight = this.withTimeout(this.ai.chat(question, this.sessionId, false, opts)).subscribe({
        next: res => this.onChatReply(res, performance.now() - started),
        error: err => this.onError(err)
      });
      return;
    }

    const req$ = files.length
      ? this.ai.assistantQueryWithFiles(question, files, this.sessionId, opts)
      : this.ai.assistantQuery(question, this.sessionId, opts);
    this.inFlight = this.withTimeout(req$).subscribe({
      next: res => this.onAssistantReply(res, performance.now() - started),
      error: err => this.onError(err)
    });
  }

  /** Stop waiting for the current answer. The request is aborted, so the server stops too. */
  stopAnswer(): void {
    if (!this.sending) return;
    this.cancelInFlight();
    this.messages.push({
      role: 'assistant',
      content: 'Stopped. Ask again whenever you’re ready.',
      at: new Date(),
      language: 'en',
      outcome: 'cancelled'
    });
    this.scrollToBottom();
    this.cdr.markForCheck();
    queueMicrotask(() => this.composer?.nativeElement.focus());
  }

  private withTimeout<T>(req$: Observable<T>): Observable<T> {
    return req$.pipe(timeout(AI_DOCK_REQUEST_TIMEOUT_MS));
  }

  private cancelInFlight(): void {
    this.inFlight?.unsubscribe();
    this.inFlight = null;
    this.sending = false;
  }

  approve(): void {
    if (!this.sessionId || !this.pendingAction || this.approving) return;
    this.approving = true;
    const started = performance.now();
    this.ai.chat('CONFIRM', this.sessionId, true, { language: this.language, pageContext: this.lastErpPage }).subscribe({
      next: res => {
        this.approving = false;
        this.pendingAction = null;
        const ok = res.mode === 'confirm_executed';
        this.pushAssistant({
          content: res.answer,
          toolsUsed: res.toolsUsed,
          elapsedMs: performance.now() - started,
          mode: res.mode,
          outcome: ok ? 'done' : 'failed'
        });
        if (ok) this.toast.success('Done. The change is in the audit trail.');
      },
      error: err => {
        this.approving = false;
        this.onError(err);
      }
    });
  }

  cancelPlan(): void {
    const sessionId = this.sessionId;
    if (!sessionId || !this.pendingAction) return;
    this.pendingAction = null;
    this.ai.cancelPendingAction(sessionId).subscribe({
      next: () => this.pushAssistant({ content: 'Cancelled. Nothing was changed.', outcome: 'cancelled' }),
      error: () => this.toast.error('Could not cancel the plan. It expires on its own shortly.')
    });
  }

  rate(m: AiDockBubble, helpful: boolean): void {
    if (m.rated) return;
    m.rated = helpful ? 'up' : 'down';
    this.ai.recordFeedback(helpful).subscribe({ error: () => (m.rated = undefined) });
  }

  copy(m: AiDockBubble): void {
    const text = (m.content || '').trim();
    if (!text || !navigator.clipboard?.writeText) {
      this.toast.error('Copy is unavailable in this browser.');
      return;
    }
    void navigator.clipboard.writeText(text).then(
      () => this.toast.success('Answer copied'),
      () => this.toast.error('Could not copy answer')
    );
  }

  openAttach(): void {
    if (!this.sending) this.fileInput?.nativeElement.click();
  }

  onFiles(event: Event): void {
    const input = event.target as HTMLInputElement;
    const list = Array.from(input.files ?? []);
    input.value = '';
    for (const f of list) {
      if (this.pendingFiles.length >= ATTACH_MAX_FILES) {
        this.toast.error(`You can attach up to ${ATTACH_MAX_FILES} files.`);
        break;
      }
      if (f.size > ATTACH_MAX_BYTES) {
        this.toast.error(`${f.name} is larger than 2 MB.`);
        continue;
      }
      this.pendingFiles = [...this.pendingFiles, f];
    }
    this.focusComposer({ scrollToLatest: true, ensureVisible: true });
  }

  removeFile(i: number): void {
    this.pendingFiles = this.pendingFiles.filter((_, idx) => idx !== i);
  }

  toggleMic(): void {
    if (!this.speechSupported) return;
    if (this.listening) {
      this.recognition?.stop();
      return;
    }
    const w = window as unknown as Record<string, new () => SpeechRecognitionLike>;
    const Ctor = w['SpeechRecognition'] ?? w['webkitSpeechRecognition'];
    const rec = new Ctor();
    rec.lang = this.language === 'en' ? 'en-US' : 'ur-PK';
    rec.interimResults = false;
    rec.continuous = false;
    rec.onresult = e => {
      const said = Array.from(e.results).map(r => r[0]?.transcript ?? '').join(' ').trim();
      if (said) {
        this.draft = this.draft ? `${this.draft} ${said}` : said;
        this.focusComposer({ scrollToLatest: true, ensureVisible: true, syncHeight: true });
      }
      this.cdr.markForCheck();
    };
    rec.onend = () => {
      this.listening = false;
      this.recognition = null;
      this.cdr.markForCheck();
    };
    rec.onerror = () => {
      this.listening = false;
      this.toast.error('Could not hear you. Check microphone permission.');
    };
    this.recognition = rec;
    this.listening = true;
    rec.start();
  }

  isUrdu(m: AiDockBubble): boolean {
    return m.language === 'ur' && this.hasUrduScript(m.content);
  }

  hasUrduScript(text: string | null | undefined): boolean {
    return /[\u0600-\u06FF]/.test(text ?? '');
  }

  private onAssistantReply(res: AiAssistantQueryResponse, elapsedMs: number): void {
    this.setSession(res?.sessionId ?? this.sessionId);
    const failed = isFailedMode(res?.mode) || isFallbackFailureAnswer(res?.answer);
    this.pushAssistant({
      content: res?.answer ?? 'No answer returned.',
      toolsUsed: res?.toolUsed ? [res.toolUsed] : [],
      elapsedMs,
      data: res?.data,
      warnings: res?.warnings ?? [],
      mode: res?.mode,
      followUps: extractFollowUps(res?.data),
      cards: res?.cards ?? undefined,
      correlationId: res?.correlationId,
      outcome: failed ? 'failed' : undefined
    });
  }

  private onChatReply(res: AiChatTurnResponse, elapsedMs: number): void {
    this.setSession(res.sessionId);
    this.pendingAction = res.pendingAction ?? null;
    const failed = isFailedMode(res.mode) || isFallbackFailureAnswer(res.answer);
    this.pushAssistant({
      content: res.answer,
      toolsUsed: res.toolsUsed,
      elapsedMs,
      mode: res.mode,
      followUps: this.pendingAction ? [] : (res.suggestedPrompts ?? []).slice(0, 3),
      cards: res.cards ?? undefined,
      correlationId: res.correlationId,
      outcome: failed ? 'failed' : undefined
    });
  }

  private pushAssistant(p: {
    content: string;
    toolsUsed?: string[];
    elapsedMs?: number;
    data?: unknown;
    warnings?: string[];
    mode?: string;
    followUps?: string[];
    outcome?: AiDockBubble['outcome'];
    cards?: AiAnswerCard[];
    correlationId?: string | null;
  }): void {
    this.sending = false;
    const bubble: AiDockBubble = {
      role: 'assistant',
      content: polishAssistantEmojis(p.content ?? ''),
      at: new Date(),
      language: this.language,
      toolUsed: p.toolsUsed?.[0] ?? null,
      data: p.data,
      warnings: p.warnings ?? [],
      mode: p.mode,
      trace: traceLabel(p.toolsUsed ?? [], p.elapsedMs),
      followUps: p.outcome === 'failed' ? [] : (p.followUps ?? []).slice(0, 3),
      outcome: p.outcome,
      cards: (p.cards ?? []).slice(0, 3),
      correlationId: p.correlationId ?? null,
      question: p.outcome === 'failed' ? this.lastQuestion : undefined
    };
    this.messages.push(bubble);
    this.answer.emit(bubble);
    this.scrollToBottom();
    this.focusComposerIfIdle();
    this.cdr.markForCheck();
  }

  private onError(
    err: { status?: number; error?: { message?: string }; headers?: { get(name: string): string | null } } | TimeoutError
  ): void {
    this.sending = false;
    this.inFlight = null;
    if (err instanceof TimeoutError) {
      this.messages.push({
        role: 'assistant',
        content: 'That took too long, so I stopped waiting. Try a shorter or more specific question.',
        at: new Date(),
        language: 'en',
        outcome: 'failed',
        question: this.lastQuestion
      });
      this.scrollToBottom();
      this.focusComposerIfIdle();
      this.cdr.markForCheck();
      return;
    }
    if (err?.status === 403) {
      this.accessDenied = err.error?.message
        ?? 'SheikhGo AI is not enabled for this company, or your role cannot use it. Ask an admin.';
      return;
    }
    const msg = err?.status === 504
      ? 'That took too long. Try a shorter or more specific question.'
      : 'I couldn’t get that answer. Please try again.';
    this.messages.push({
      role: 'assistant',
      content: msg,
      at: new Date(),
      language: 'en',
      outcome: 'failed',
      question: this.lastQuestion,
      correlationId: err?.headers?.get?.('X-Correlation-Id') ?? null
    });
    this.scrollToBottom();
    this.focusComposerIfIdle();
  }

  private setSession(id: string | null | undefined): void {
    const next = id ?? null;
    if (next && next !== this.ownSessionId) {
      this.sessionId = next;
      this.ownSessionId = next;
      this.sessionChange.emit(next);
    }
  }

  private loadSession(id: string): void {
    this.cancelInFlight();
    this.ownSessionId = id;
    this.sessionId = id;
    this.messages = [];
    this.pendingAction = null;
    this.ai.getChatMessages(id).subscribe({
      next: rows => {
        this.messages = (rows ?? [])
          .filter(r => r.role === 'user' || r.role === 'assistant')
          .map(r => {
            let data: unknown;
            try {
              data = r.structuredPayload ? JSON.parse(r.structuredPayload) : undefined;
            } catch {
              data = undefined;
            }
            const at = r.createdAt ? new Date(r.createdAt) : new Date();
            return {
              role: r.role as 'user' | 'assistant',
              content: polishAssistantEmojis(r.content ?? ''),
              at,
              language: /[؀-ۿ]/.test(r.content ?? '') ? 'ur' : 'en',
              toolUsed: r.toolUsed,
              data,
              trace: r.role === 'assistant' ? traceLabel([r.toolUsed]) : null
            } as AiDockBubble;
          });
        const last = [...this.messages].reverse().find(m => m.role === 'assistant');
        if (last) this.answer.emit(last);
        this.scrollToBottom();
        this.focusComposerIfIdle();
        this.cdr.markForCheck();
      },
      error: () => this.toast.error('Could not load this conversation')
    });
    this.ai.getPendingAction(id).subscribe({ next: p => (this.pendingAction = p), error: () => {} });
  }

  private reset(): void {
    this.cancelInFlight();
    this.sessionId = null;
    this.ownSessionId = null;
    this.messages = [];
    this.pendingAction = null;
    this.pendingFiles = [];
    this.draft = '';
    if (this.composer) {
      this.composer.nativeElement.value = '';
      this.composer.nativeElement.style.height = '';
    }
  }

  private updateLookingAt(url: string): void {
    const label = pageContextFromUrl(url);
    if (!label.startsWith('SheikhGo AI')) {
      this.lastErpPage = label;
      this.lastErpVehicleId = pageVehicleIdFromUrl(url);
    }
    this.lookingAt = this.lastErpPage;
  }

  private computeGreeting(): string {
    const h = new Date().getHours();
    if (h < 12) return 'Good morning!';
    if (h < 17) return 'Good afternoon!';
    return 'Good evening!';
  }

  private loadFleetOverview(): void {
    if (!this.gps || typeof this.gps.getFleetStatusLocal !== 'function') return;
    this.fleetOverviewLoading = true;
    this.gps
      .getFleetStatusLocal()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: status => {
          this.fleetOverview = status ?? null;
          this.fleetOverviewLoading = false;
          this.cdr.markForCheck();
        },
        error: () => {
          this.fleetOverview = null;
          this.fleetOverviewLoading = false;
          this.cdr.markForCheck();
        }
      });
  }

  loadRecentSessions(): void {
    if (typeof this.ai.listChatSessions !== 'function') {
      this.recentSessions = [];
      return;
    }
    this.historyLoading = true;
    this.historyError = false;
    this.ai.listChatSessions().subscribe({
      next: rows => {
        this.recentSessions = rows ?? [];
        this.historyLoading = false;
        this.cdr.markForCheck();
      },
      error: () => {
        this.recentSessions = [];
        this.historyLoading = false;
        this.historyError = true;
        this.cdr.markForCheck();
      }
    });
  }

  private syncComposerHeight(): void {
    const el = this.composer?.nativeElement;
    if (!el) return;
    el.style.height = 'auto';
    el.style.height = el.value ? `${Math.min(el.scrollHeight, 160)}px` : '';
  }

  private ensureComposerVisible(): void {
    const el = this.composer?.nativeElement;
    if (!el || typeof window === 'undefined') return;
    const rect = el.getBoundingClientRect();
    const vh = window.visualViewport?.height ?? window.innerHeight;
    if (vh > 0 && (rect.bottom > vh || rect.top < 0)) {
      el.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
    }
  }

  private focusComposer(opts?: { scrollToLatest?: boolean; ensureVisible?: boolean; syncHeight?: boolean }): void {
    queueMicrotask(() => {
      const el = this.composer?.nativeElement;
      if (!el || el.disabled) return;
      if (opts?.syncHeight) this.syncComposerHeight();
      el.focus({ preventScroll: true });
      const end = el.value.length;
      el.setSelectionRange(end, end);
      if (opts?.ensureVisible) this.ensureComposerVisible();
      if (opts?.scrollToLatest) this.scrollToBottom();
    });
  }

  private focusComposerIfIdle(): void {
    if (typeof document === 'undefined') return;
    const active = document.activeElement as HTMLElement | null;
    if (active && (active.tagName === 'INPUT' || active.tagName === 'TEXTAREA' || active.tagName === 'SELECT' || active.isContentEditable)) {
      return;
    }
    this.focusComposer({ scrollToLatest: false, ensureVisible: false });
  }

  private ensureResizeObserver(): void {
    const content = this.scrollContent?.nativeElement ?? null;
    const scroller = this.scroller?.nativeElement ?? null;
    if (!content && !scroller) return;
    if (content === this.observedContent && scroller === this.observedScroller) return;

    this.resizeObserver?.disconnect();
    this.observedContent = content;
    this.observedScroller = scroller;
    if (typeof ResizeObserver === 'undefined') return;

    this.ngZone.runOutsideAngular(() => {
      this.resizeObserver = new ResizeObserver(() => {
        if (this.stickToBottom) {
          const el = this.scroller?.nativeElement;
          if (el) el.scrollTop = el.scrollHeight;
        }
      });
      if (content) this.resizeObserver.observe(content);
      if (scroller) this.resizeObserver.observe(scroller);
    });
  }

  private scrollToBottom(force = true): void {
    if (force) {
      this.stickToBottom = true;
    } else if (!this.stickToBottom) {
      return;
    }
    this.ngZone.runOutsideAngular(() => {
      const apply = (): void => {
        const el = this.scroller?.nativeElement;
        if (el) {
          el.scrollTop = el.scrollHeight;
          return;
        }
        this.scrollAnchor?.nativeElement?.scrollIntoView({ block: 'end' });
      };
      requestAnimationFrame(() => {
        apply();
        requestAnimationFrame(() => {
          if (this.stickToBottom) apply();
        });
      });
    });
  }
}
