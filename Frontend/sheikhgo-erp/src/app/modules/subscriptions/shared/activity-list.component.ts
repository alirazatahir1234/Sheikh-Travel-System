import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { ActivityEntry } from '../../../core/subscription/subscription.models';
import { TenantDatePipe } from '../../../shared/pipes/tenant-date.pipe';

/** The append-only log: when, who, what, and the reason given. Times in the company's timezone. */
@Component({
  selector: 'sgs-activity-list',
  standalone: true,
  imports: [TenantDatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (entries().length) {
      <ul class="sgs-activity">
        @for (entry of entries(); track entry.id) {
          <li>
            <div class="when">
              {{ entry.occurredAtUtc | tenantDate:'d MMM HH:mm':timeZone() }} · {{ entry.actorName || entry.actorType }}
            </div>
            <div class="what">{{ entry.summary }}</div>
            @if (entry.reason && !compact()) { <div class="why">“{{ entry.reason }}”</div> }
          </li>
        }
      </ul>
    } @else {
      <div class="sgs-muted">Nothing recorded yet.</div>
    }
  `
})
export class ActivityListComponent {
  readonly entries = input<ActivityEntry[]>([]);
  readonly timeZone = input<string | null>(null);
  readonly compact = input(false);
}
