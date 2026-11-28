import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router } from '@angular/router';
import { EntitlementStore } from '../../../core/subscription/entitlement.store';
import { statusToken } from '../../../core/subscription/subscription.util';

/**
 * The global subscription banner of S9: one component, one message per stage. The wording comes
 * from the API (owners and billing admins get the amount, other users the date). It can be
 * dismissed only in Trial and Active.
 */
@Component({
  selector: 'sgs-subscription-banner',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (banner(); as b) {
      <div class="sgs-banner" [class]="'sgs-banner ' + stageClass()" role="status">
        <span class="sgs-banner-stage">{{ stage() }}</span>
        <span class="sgs-banner-text">{{ b.message }}</span>
        @if (b.actionLabel && showAction()) {
          <button type="button" class="sgs-banner-action" (click)="go(b.actionRoute)">{{ b.actionLabel }}</button>
        }
        @if (b.dismissible) {
          <button type="button" class="sgs-banner-close" aria-label="Dismiss" (click)="store.dismissBanner()">×</button>
        }
      </div>
    }
  `
})
export class SubscriptionBannerComponent {
  readonly store = inject(EntitlementStore);
  private readonly router = inject(Router);

  readonly banner = computed(() => this.store.isPlatformStaff() ? null : this.store.banner());
  readonly stage = computed(() => statusToken(this.store.status()).label);
  readonly stageClass = computed(() => (this.store.status() ?? '').toLowerCase());
  /** The action leads to the billing page; users who cannot open it are told to ask their administrator instead. */
  readonly showAction = computed(() => this.store.isBillingUser());

  go(route: string): void {
    void this.router.navigateByUrl(route || '/settings/billing');
  }
}
