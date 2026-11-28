import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { statusToken } from '../../../core/subscription/subscription.util';

/** The one status chip of Subscription Management: nine states, one colour each. */
@Component({
  selector: 'sgs-status-chip',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="sgs-chip" [style.color]="token().text" [style.background]="token().background"
          [style.border-color]="token().text + '33'">
      <span class="dot" [style.background]="token().dot"></span>{{ token().label }}
    </span>
    @if (hold()) { <span class="sgs-tag hold" style="margin-left:4px" title="Manual hold: a payment does not reactivate it">hold</span> }
  `
})
export class StatusChipComponent {
  readonly status = input<string | null | undefined>(null);
  readonly hold = input(false);
  readonly token = computed(() => statusToken(this.status()));
}
