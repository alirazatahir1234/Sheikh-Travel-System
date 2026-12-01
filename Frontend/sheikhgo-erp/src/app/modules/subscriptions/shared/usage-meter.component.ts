import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { UsageLimit } from '../../../core/subscription/subscription.models';
import { formatNumber, usagePercent } from '../../../core/subscription/subscription.util';

/** "Vehicles 2 / 30" with a bar. The numbers come from the API as they are; nothing is added up here. */
@Component({
  selector: 'sgs-usage-meter',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="sgs-meter" [class.near]="limit().near" [class.over]="limit().over">
      <div class="row">
        <span>{{ limit().label }}</span>
        <span class="value">{{ text() }}</span>
      </div>
      <div class="track"><div class="fill" [style.width.%]="percent()"></div></div>
    </div>
  `
})
export class UsageMeterComponent {
  readonly limit = input.required<UsageLimit>();

  readonly percent = computed(() => usagePercent(this.limit().used, this.limit().limit) ?? 0);
  readonly text = computed(() => {
    const { used, limit } = this.limit();
    const left = used === null || used === undefined ? '—' : formatNumber(used);
    const right = limit === null || limit === undefined ? '∞' : formatNumber(limit);
    return `${left} / ${right}`;
  });
}
