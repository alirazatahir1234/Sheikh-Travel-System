import {
  ChangeDetectorRef,
  Component,
  DestroyRef,
  ElementRef,
  EventEmitter,
  Input,
  NgZone,
  OnChanges,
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
  AiChatTurnResponse,
  AiChoice,
  AiGuidedTask,
  AiPendingAction,
  AiPlatformService,
  AiTokenUsage,
  AiTurnOptions
} from '../../../core/services/ai-platform.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { AuthService } from '../../../core/services/auth.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { AiVehicleCardComponent } from '../shared/ai-vehicle-card/ai-vehicle-card.component';
import { SgAiRobotComponent, SgAiRobotState } from '../shared/ai-brand/sg-ai-robot.component';
import { AiAssistantResultComponent } from '../shared/ai-assistant-result/ai-assistant-result.component';
import { polishAssistantEmojis } from '../shared/ai-assistant-ui.constants';
import { extractFollowUps } from '../shared/assistant-answer.util';
import {
  isFailedMode,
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
  /** Tappable options for a guided step. Only the latest answer's are offered. */
  choices?: AiChoice[];
  /** Guided-task progress this answer reported (the workspace shows it beside the chat). */
  guidedTask?: AiGuidedTask | null;
  /** Turn id for "Report"; never shown. */
  correlationId?: string | null;
  /** The question a failed answer was for, so Retry can ask it again. */
  question?: string;
  reported?: boolean;
  /** LLM token consumption for this request (prompt, completion, total). */
  tokenUsage?: AiTokenUsage | null;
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
  onerror: ((e: { error?: string; message?: string }) => void) | null;
  start(): void;
  stop(): void;
  abort?(): void;
}

/**
 * Docked SheikhGo AI (design canvas screens 1 and 3): ask anything about the page you are on,
 * answer in English or Urdu, and approve any change before it runs.
 */
@Component({
  selector: 'app-ai-dock',
  standalone: true,
  imports: [CommonModule, FormsModule, MatIconModule, MatTooltipModule, AiAssistantResultComponent, AiVehicleCardComponent, SgAiRobotComponent],
  templateUrl: './ai-dock.component.html',
  styleUrls: ['./ai-dock.component.scss']
})
export class AiDockComponent implements OnInit, OnChanges {
  private readonly ai = inject(AiPlatformService);
  private readonly toast = inject(UiToastService);
  private readonly dock = inject(AiDockService);
  private readonly router = inject(Router);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly destroyRef = inject(DestroyRef);
  private readonly ngZone = inject(NgZone);
  private readonly auth = inject(AuthService);
  private readonly tenantContext = inject(TenantContextService);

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
  @ViewChild('composer') composer?: ElementRef<HTMLTextAreaElement>;
  @ViewChild('fileInput') fileInput?: ElementRef<HTMLInputElement>;

