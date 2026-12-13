import { Component, ElementRef, HostListener, computed, inject, input, output, signal } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';

export interface WebsiteSelectOption {
  value: string;
  /** Shown on the closed button, e.g. "USD" or "EN". */
  short: string;
  /** Shown in the open list, e.g. "Pakistan (PKR)" or "العربية". */
  label: string;
  /** Optional `lang` attribute for the label (so screen readers pronounce "العربية" correctly). */
  lang?: string;
}

/**
 * Compact header dropdown: a small button with the current code, opening a list of full names.
 * Used for the language and the currency pickers. Closes on outside click, Escape, or a choice;
 * arrow keys move through the list.
 */
@Component({
  selector: 'app-website-select-menu',
  standalone: true,
  imports: [MatIconModule],
  template: `
    <button
      type="button"
      class="trigger"
      [attr.aria-label]="ariaLabel() + ': ' + (current()?.label ?? '')"
      aria-haspopup="listbox"
      [attr.aria-expanded]="open()"
      (click)="toggle($event)"
      (keydown)="onTriggerKey($event)"
    >
      @if (icon()) {
        <mat-icon class="trigger-icon" aria-hidden="true">{{ icon() }}</mat-icon>
      }
      <span class="trigger-code">{{ current()?.short }}</span>
      <span class="chev" aria-hidden="true"></span>
    </button>

    @if (open()) {
      <ul class="panel" role="listbox" [attr.aria-label]="ariaLabel()" (keydown)="onListKey($event)">
        @for (opt of options(); track opt.value; let i = $index) {
          <li
            role="option"
            class="option"
            tabindex="-1"
            [class.selected]="opt.value === value()"
            [attr.aria-selected]="opt.value === value()"
            [attr.data-index]="i"
            (click)="choose(opt.value, $event)"
          >
            <span class="option-label" [attr.lang]="opt.lang || null">{{ opt.label }}</span>
            <span class="option-code">{{ opt.short }}</span>
            @if (opt.value === value()) {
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
      letter-spacing: 0.03em;
      line-height: 1;
      cursor: pointer;
      white-space: nowrap;
      transition: border-color 0.15s ease, background 0.15s ease;
    }
    .trigger:hover {
      border-color: rgba(13, 148, 136, 0.5);
      background: rgba(13, 148, 136, 0.05);
    }
    .trigger:focus-visible {
      outline: 2px solid #0d9488;
      outline-offset: 2px;
    }
    .trigger[aria-expanded='true'] {
      border-color: #0d9488;
    }

    .trigger-icon {
      font-size: 18px;
      width: 18px;
      height: 18px;
      color: #0d9488;
    }

    .chev {
      width: 6px;
      height: 6px;
      margin-inline-start: 0.1rem;
      border-right: 2px solid currentColor;
      border-bottom: 2px solid currentColor;
      transform: translateY(-2px) rotate(45deg);
      opacity: 0.6;
      transition: transform 0.15s ease;
    }
    .trigger[aria-expanded='true'] .chev {
      transform: translateY(1px) rotate(225deg);
    }

    .panel {
      position: absolute;
      top: calc(100% + 6px);
      inset-inline-end: 0;
      z-index: 60;
      min-width: 200px;
      max-width: calc(100vw - 24px);
      margin: 0;
      padding: 0.35rem;
      list-style: none;
      background: #fff;
      border: 1px solid rgba(7, 29, 46, 0.1);
      border-radius: 12px;
      box-shadow: 0 16px 36px rgba(7, 29, 46, 0.16);
    }

    .option {
      display: flex;
      align-items: center;
      gap: 0.6rem;
      padding: 0.6rem 0.7rem;
      border-radius: 8px;
      color: var(--sg-ink, #022f32);
      font-size: 0.875rem;
      cursor: pointer;
      outline: none;
    }
    .option:hover,
    .option:focus-visible {
      background: rgba(13, 148, 136, 0.08);
    }
    .option.selected {
      font-weight: 700;
    }

    .option-label {
      flex: 1;
      white-space: nowrap;
    }
    .option-code {
      font-size: 0.75rem;
      font-weight: 700;
      color: #64748b;
    }
    .check {
      font-size: 18px;
      width: 18px;
      height: 18px;
      color: #0d9488;
    }

    /* Phones: drop the icon so both pickers and the menu button fit beside the logo. */
    @media (max-width: 480px) {
      .trigger {
        height: 36px;
        padding: 0 0.5rem;
      }
      .trigger-icon {
        display: none;
      }
    }
  `,
})
export class WebsiteSelectMenuComponent {
  private readonly host: ElementRef<HTMLElement> = inject(ElementRef);

  readonly options = input.required<readonly WebsiteSelectOption[]>();
  readonly value = input.required<string>();
  readonly ariaLabel = input<string>('');
  readonly icon = input<string>('');
  readonly valueChange = output<string>();

  readonly open = signal(false);
  readonly current = computed(() => this.options().find(o => o.value === this.value()));

  toggle(event: MouseEvent): void {
    event.stopPropagation();
    this.open.update(v => !v);
    if (this.open()) this.focusOption(this.selectedIndex());
  }

  choose(value: string, event?: Event): void {
    event?.stopPropagation();
    this.open.set(false);
    if (value !== this.value()) this.valueChange.emit(value);
    this.trigger()?.focus();
  }

  onTriggerKey(event: KeyboardEvent): void {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      this.open.set(true);
      this.focusOption(this.selectedIndex());
    }
  }

  onListKey(event: KeyboardEvent): void {
    const items = this.items();
    const at = items.indexOf(document.activeElement as HTMLElement);
    switch (event.key) {
      case 'ArrowDown':
        event.preventDefault();
        items[(at + 1) % items.length]?.focus();
        break;
      case 'ArrowUp':
        event.preventDefault();
        items[(at - 1 + items.length) % items.length]?.focus();
        break;
      case 'Enter':
      case ' ':
        event.preventDefault();
        if (at >= 0) this.choose(this.options()[at].value);
        break;
      case 'Tab':
        this.open.set(false);
        break;
    }
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node)) this.open.set(false);
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (!this.open()) return;
    this.open.set(false);
    this.trigger()?.focus();
  }

  private selectedIndex(): number {
    return Math.max(0, this.options().findIndex(o => o.value === this.value()));
  }

  private focusOption(index: number): void {
    // The list renders on the next change detection pass.
    setTimeout(() => this.items()[index]?.focus());
  }

  private items(): HTMLElement[] {
    return Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('.option'));
  }

  private trigger(): HTMLButtonElement | null {
    return this.host.nativeElement.querySelector('.trigger');
  }
}
