import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { freshness } from '../../../modules/ai/shared/ai-vehicle-card/ai-vehicle-card.util';

/**
 * Age of a tracker reading, as one word: Live (under 5 minutes), Stale (5 to 30) or Offline (older, or never).
 * `now` is a moving clock owned by the page, so the badge turns by itself while the page stays open.
 */
@Component({
  selector: 'app-freshness-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="b" [class]="state()"><span class="dot" aria-hidden="true"></span>{{ state() }}</span>`,
  styles: [`
    :host { display: inline-flex; }
    .b { display: inline-flex; align-items: center; gap: 6px; padding: 3px 10px; border-radius: 999px; font-size: 12px; font-weight: 700; white-space: nowrap; }
    .dot { width: 7px; height: 7px; border-radius: 50%; background: currentColor; }
    .Live { background: #DCFCE7; color: #166534; }
    .Stale { background: #FEF3C7; color: #92400E; }
    .Offline { background: #E2E8F0; color: #475569; }
  `],
})
export class FreshnessBadgeComponent {
  readonly at = input.required<string | null | undefined>();
  readonly now = input<Date>(new Date());
  readonly state = computed(() => freshness(this.at(), this.now()));
}
