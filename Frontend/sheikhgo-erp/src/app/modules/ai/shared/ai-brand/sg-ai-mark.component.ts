import { ChangeDetectionStrategy, Component, Input } from '@angular/core';

/** What the assistant is doing right now; drives the glyph inside the bubble. */
export type SgAiMarkState = 'ready' | 'thinking' | 'attention';

/**
 * SheikhGo AI chatbot mark: a chat bubble carrying the brand spark.
 * Used for the launcher, the avatar on answers and the dock header.
 * Decorative by default; pass `label` when the mark is the only thing naming the assistant.
 */
@Component({
  selector: 'app-sg-ai-mark',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg
      [attr.width]="size"
      [attr.height]="size"
      viewBox="0 0 40 40"
      focusable="false"
      [attr.role]="label ? 'img' : null"
      [attr.aria-label]="label || null"
      [attr.aria-hidden]="label ? null : 'true'"
      [attr.data-state]="state">
      <path
        data-part="bubble"
        d="M11 6h18a7 7 0 017 7v11a7 7 0 01-7 7H20l-8 6v-6h-1a7 7 0 01-7-7V13a7 7 0 017-7z"
        [attr.fill]="state === 'attention' ? '#B26A00' : '#5B3DB5'" />
      @switch (state) {
        @case ('thinking') {
          <circle class="dot" cx="13" cy="18.5" r="2.4" fill="#fff" />
          <circle class="dot dot--2" cx="20" cy="18.5" r="2.4" fill="#fff" />
          <circle class="dot dot--3" cx="27" cy="18.5" r="2.4" fill="#5EEAD4" />
        }
        @case ('attention') {
          <path data-part="alert" d="M20 11v9" stroke="#fff" stroke-width="3.2" stroke-linecap="round" />
          <circle cx="20" cy="25" r="1.9" fill="#fff" />
        }
        @default {
          <path
            data-part="spark"
            d="M20 10.5Q20 18.5 28 18.5Q20 18.5 20 26.5Q20 18.5 12 18.5Q20 18.5 20 10.5Z"
            fill="#fff" />
          <circle cx="29" cy="11.5" r="2.2" fill="#5EEAD4" />
        }
      }
    </svg>
  `,
  styles: [`
    :host { display: inline-flex; line-height: 0; flex-shrink: 0; }
    svg { display: block; }
    .dot { animation: sg-ai-mark-pulse 1.2s ease-in-out infinite; }
    .dot--2 { animation-delay: 0.2s; }
    .dot--3 { animation-delay: 0.4s; }
    @keyframes sg-ai-mark-pulse {
      0%, 80%, 100% { opacity: 0.35; }
      40% { opacity: 1; }
    }
    @media (prefers-reduced-motion: reduce) {
      .dot { animation: none; }
    }
  `]
})
export class SgAiMarkComponent {
  /** Rendered width and height in CSS pixels. */
  @Input() size = 34;
  @Input() state: SgAiMarkState = 'ready';
  /** Accessible name. Leave empty when nearby text already names the assistant. */
  @Input() label = '';
}
