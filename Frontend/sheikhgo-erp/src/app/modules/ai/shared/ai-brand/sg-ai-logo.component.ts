import { ChangeDetectionStrategy, Component, Input } from '@angular/core';

/**
 * SheikhGo AI product logo: a route that becomes an "S" and ends in a spark.
 * `wordmark` adds the "SheikhGo AI" lockup; its text takes the surrounding colour.
 */
@Component({
  selector: 'app-sg-ai-logo',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg
      [attr.width]="size"
      [attr.height]="size"
      viewBox="0 0 40 40"
      focusable="false"
      [attr.role]="wordmark ? null : 'img'"
      [attr.aria-label]="wordmark ? null : 'SheikhGo AI'"
      [attr.aria-hidden]="wordmark ? 'true' : null">
      <rect width="40" height="40" rx="11" [attr.fill]="tone === 'ink' ? '#0F1B19' : '#5B3DB5'" />
      <path
        d="M23 12.5h-5a4.5 4.5 0 000 9h4a4.5 4.5 0 010 9h-10"
        fill="none"
        stroke="#fff"
        stroke-width="3.2"
        stroke-linecap="round" />
      <circle cx="11.5" cy="30.5" r="2.6" fill="#5EEAD4" />
      <path d="M29.5 6Q29.5 11.5 35 11.5Q29.5 11.5 29.5 17Q29.5 11.5 24 11.5Q29.5 11.5 29.5 6Z" fill="#5EEAD4" />
    </svg>
    @if (wordmark) {
      <span class="word">SheikhGo</span>
      <span class="tag">AI</span>
    }
  `,
  styles: [`
    :host { display: inline-flex; align-items: center; gap: 10px; flex-shrink: 0; }
    svg { display: block; }
    .word {
      font-family: 'Space Grotesk', Inter, system-ui, sans-serif;
      font-size: 19px;
      font-weight: 700;
      letter-spacing: -0.01em;
      line-height: 1;
    }
    .tag {
      font: 700 12px/1 Inter, system-ui, sans-serif;
      color: #0f1b19;
      background: #5eead4;
      padding: 4px 8px;
      border-radius: 6px;
    }
  `]
})
export class SgAiLogoComponent {
  /** Tile width and height in CSS pixels. */
  @Input() size = 36;
  /** Tile colour: brand violet, or ink for use on violet surfaces. */
  @Input() tone: 'violet' | 'ink' = 'violet';
  @Input() wordmark = false;
}