  readonly attachAccept = ATTACH_ACCEPT;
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
  private startingMic = false;
  readonly speechSupported = typeof window !== 'undefined'
    && !!((window as unknown as Record<string, unknown>)['SpeechRecognition']
      || (window as unknown as Record<string, unknown>)['webkitSpeechRecognition']);
  private recognition: SpeechRecognitionLike | null = null;
  /** Token consumption for the most recent request and cumulative totals for this chat session. */
  lastRequestTokens: AiTokenUsage | null = null;
  sessionTotalTokens = 0;
  sessionPromptTokens = 0;
  sessionCompletionTokens = 0;
  sessionRequestCount = 0;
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
    // A conversation belongs to the company it was held in: on a switch, drop it (and any plan
    // waiting for approval) and start fresh, so nothing from the previous company is reused.
    // The server also keys pending plans by company, so an old plan cannot be confirmed anyway.
    this.tenantContext.companyChanged$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      if (!this.sessionId && !this.messages.length && !this.pendingAction && !this.sending) return;
      this.newChat();
      this.toast.info('Company changed — started a new SheikhGo AI chat.');
    });
    this.destroyRef.onDestroy(() => this.stopRecognition(true));
    if (this.sessionId) this.loadSession(this.sessionId);
    // Don't summon the mobile keyboard as soon as the dock opens; it can cover the
    // composer and conflict with the browser's speech-recognition screen.
    const isTouchDevice = typeof window !== 'undefined'
      && window.matchMedia('(hover: none) and (pointer: coarse)').matches;
    if (!isTouchDevice) queueMicrotask(() => this.composer?.nativeElement.focus());
  }

  ngOnChanges(changes: SimpleChanges): void {
    const c = changes['sessionId'];
    if (c && !c.firstChange) {
      // The parent is echoing back a session this dock just created — keep the live thread.
      if (this.sessionId === this.ownSessionId) return;
      if (this.sessionId) this.loadSession(this.sessionId);
      else this.reset();
    }
  }

  get suggestions(): string[] {
    const page = this.lastErpPage.toLowerCase();
    if (page.includes('vehicle') || page.includes('map') || page.includes('gps') || page.includes('fleet'))
      return ['Which vehicles haven’t moved today?', 'Which vehicles are offline right now?', 'Show vehicles with low utilization'];
    if (page.includes('driver'))
      return ['Who is the best performing driver this week?', 'Which drivers have licences expiring soon?', 'Which drivers are unassigned?'];
    if (page.includes('fuel'))
      return ['Compare fuel cost per km this month', 'Any unusual fuel entries this week?', 'Which vehicle used the most fuel?'];
    if (page.includes('maintenance') || page.includes('service'))
      return ['Which vehicles need maintenance?', 'Show open work orders', 'What is due in the next 7 days?'];
    if (page.includes('trip') || page.includes('booking'))
      return ["Show today's trips", 'Pending bookings', 'Which trips are running late?'];
    return ['How healthy is my fleet today?', 'Which vehicles need maintenance?', 'Compare fuel costs this month'];
  }

  /** One-tap questions above the input; on a page with a vehicle they ask about that vehicle. */
  get quickChips(): QuickChip[] {
    // Same array until the page vehicle changes: a new array on every change detection makes *ngFor
    // rebuild the buttons, and on pages with Chart.js (whose DOM observer runs in the Angular zone)
    // that rebuild triggers the next change detection — the tab froze on the dashboard.
    if (!this.chipsCache || this.chipsCache.vehicleId !== this.lastErpVehicleId) {
      this.chipsCache = { vehicleId: this.lastErpVehicleId, chips: quickChips(this.lastErpVehicleId) };
    }
    return this.chipsCache.chips;
  }
  private chipsCache: { vehicleId: number | null; chips: QuickChip[] } | null = null;

  useQuickChip(chip: QuickChip): void {
    if (chip.send) {
      this.useSuggestion(chip.text);
      return;
    }
    this.draft = chip.text;
    queueMicrotask(() => {
      const el = this.composer?.nativeElement;
      if (!el) return;
      el.focus();
      el.setSelectionRange(el.value.length, el.value.length);
    });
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
      ? 'Ask, or tell me to do something…'
      : 'Poochein, ya kaam batayein…';
  }

  setLanguage(lang: AiAnswerLanguage): void {
    this.dock.setLanguage(lang);
  }

  newChat(): void {
    this.reset();
    this.sessionChange.emit(null);
    queueMicrotask(() => this.composer?.nativeElement.focus());
  }

  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
      event.preventDefault();
      this.send();
    }
  }

  /** Header mark: dots while answering, alert while a plan waits for approval. */
  get markState(): SgAiRobotState {
    return this.sending ? 'thinking' : this.pendingAction ? 'attention' : 'ready';
  }

  /** Choices are offered on the latest answer only; an older answer's options are stale. */
  showChoices(m: AiDockBubble): boolean {
    return !!m.choices?.length && this.messages[this.messages.length - 1] === m;
  }

  /** Picking a choice sends the message the server paired with it. */
  useChoice(choice: AiChoice): void {
    if (!choice.enabled || this.sending || this.approving) return;
    this.useSuggestion(choice.value);
  }

  useSuggestion(text: string): void {
    this.draft = text;
    this.send();
  }

  send(): void {
    const text = this.draft.trim();
    const files = [...this.pendingFiles];
    if ((!text && !files.length) || this.sending || this.approving || this.accessDenied) return;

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
    if (this.composer) this.composer.nativeElement.value = '';
    this.pendingFiles = [];
    this.sending = true;
    this.lastQuestion = question;
    this.scrollToBottom();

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
          outcome: ok ? 'done' : 'failed',
          tokenUsage: res.tokenUsage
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
  }

  removeFile(i: number): void {
    this.pendingFiles = this.pendingFiles.filter((_, idx) => idx !== i);
  }

  async toggleMic(): Promise<void> {
    if (!this.speechSupported || this.startingMic) return;
    if (this.listening) {
      this.stopRecognition(false);
      return;
    }

    if (typeof window !== 'undefined' && !window.isSecureContext) {
      this.toast.error('Voice input requires HTTPS (or localhost). Open SheikhGo over HTTPS to use the microphone.');
      return;
    }

    this.startingMic = true;
    try {
      const micOk = await this.ensureMicrophonePermission();
      if (!micOk) return;
      const preferredLang = this.language === 'en' ? 'en-US' : 'ur-PK';
      this.startSpeechRecognition(preferredLang, true);
    } finally {
      this.startingMic = false;
    }
  }

  private async ensureMicrophonePermission(): Promise<boolean> {
    if (typeof navigator === 'undefined' || !navigator.mediaDevices?.getUserMedia) {
      return true;
    }
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
      // Permission is now granted and mic hardware is available; release the stream before SpeechRecognition starts.
      stream.getTracks().forEach(t => t.stop());
      return true;
    } catch (err: unknown) {
      const name = (err as { name?: string })?.name ?? '';
      if (name === 'NotAllowedError' || name === 'PermissionDeniedError' || name === 'SecurityError') {
        this.toast.error('Microphone permission is blocked. Click the lock icon in your browser address bar, allow Microphone, and try again.');
      } else if (name === 'NotFoundError' || name === 'DevicesNotFoundError') {
        this.toast.error('No microphone was found on this device.');
      } else if (name === 'NotReadableError' || name === 'TrackStartError') {
        this.toast.error('Microphone is currently in use by another app. Close it and try again.');
      } else {
        this.toast.error('Could not access the microphone. Check your browser audio settings and try again.');
      }
      return false;
    }
  }

  private startSpeechRecognition(lang: string, allowEnglishFallback: boolean): void {
    const w = window as unknown as Record<string, new () => SpeechRecognitionLike>;
    const Ctor = w['SpeechRecognition'] ?? w['webkitSpeechRecognition'];
    if (!Ctor) return;

    const rec = new Ctor();
    rec.lang = lang;
    rec.interimResults = false;
    rec.continuous = false;
    let recognizedText = '';
    let recognitionFailed = false;
    let retriedFallback = false;

    rec.onresult = e => {
      this.ngZone.run(() => {
        recognizedText = Array.from(e.results).map(r => r[0]?.transcript ?? '').join(' ').trim();
        if (recognizedText) this.draft = this.draft ? `${this.draft} ${recognizedText}` : recognizedText;
        this.cdr.markForCheck();
      });
    };
    rec.onend = () => {
      this.ngZone.run(() => {
        if (retriedFallback) return;
        this.listening = false;
        this.recognition = null;
        this.cdr.markForCheck();
        // Voice questions should behave like a conversation: once recording ends, send the
        // recognized words so the user gets an answer without needing to find the send button.
        if (recognizedText && !recognitionFailed) this.send();
      });
    };
    rec.onerror = e => {
      this.ngZone.run(() => {
        const code = e?.error ?? '';
        if (code === 'language-not-supported' && allowEnglishFallback && lang !== 'en-US') {
          retriedFallback = true;
          this.recognition = null;
          this.startSpeechRecognition('en-US', false);
          return;
        }
        recognitionFailed = true;
        this.listening = false;
        this.recognition = null;
        this.cdr.markForCheck();
        if (code === 'aborted') return;
        if (code === 'no-speech') {
          this.toast.info('No speech detected. Tap the microphone and speak clearly.');
        } else if (code === 'audio-capture') {
          this.toast.error('No working microphone detected. Check your audio input device.');
        } else if (code === 'network') {
          this.toast.error('Voice recognition network error. Check your internet connection and try again.');
        } else if (code === 'not-allowed' || code === 'service-not-allowed') {
          this.toast.error('Microphone permission is blocked. Allow Microphone in your browser site settings and try again.');
        } else if (code === 'language-not-supported') {
          this.toast.error('Selected speech language is not supported by this browser. Try switching to English.');
        } else {
          this.toast.error('Voice input stopped unexpectedly. Please try again.');
        }
      });
    };

    this.recognition = rec;
    this.listening = true;
    this.cdr.markForCheck();
    try {
      rec.start();
    } catch {
      this.listening = false;
      this.recognition = null;
      this.cdr.markForCheck();
      this.toast.error('Voice input could not start. Please try again.');
    }
  }

  private stopRecognition(abort: boolean): void {
    const rec = this.recognition;
    if (!rec) return;
    try {
      if (abort && rec.abort) rec.abort();
      else rec.stop();
    } catch {
      // ignore if already stopped
    }
    if (abort) {
      this.recognition = null;
      this.listening = false;
    }
  }

  formatTokenCount(count: number | null | undefined): string {
    const n = Math.max(0, Math.round(count ?? 0));
    if (n >= 1000) return `${(n / 1000).toFixed(n >= 10000 ? 0 : 1)}k`;
    return n.toLocaleString();
  }

  get tokenUsageTooltip(): string {
    if (!this.lastRequestTokens) {
      return 'Tokens consumed per AI request will appear here';
    }
    const last = this.lastRequestTokens;
    const lastLine = `Last request: ${last.totalTokens.toLocaleString()} tokens (${last.promptTokens.toLocaleString()} in · ${last.completionTokens.toLocaleString()} out)`;
    const sessionLine = `Session total: ${this.sessionTotalTokens.toLocaleString()} tokens across ${this.sessionRequestCount} ${this.sessionRequestCount === 1 ? 'request' : 'requests'}`;
    return `${lastLine} | ${sessionLine}`;
  }

  messageTokenTooltip(u: AiTokenUsage): string {
    return `Input: ${u.promptTokens.toLocaleString()} · Output: ${u.completionTokens.toLocaleString()} · Total: ${u.totalTokens.toLocaleString()} tokens`;
  }

  isUrdu(m: AiDockBubble): boolean {
    return m.language === 'ur' && this.hasUrduScript(m.content);
  }

  hasUrduScript(text: string | null | undefined): boolean {
    return /[\u0600-\u06FF]/.test(text ?? '');
  }

  private onAssistantReply(res: AiAssistantQueryResponse, elapsedMs: number): void {
    this.setSession(res?.sessionId ?? this.sessionId);
    this.pushAssistant({
      content: res?.answer ?? 'No answer returned.',
      toolsUsed: res?.toolUsed ? [res.toolUsed] : [],
      elapsedMs,
      data: res?.data,
      warnings: res?.warnings ?? [],
      mode: res?.mode,
      followUps: extractFollowUps(res?.data),
      cards: res?.cards ?? undefined,
      choices: res?.choices,
      guidedTask: res?.guidedTask,
      correlationId: res?.correlationId,
      outcome: isFailedMode(res?.mode) ? 'failed' : undefined,
      tokenUsage: res?.tokenUsage
    });
  }

  private onChatReply(res: AiChatTurnResponse, elapsedMs: number): void {
    this.setSession(res.sessionId);
    this.pendingAction = res.pendingAction ?? null;
    this.pushAssistant({
      content: res.answer,
      toolsUsed: res.toolsUsed,
      elapsedMs,
      mode: res.mode,
      followUps: this.pendingAction ? [] : (res.suggestedPrompts ?? []).slice(0, 3),
      cards: res.cards ?? undefined,
      choices: this.pendingAction ? null : res.choices,
      guidedTask: res.guidedTask,
      correlationId: res.correlationId,
      outcome: isFailedMode(res.mode) ? 'failed' : undefined,
      tokenUsage: res.tokenUsage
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
    choices?: AiChoice[] | null;
    guidedTask?: AiGuidedTask | null;
    tokenUsage?: AiTokenUsage | null;
  }): void {
    this.sending = false;
    if (p.tokenUsage) {
      this.lastRequestTokens = p.tokenUsage;
      this.sessionPromptTokens += p.tokenUsage.promptTokens ?? 0;
      this.sessionCompletionTokens += p.tokenUsage.completionTokens ?? 0;
      this.sessionTotalTokens += p.tokenUsage.totalTokens ?? 0;
      this.sessionRequestCount += 1;
    }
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
      choices: p.outcome === 'failed' ? undefined : (p.choices ?? undefined),
      guidedTask: p.guidedTask ?? null,
      correlationId: p.correlationId ?? null,
      question: p.outcome === 'failed' ? this.lastQuestion : undefined,
      tokenUsage: p.tokenUsage ?? null
    };
    this.messages.push(bubble);
    this.answer.emit(bubble);
    this.scrollToBottom();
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
    this.lastRequestTokens = null;
    this.sessionTotalTokens = 0;
    this.sessionPromptTokens = 0;
    this.sessionCompletionTokens = 0;
    this.sessionRequestCount = 0;
  }

  private updateLookingAt(url: string): void {
    const label = pageContextFromUrl(url);
    if (!label.startsWith('SheikhGo AI')) {
      this.lastErpPage = label;
      this.lastErpVehicleId = pageVehicleIdFromUrl(url);
    }
    this.lookingAt = this.lastErpPage;
  }

  private scrollToBottom(): void {
    requestAnimationFrame(() => {
      const el = this.scroller?.nativeElement;
      if (el) el.scrollTop = el.scrollHeight;
    });
  }
}
