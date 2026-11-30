import { Component, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivityEntry, TenantSubscription } from '../../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../../core/subscription/subscription-api.service';
import { subscriptionErrorMessage } from '../../../../core/subscription/subscription.util';
import { ActivityListComponent } from '../../shared/activity-list.component';

const FILTERS: { value: string; label: string }[] = [
  { value: '', label: 'All' },
  { value: 'Status', label: 'Status' },
  { value: 'Money', label: 'Money' },
  { value: 'Override', label: 'Overrides' },
  { value: 'Device', label: 'Devices' },
  { value: 'Notice', label: 'Notices' },
  { value: 'Plan', label: 'Plan' }
];

/** S7 — the append-only log of one subscription, filtered by kind of event. */
@Component({
  selector: 'sgs-tenant-activity-tab',
  standalone: true,
  imports: [ActivityListComponent],
  template: `
    <div class="sgs-card">
      <div class="sgs-card-head">
        <h2 class="sgs-section-title">Activity</h2>
        <span class="sgs-caption">append-only · each entry keeps actor, reason and before → after; mirrored to Audit Center</span>
      </div>
      <div class="sgs-toolbar">
        @for (filter of filters; track filter.value) {
          <button type="button" class="sgs-pill" [class.selected]="type() === filter.value" (click)="type.set(filter.value)">{{ filter.label }}</button>
        }
      </div>
      @if (error()) { <div class="sgs-error" role="alert">{{ error() }}</div> }
      @else if (loading()) { <div class="sgs-loading">Loading activity…</div> }
      @else { <sgs-activity-list [entries]="entries()" [timeZone]="tenant().dates.timeZoneId" /> }
    </div>
  `
})
export class TenantActivityTab {
  private readonly api = inject(SubscriptionApiService);
  private readonly destroyRef = inject(DestroyRef);

  readonly tenant = input.required<TenantSubscription>();
  readonly refresh = input(0);

  readonly filters = FILTERS;
  readonly type = signal('');
  readonly entries = signal<ActivityEntry[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  constructor() {
    effect(() => {
      const tenantId = this.tenant().tenantId;
      const type = this.type();
      this.refresh();
      untracked(() => this.load(tenantId, type));
    });
  }

  private load(tenantId: number, type: string): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getActivity(tenantId, type || undefined, 200).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: entries => { this.entries.set(entries); this.loading.set(false); },
      error: err => { this.loading.set(false); this.error.set(subscriptionErrorMessage(err, 'The activity could not be loaded.')); }
    });
  }
}
