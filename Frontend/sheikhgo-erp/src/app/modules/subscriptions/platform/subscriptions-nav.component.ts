import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

/** The Commercial section's pages, as tabs under the page title. */
@Component({
  selector: 'sgs-subscriptions-nav',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="sgs-tabs" aria-label="Commercial">
      <a class="sgs-tab" [class.active]="active() === 'subscriptions'" routerLink="/platform/subscriptions">Subscriptions</a>
      <a class="sgs-tab" [class.active]="active() === 'plans'" routerLink="/platform/plans">Plan catalog</a>
      <a class="sgs-tab" [class.active]="active() === 'revenue'" routerLink="/platform/subscription-revenue">Revenue</a>
      <a class="sgs-tab" [class.active]="active() === 'migration'" routerLink="/platform/subscriptions/migration-review">Migration review</a>
    </nav>
  `
})
export class SubscriptionsNavComponent {
  readonly active = input<'subscriptions' | 'plans' | 'revenue' | 'migration'>('subscriptions');
}
