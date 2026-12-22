import { Component, ElementRef, HostListener, inject, signal } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WEBSITE_LANGUAGES, WebsiteLanguage } from '../../core/i18n/website-language';

@Component({
  selector: 'app-website-language-switcher',
  standalone: true,
  imports: [MatIconModule],
  template: `
    <button
      type="button"
      class="trigger"
      [attr.aria-label]="i18n.t('lang.switchLabel') + ': ' + currentLabel()"
      aria-haspopup="listbox"
      [attr.aria-expanded]="open()"
      (click)="toggle($event)"
      (keydown)="onTriggerKey($event)"
    >
      <mat-icon class="trigger-icon" aria-hidden="true">language</mat-icon>
      <span class="trigger-code">{{ currentShort() }}</span>
      <span class="chev" aria-hidden="true"></span>
    </button>

    @if (open()) {
      <ul class="panel" role="listbox" [attr.aria-label]="i18n.t('lang.switchLabel')" (keydown)="onListKey($event)">
        @for (opt of options; track opt.code; let i = $index) {
          <li
            role="option"
            class="option"
            tabindex="-1"
            [class.selected]="opt.code === i18n.lang()"
            [attr.aria-selected]="opt.code === i18n.lang()"
            [attr.data-index]="i"
            [attr.title]="convertLabel(opt.code)"
            (click)="pick(opt.code, $event)"
          >
            <span class="option-label" [attr.lang]="opt.code">{{ opt.nativeLabel }}</span>
            <span class="option-code">{{ opt.code.toUpperCase() }}</span>
            @if (opt.code === i18n.lang()) {
              <mat-icon class="check" aria-hidden="true">check</mat-icon>
            }
          </li>
        }
      </ul>
    }
  `,
  styles: `
    :host {
      position: relative;
      display: inline-flex;
      flex-shrink: 0;
      z-index: 2;
      isolation: isolate;
    }

    .trigger {
      display: inline-flex;
      align-items: center;
      gap: 0.3rem;
      height: 38px;
      padding: 0 0.6rem;
      border: 1px solid rgba(7, 29, 46, 0.14);
      border-radius: 10px;
      background: #fff;
      color: var(--sg-ink, #022f32);
      font: inherit;
      font-size: 0.8125rem;
      font-weight: 700;
      letter-spacing: 0.02em;
      cursor: pointer;
      transition: background 0.15s ease, border-color 0.15s ease;
    }
    .trigger:hover {
      background: rgba(15, 118, 110, 0.06);
      border-color: rgba(15, 118, 110, 0.35);
    }
    .trigger:focus-visible {
      outline: 2px solid var(--sg-teal, #0f766e);
      outline-offset: 2px;
    }
    .trigger-icon {
      font-size: 18px;
      width: 18px;
      height: 18px;
      color: var(--sg-teal, #0f766e);
    }
    .trigger-code {
      line-height: 1;
    }
    .chev {
      width: 0;
      height: 0;
      border-left: 4px solid transparent;
      border-right: 4px solid transparent;
      border-top: 5px solid currentColor;
      opacity: 0.6;
    }

    .panel {
      position: absolute;
      top: calc(100% + 6px);
      right: 0;
      min-width: 180px;
      margin: 0;
      padding: 0.3rem;
      list-style: none;
      background: #fff;
      border: 1px solid rgba(7, 29, 46, 0.1);
      border-radius: 12px;
      box-shadow: 0 16px 36px rgba(2, 47, 50, 0.16);
      z-index: 1000;
    }
    :host-context([dir='rtl']) .panel {
      right: auto;
      left: 0;
    }

    .option {
      display: grid;
      grid-template-columns: 1fr auto auto;
      align-items: center;
      gap: 0.5rem;
      padding: 0.5rem 0.65rem;
      border-radius: 8px;
      font-size: 0.875rem;
      color: var(--sg-ink, #022f32);
      cursor: pointer;
    }
    .option:hover,
    .option:focus-visible {
      background: rgba(15, 118, 110, 0.08);
      outline: none;
    }
    .option.selected {
      background: rgba(15, 118, 110, 0.1);
      color: var(--sg-teal, #0f766e);
    }
    .option-label {
      font-weight: 600;
    }
    .option-code {
      font-size: 0.72rem;
      color: var(--sg-muted, #5b7377);
      letter-spacing: 0.04em;
    }
    .check {
      font-size: 16px;
      width: 16px;
      height: 16px;
      color: var(--sg-teal, #0f766e);
    }
  `,
})
export class WebsiteLanguageSwitcherComponent {
  readonly i18n = inject(WebsiteI18nService);
  readonly options = WEBSITE_LANGUAGES;
  readonly open = signal(false);

  private readonly host = inject(ElementRef<HTMLElement>);

  currentShort(): string {
    return this.i18n.lang().toUpperCase();
  }

  currentLabel(): string {
    const code = this.i18n.lang();
    return this.options.find(o => o.code === code)?.nativeLabel ?? code.toUpperCase();
  }

  convertLabel(code: WebsiteLanguage): string {
    return this.i18n.t(`lang.convertTo.${code}`);
  }

  toggle(event: MouseEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.open.update(v => !v);
  }

  pick(code: WebsiteLanguage, event: MouseEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.i18n.setLanguage(code);
    this.open.set(false);
  }

  onTriggerKey(event: KeyboardEvent): void {
    if (event.key === 'ArrowDown' || event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      this.open.set(true);
      queueMicrotask(() => this.focusOption(0));
    } else if (event.key === 'Escape') {
      this.open.set(false);
    }
  }

  onListKey(event: KeyboardEvent): void {
    const current = event.target as HTMLElement | null;
    const idx = current?.dataset?.['index'] != null ? Number(current.dataset['index']) : -1;
    if (event.key === 'Escape') {
      event.preventDefault();
      this.open.set(false);
      (this.host.nativeElement.querySelector('.trigger') as HTMLElement | null)?.focus();
    } else if (event.key === 'ArrowDown') {
      event.preventDefault();
      this.focusOption(Math.min(this.options.length - 1, idx + 1));
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      this.focusOption(Math.max(0, idx - 1));
    } else if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      const opt = this.options[idx];
      if (opt) {
        this.i18n.setLanguage(opt.code);
        this.open.set(false);
        (this.host.nativeElement.querySelector('.trigger') as HTMLElement | null)?.focus();
      }
    }
  }

  private focusOption(i: number): void {
    const el = this.host.nativeElement.querySelector(`.option[data-index="${i}"]`) as HTMLElement | null;
    el?.focus();
  }

  @HostListener('document:click', ['$event'])
  onOutside(event: MouseEvent): void {
    if (!this.open()) return;
    if (!this.host.nativeElement.contains(event.target as Node)) {
      this.open.set(false);
    }
  }
}
