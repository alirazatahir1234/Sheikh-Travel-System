import { ChangeDetectionStrategy, Component, Input } from '@angular/core';

/** What the assistant is doing right now; drives the face inside the visor. */
export type SgAiRobotState = 'ready' | 'thinking' | 'attention';

/**
 * Friendly SheikhGo robot — the assistant's face on the launcher, the dock
 * header and its answers. Same 40×40 drawing as the Flutter `SgAiRobot`, so
 * web and mobile show the same bot.
 *
 * Decorative by default; pass `label` when the robot is the only thing naming
 * the assistant.
 */
@Component({
  selector: 'app-sg-ai-robot',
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
      <line x1="20" y1="4" x2="20" y2="9" [attr.stroke]="body" stroke-width="2.5" stroke-linecap="round" />
      <circle cx="20" cy="4" r="2.6" [attr.fill]="state === 'attention' ? '#F59E0B' : '#10B981'" />
      <rect x="7" y="9" width="26" height="22" rx="8" [attr.fill]="body" />
      <rect x="3" y="16" width="4" height="9" rx="2" [attr.fill]="body" />
      <rect x="33" y="16" width="4" height="9" rx="2" [attr.fill]="body" />
      <rect x="11" y="14" width="18" height="11" rx="5" [attr.fill]="visor" />
      @switch (state) {
        @case ('thinking') {
          <circle class="dot" cx="15" cy="19.5" r="1.9" [attr.fill]="body" />
          <circle class="dot dot--2" cx="20" cy="19.5" r="1.9" [attr.fill]="body" />
          <circle class="dot dot--3" cx="25" cy="19.5" r="1.9" [attr.fill]="body" />
        }
        @case ('attention') {
          <path d="M20 16.5v3.5" [attr.stroke]="body" stroke-width="2.6" stroke-linecap="round" />
          <circle cx="20" cy="23" r="1.4" [attr.fill]="body" />
        }
        @default {
          <circle cx="16" cy="19.5" r="2.4" [attr.fill]="body" />
          <circle cx="24" cy="19.5" r="2.4" [attr.fill]="body" />
        }
      }
      <rect x="15" y="33" width="10" height="3" rx="1.5" [attr.fill]="body" />
    </svg>
  `,
  styles: [`
    :host { display: inline-flex; line-height: 0; flex-shrink: 0; }
    svg { display: block; }
    .dot { animation: sg-ai-robot-pulse 1.2s ease-in-out infinite; }
    .dot--2 { animation-delay: 0.2s; }
    .dot--3 { animation-delay: 0.4s; }
    @keyframes sg-ai-robot-pulse {
      0%, 80%, 100% { opacity: 0.35; }
      40% { opacity: 1; }
    }
    @media (prefers-reduced-motion: reduce) {
      .dot { animation: none; }
    }
  `],
})
export class SgAiRobotComponent {
  @Input() size = 34;
  @Input() label = '';
  @Input() state: SgAiRobotState = 'ready';

  /** Amber body while the assistant needs the user, teal otherwise. */
  get body(): string {
    return this.state === 'attention' ? '#B26A00' : '#0E4B52';
  }

  get visor(): string {
    return this.state === 'attention' ? '#FDF1DC' : '#E6F4F1';
  }
}
