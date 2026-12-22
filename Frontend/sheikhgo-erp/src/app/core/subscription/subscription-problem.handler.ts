import { Injectable, inject } from '@angular/core';
import { Router } from '@angular/router';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';
import { EntitlementStore, blockedLanding, isOpenWhileBlocked } from './entitlement.store';
import { SubscriptionProblem } from './subscription.util';

/**
 * What the app does with a 402 from the API, by its `code` (never by its wording):
 *  - SUBSCRIPTION_SUSPENDED / BILLING_SCOPE_ONLY → reload the entitlement and open the billing page
 *  - SUBSCRIPTION_READ_ONLY, LIMIT_REACHED, MODULE_NOT_LICENSED, DEVICE_LICENCE_SUSPENDED →
 *    say so once; the page stays where it is
 */
@Injectable({ providedIn: 'root' })
export class SubscriptionProblemHandler {
  private readonly store = inject(EntitlementStore);
  private readonly router = inject(Router);
  private readonly toast = inject(UiToastService);

  private lastToastKey = '';
  private lastToastAt = 0;

  handle(problem: SubscriptionProblem): void {
    switch (problem.code) {
      case 'SUBSCRIPTION_SUSPENDED':
      case 'BILLING_SCOPE_ONLY':
        this.store.refresh().subscribe(entitlements => {
          if (entitlements?.isPlatformStaff) return;
          if (!isOpenWhileBlocked(this.router.url)) {
            void this.router.navigateByUrl(blockedLanding(entitlements));
          }
        });
        return;

      case 'SUBSCRIPTION_READ_ONLY':
        this.store.refresh().subscribe();
        this.say(problem, 'Read-only', problem.detail || 'Your company account is read-only. The change was not saved.');
        return;

      case 'MODULE_NOT_LICENSED':
        this.store.refresh().subscribe();
        if (this.store.isPlatformStaff()) {
          // The API's wording addresses the company ("Ask SheikhGo to add…"); staff are SheikhGo.
          this.say(problem, "Not in this company's plan",
            "This module is not in the selected company's plan. It can be added on the company's Subscriptions page, under Entitlements.");
          return;
        }
        this.say(problem, 'Not in your plan', problem.detail || 'This module is not included in your plan.');
        return;

      case 'LIMIT_REACHED':
        this.say(problem, 'Plan limit reached', problem.detail || 'Your plan limit is reached.');
        return;

      case 'DEVICE_LICENCE_SUSPENDED':
        this.say(problem, 'Device licence suspended', problem.detail || 'The licence of this device is suspended.');
        return;
    }
  }

  /** A page that fires several refused calls says it once, not once per call. */
  private say(problem: SubscriptionProblem, title: string, message: string): void {
    const key = `${problem.code}|${message}`;
    const now = Date.now();
    if (key === this.lastToastKey && now - this.lastToastAt < 5000) return;
    this.lastToastKey = key;
    this.lastToastAt = now;
    this.toast.warning(message, title, 6000);
  }
}
