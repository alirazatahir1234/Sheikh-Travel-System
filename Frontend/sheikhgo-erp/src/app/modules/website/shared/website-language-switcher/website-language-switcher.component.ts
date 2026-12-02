import { DOCUMENT } from '@angular/common';
import {
  Component,
  ElementRef,
  HostListener,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChildren,
} from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WEBSITE_LANGUAGES, WebsiteLanguage } from '../../core/i18n/website-language';

@Component({
  selector: 'app-website-language-switcher',
  standalone: true,
  imports: [MatIconModule],
  template: `
    <div class="lang" [class.open]="open()">
      <button
        type="button"
        class="lang-trigger"
        #trigger
        [attr.aria-label]="i18n.t('lang.switchLabel')"
        [attr.aria-expanded]="open()"
        aria-haspopup="listbox"
        aria-controls="website-language-menu"
        (click)="toggle($event)"
        (keydown)="onTriggerKeydown($event)"
      >
        <mat-icon class="lang-globe" aria-hidden="true">language</mat-icon>
        <span class="lang-code">{{ current().nativeLabel }}</span>
        <span class="chev" aria-hidden="true"></span>
      </button>

      <ul
        class="lang-menu"
        id="website-language-menu"
        role="listbox"
        [attr.aria-label]="i18n.t('lang.switchLabel')"
        [attr.aria-activedescendant]="open() ? 'website-language-option-' + i18n.lang() : null"
        (keydown)="onMenuKeydown($event)"
      >
        @for (opt of options; track opt.code) {
          <li
            class="lang-option"
            role="option"
            #option
            [id]="'website-language-option-' + opt.code"
            [class.selected]="i18n.lang() === opt.code"
            [attr.aria-selected]="i18n.lang() === opt.code"
            [attr.title]="convertLabel(opt.code)"
            [attr.tabindex]="open() ? 0 : -1"
            (click)="pick(opt.code, $event)"
            (keydown.enter)="pick(opt.code, $event)"
            (keydown.space)="pick(opt.code, $event)"
          >
            <span class="lang-option-code" aria-hidden="true">{{ opt.nativeLabel }}</span>
            <span class="lang-option-name" [attr.lang]="opt.code" dir="auto">{{ opt.endonym }}</span>
            @if (i18n.lang() === opt.code) {
              <mat-icon class="lang-tick" aria-hidden="true">check</mat-icon>
            }
          </li>
        }
      </ul>
    </div>
  `,
  styles: `
    :host {
      display: inline-flex;
      flex-shrink: 0;
      position: relative;
      z-index: 2;
      isolation: isolate;
    }

    .lang {
      position: relative;
      display: inline-flex;
    }

    .lang-trigger {
      font: inherit;
      display: inline-flex;
      align-items: center;
      gap: 0.35rem;
      padding: 0.4rem 0.6rem;
      border-radius: 999px;
      cursor: pointer;
      color: var(--sg-ink, #022f32);
      background: rgba(15, 118, 110, 0.08);
      border: 1px solid rgba(15, 118, 110, 0.14);
      transition: background 0.15s ease, border-color 0.15s ease;
    }
    .lang-trigger:hover {
      background: rgba(15, 118, 110, 0.14);
    }
    .lang.open .lang-trigger {
      background: rgba(15, 118, 110, 0.16);
      border-color: rgba(15, 118, 110, 0.3);
    }

    .lang-globe {
      font-size: 16px;
      width: 16px;
      height: 16px;
      color: var(--sg-teal, #0f766e);
    }
    .lang-code {
      font-size: 0.6875rem;
      font-weight: 700;
      letter-spacing: 0.04em;
      line-height: 1;
    }

    /* Same chevron the header's nav dropdowns use. */
    .chev {
      width: 6px;
      height: 6px;
      border-right: 2px solid currentColor;
      border-bottom: 2px solid currentColor;
      transform: rotate(45deg) translateY(-1px);
      opacity: 0.6;
      transition: transform 0.15s ease;
    }
    .lang.open .chev {
      transform: rotate(-135deg) translateY(-2px);
    }

    .lang-menu {
      display: none;
      position: absolute;
      top: calc(100% + 8px);
      /* Logical inset so the menu hangs off the correct edge in both directions. */
      inset-inline-end: 0;
      min-width: 11rem;
      margin: 0;
      padding: 0.35rem;
      list-style: none;
      background: #fff;
      border-radius: 14px;
      border: 1px solid var(--sg-border, rgba(2, 47, 50, 0.12));
      box-shadow: 0 20px 48px rgba(4, 31, 36, 0.18);
      z-index: 50;
    }
    .lang.open .lang-menu {
      display: block;
    }

    .lang-option {
      display: flex;
      align-items: center;
      gap: 0.6rem;
      padding: 0.5rem 0.6rem;
      border-radius: 10px;
      cursor: pointer;
      color: var(--sg-ink, #022f32);
      font-size: 0.875rem;
      line-height: 1.3;
      transition: background 0.12s ease;
    }
    .lang-option:hover,
    .lang-option:focus-visible {
      background: rgba(15, 118, 110, 0.1);
      outline: none;
    }
    .lang-option.selected {
      font-weight: 700;
    }

    .lang-option-code {
      font-size: 0.625rem;
      font-weight: 700;
      letter-spacing: 0.04em;
      padding: 0.2rem 0.35rem;
      border-radius: 6px;
      background: rgba(15, 118, 110, 0.1);
      color: var(--sg-teal, #0f766e);
      flex-shrink: 0;
    }
    .lang-option-name {
      flex: 1;
      /* dir="auto" on the element resolves direction from the endonym itself. */
      text-align: start;
    }
    /*
      Inter carries no Arabic glyphs, so in English or German the Arabic endonym
      would fall back to a system serif and look nothing like its neighbours.
      Name the Arabic face here, not just under [dir='rtl'].
    */
    .lang-option-name:lang(ar) {
      font-family: 'Noto Sans Arabic', 'Inter', system-ui, sans-serif;
    }
    .lang-tick {
      font-size: 16px;
      width: 16px;
      height: 16px;
      color: var(--sg-teal, #0f766e);
      flex-shrink: 0;
    }

    /* In the mobile menu the switcher is a full-width row, so let it fill. */
    :host(.lang-switch-mobile) .lang,
    :host(.lang-switch-mobile) .lang-trigger {
      width: 100%;
      justify-content: center;
    }
    :host(.lang-switch-mobile) .lang-menu {
      inset-inline: 0;
      min-width: 0;
    }
  `,
})
export class WebsiteLanguageSwitcherComponent {
  readonly i18n = inject(WebsiteI18nService);
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);

  readonly options = WEBSITE_LANGUAGES;
  readonly open = signal(false);

  private readonly optionEls = viewChildren<ElementRef<HTMLElement>>('option');
  private readonly triggerEl = viewChildren<ElementRef<HTMLElement>>('trigger');

  readonly current = computed(
    () => this.options.find(o => o.code === this.i18n.lang()) ?? this.options[0],
  );

  toggle(event: MouseEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.open.update(v => !v);
  }

  pick(code: WebsiteLanguage, event: Event): void {
    event.preventDefault();
    event.stopPropagation();
    this.i18n.setLanguage(code);
    this.close(true);
  }

  convertLabel(code: WebsiteLanguage): string {
    return this.i18n.t(`lang.convertTo.${code}`);
  }

  /** Opening with the keyboard should land on an option, as a select would. */
  onTriggerKeydown(event: KeyboardEvent): void {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      const index = event.key === 'ArrowUp' ? this.options.length - 1 : 0;
      this.open.set(true);
      // The options only become focusable once the menu has actually rendered,
      // so wait for the next render rather than the next microtask.
      afterNextRender(() => this.focusOption(index), { injector: this.injector });
    }
  }

  onMenuKeydown(event: KeyboardEvent): void {
    const els = this.optionEls();
    const index = els.findIndex(el => el.nativeElement === this.document.activeElement);
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      this.focusOption((index + 1) % els.length);
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      this.focusOption((index - 1 + els.length) % els.length);
    } else if (event.key === 'Home') {
      event.preventDefault();
      this.focusOption(0);
    } else if (event.key === 'End') {
      event.preventDefault();
      this.focusOption(els.length - 1);
    }
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.open()) this.close(true);
  }

  /** Any click outside closes, matching how the header's nav dropdowns behave. */
  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (!this.open()) return;
    if (!this.host.nativeElement.contains(event.target as Node)) this.close(false);
  }

  /** Tabbing out of the switcher closes it. */
  @HostListener('focusout', ['$event'])
  onFocusOut(event: FocusEvent): void {
    const next = event.relatedTarget as Node | null;
    if (this.open() && next && !this.host.nativeElement.contains(next)) this.close(false);
  }

  private close(returnFocus: boolean): void {
    this.open.set(false);
    if (returnFocus) this.triggerEl()[0]?.nativeElement.focus();
  }

  private focusOption(index: number): void {
    this.optionEls()[index]?.nativeElement.focus();
  }
}
