import { DOCUMENT } from '@angular/common';
import { Injectable, inject, signal } from '@angular/core';
import { MESSAGES_EAGER, WEBSITE_MESSAGE_LOADERS } from './i18n/messages';
import {
  DEFAULT_WEBSITE_LANGUAGE,
  WEBSITE_LANGUAGE_STORAGE_KEY,
  WebsiteLanguage,
  WebsiteMessageDictionary,
} from './i18n/website-language';

@Injectable({ providedIn: 'root' })
export class WebsiteI18nService {
  private readonly document = inject(DOCUMENT);

  /** Current UI language — read in templates/computed for reactive copy. */
  readonly lang = signal<WebsiteLanguage>(DEFAULT_WEBSITE_LANGUAGE);

  /**
   * Dictionaries loaded so far. Reading this in `t()` is what re-renders the
   * page once a lazily fetched language arrives, since `lang` has already
   * settled by then.
   */
  private readonly dictionaries = signal<Partial<Record<WebsiteLanguage, WebsiteMessageDictionary>>>(
    MESSAGES_EAGER,
  );

  private readonly pending = new Map<WebsiteLanguage, Promise<void>>();

  constructor() {
    const stored = this.readStoredLanguage();
    this.lang.set(stored);
    void this.load(stored);
  }

  /**
   * Applies the current language to <html>. Called by the website shell on
   * entry, because `dir` is global: the ERP is English-only and left-to-right,
   * so an Arabic marketing visit must not leave the admin app mirrored.
   */
  applyToDocument(): void {
    this.applyDocumentLanguage(this.lang());
    void this.load(this.lang());
  }

  /** Resolves once the given language's copy is in memory (immediately if it already is). */
  whenLanguageReady(code: WebsiteLanguage): Promise<void> {
    return this.load(code);
  }

  /** Fetches a language's copy once, then serves it from memory. */
  private load(code: WebsiteLanguage): Promise<void> {
    if (this.dictionaries()[code]) return Promise.resolve();
    const inFlight = this.pending.get(code);
    if (inFlight) return inFlight;

    const task = WEBSITE_MESSAGE_LOADERS[code]()
      .then(dict => {
        this.dictionaries.update(current => ({ ...current, [code]: dict }));
      })
      .catch(() => {
        // A failed chunk must not blank the site — English copy stays on screen.
      })
      .finally(() => {
        this.pending.delete(code);
      });

    this.pending.set(code, task);
    return task;
  }

  /** Restores the document to the ERP's English, left-to-right default. */
  resetDocument(): void {
    const root = this.document.documentElement;
    root.lang = 'en';
    root.dir = 'ltr';
  }

  t(key: string, fallback?: string): string {
    const dicts = this.dictionaries();
    const active = dicts[this.lang()];
    // English stands in for the brief moment before a lazy dictionary lands.
    return active?.[key] ?? dicts.en?.[key] ?? fallback ?? key;
  }

  setLanguage(code: WebsiteLanguage): void {
    if (this.lang() === code) return;
    this.lang.set(code);
    void this.load(code);
    try {
      localStorage.setItem(WEBSITE_LANGUAGE_STORAGE_KEY, code);
    } catch {
      /* private mode / blocked storage */
    }
    this.applyDocumentLanguage(code);
  }

  catalogField(slug: string, field: 'title' | 'text'): string {
    return this.t(`catalog.${slug}.${field}`);
  }

  industryField(i18nKey: string, field: 'title' | 'text'): string {
    return this.t(`industry.${i18nKey}.${field}`);
  }

  private readStoredLanguage(): WebsiteLanguage {
    try {
      const raw = localStorage.getItem(WEBSITE_LANGUAGE_STORAGE_KEY);
      if (raw === 'en' || raw === 'ar' || raw === 'de') return raw;
    } catch {
      /* ignore */
    }
    return DEFAULT_WEBSITE_LANGUAGE;
  }

  private applyDocumentLanguage(code: WebsiteLanguage): void {
    const root = this.document.documentElement;
    root.lang = code === 'ar' ? 'ar' : code === 'de' ? 'de' : 'en';
    root.dir = code === 'ar' ? 'rtl' : 'ltr';
  }
}

export type { WebsiteLanguage, WebsiteMessageDictionary };
