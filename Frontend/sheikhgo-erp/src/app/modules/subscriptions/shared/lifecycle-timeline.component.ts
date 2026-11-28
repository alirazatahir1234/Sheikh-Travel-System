import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TimelinePoint } from '../../../core/subscription/subscription.models';
import { daysBetween, formatDay } from '../../../core/subscription/subscription.util';

interface Segment { width: number; color: string; }
interface Mark { left: number; day: string; label: string; today: boolean; first: boolean; last: boolean; }

const SEGMENT_COLOR: Record<string, string> = {
  PeriodStart: '#22c55e',
  TrialEnd: '#94a3b8',
  Due: '#f59e0b',
  ReadOnly: '#ea580c',
  Suspends: '#fca5a5',
  PeriodEnd: '#cbd5e1'
};

/**
 * The lifecycle bar of S4: period start → invoice due → read-only → suspends → period end, with
 * today marked. Every date is computed by the API; the bar only places them.
 */
@Component({
  selector: 'sgs-lifecycle-timeline',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (marks().length > 1) {
      <div class="sgs-timeline" role="img" [attr.aria-label]="description()">
        <div class="bar">
          @for (segment of segments(); track $index) {
            <div class="seg" [style.width.%]="segment.width" [style.background]="segment.color"></div>
          }
        </div>
        <div class="marks">
          @for (mark of marks(); track $index) {
            <span class="mark" [class.today]="mark.today" [class.first]="mark.first" [class.last]="mark.last"
                  [style.left.%]="mark.left">
              <b>{{ mark.day }}</b>{{ mark.today ? ' · ' : ' ' }}{{ mark.label }}
            </span>
          }
        </div>
      </div>
    }
  `
})
export class LifecycleTimelineComponent {
  readonly points = input<TimelinePoint[]>([]);
  readonly trial = input(false);

  private readonly ordered = computed(() =>
    [...this.points()].sort((a, b) => a.date.localeCompare(b.date) || (a.code === 'Today' ? 1 : 0) - (b.code === 'Today' ? 1 : 0)));

  private readonly span = computed(() => {
    const points = this.ordered();
    if (points.length < 2) return 0;
    return Math.max(1, daysBetween(points[0].date, points[points.length - 1].date) ?? 1);
  });

  private position(date: string): number {
    const points = this.ordered();
    const days = daysBetween(points[0].date, date) ?? 0;
    return Math.max(0, Math.min(100, (days / this.span()) * 100));
  }

  readonly segments = computed<Segment[]>(() => {
    const boundaries = this.ordered().filter(p => p.code !== 'Today');
    const points = this.ordered();
    if (points.length < 2) return [];
    const result: Segment[] = [];
    const startOfBar = points[0].date;
    const endOfBar = points[points.length - 1].date;

    // Today before the first boundary, or after the last one, still belongs to the bar.
    let cursor = startOfBar;
    let color = this.trial() ? '#3b82f6' : '#cbd5e1';
    for (const boundary of boundaries) {
      const width = this.position(boundary.date) - this.position(cursor);
      if (width > 0) result.push({ width, color });
      cursor = boundary.date;
      color = boundary.code === 'PeriodStart' && this.trial() ? '#3b82f6' : (SEGMENT_COLOR[boundary.code] ?? '#cbd5e1');
    }
    const tail = this.position(endOfBar) - this.position(cursor);
    if (tail > 0) result.push({ width: tail, color });
    return result;
  });

  readonly marks = computed<Mark[]>(() => {
    const points = this.ordered();
    return points.map((p, index) => ({
      left: this.position(p.date),
      day: formatDay(p.date),
      label: p.label,
      today: p.code === 'Today',
      first: index === 0,
      last: index === points.length - 1
    }));
  });

  readonly description = computed(() => this.ordered().map(p => `${formatDay(p.date)} ${p.label}`).join(', '));
}
