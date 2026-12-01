import { Injectable } from '@angular/core';
import { BehaviorSubject, Observable, Subject } from 'rxjs';
import { AiAnswerLanguage } from '../../../core/services/ai-platform.service';

const LANG_KEY = 'sg.ai.answerLanguage';

/**
 * App-wide state for the docked SheikhGo AI panel: open/closed, answer language, and a
 * small "ask this" bus so other screens (briefing, reports) can hand a question to the dock.
 */
@Injectable({ providedIn: 'root' })
export class AiDockService {
  private readonly open$ = new BehaviorSubject<boolean>(false);
  private readonly language$ = new BehaviorSubject<AiAnswerLanguage>(this.readLanguage());
  private readonly ask$ = new Subject<string>();

  readonly isOpen$: Observable<boolean> = this.open$.asObservable();
  readonly answerLanguage$: Observable<AiAnswerLanguage> = this.language$.asObservable();
  /** Questions handed over by other screens; the dock sends them when it receives them. */
  readonly questions$: Observable<string> = this.ask$.asObservable();

  get isOpen(): boolean {
    return this.open$.value;
  }

  get answerLanguage(): AiAnswerLanguage {
    return this.language$.value;
  }

  open(): void {
    this.open$.next(true);
  }

  close(): void {
    this.open$.next(false);
  }

  toggle(): void {
    this.open$.next(!this.open$.value);
  }

  /** Open the dock and send `question` as if the user typed it. */
  ask(question: string): void {
    const q = (question ?? '').trim();
    if (!q) return;
    this.open();
    // Let the dock mount before the question arrives.
    setTimeout(() => this.ask$.next(q));
  }

  setLanguage(lang: AiAnswerLanguage): void {
    this.language$.next(lang);
    try {
      localStorage.setItem(LANG_KEY, lang);
    } catch {
      /* storage unavailable — keep in memory */
    }
  }

  private readLanguage(): AiAnswerLanguage {
    try {
      const v = localStorage.getItem(LANG_KEY);
      return v === 'ur' || v === 'roman-ur' ? v : 'en';
    } catch {
      return 'en';
    }
  }
}
