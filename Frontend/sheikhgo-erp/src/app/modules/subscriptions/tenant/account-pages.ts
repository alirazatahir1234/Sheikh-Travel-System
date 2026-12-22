import { Component, computed, effect, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { EntitlementStore, MODULE_LOCKED_ROUTE } from '../../../core/subscription/entitlement.store';
import { ModuleNotInPlanComponent } from '../../../core/subscription/module-not-in-plan.component';
import { statusToken } from '../../../core/subscription/subscription.util';

/**
 * Shown to a signed-in user whose company has billing-only access and who cannot settle the
 * invoice themselves. Whoever can is sent to the billing page instead.
 */
@Component({
  selector: 'app-account-paused-page',
  standalone: true,
  template: `
    <div class="sgs sgs-page" style="max-width:560px;margin:48px auto">
      <div class="sgs-card" style="text-align:center;padding:32px">
        <span class="sgs-chip" [style.color]="token().text" [style.background]="token().background">{{ token().label }}</span>
        <h1 class="sgs-title" style="margin:12px 0 8px">Your company account is paused</h1>
        <p class="sgs-muted">
          Trips, bookings and records are unavailable for now. Vehicles are still being tracked and no data is lost.
        </p>
        <p>Please ask your administrator to contact SheikhGo billing.</p>
        <div class="sgs-actions" style="justify-content:center;margin-top:16px">
          <button type="button" class="sgs-btn" (click)="retry()">Check again</button>
          <button type="button" class="sgs-btn primary" (click)="auth.signOut()">Sign out</button>
        </div>
      </div>
    </div>
  `
})
export class AccountPausedPage {
  readonly auth = inject(AuthService);
  private readonly store = inject(EntitlementStore);
  readonly token = computed(() => statusToken(this.store.status() ?? 'Suspended'));

  retry(): void {
    this.store.refresh().subscribe(entitlements => {
      if (entitlements && !this.store.blocked()) window.location.assign('/dashboard');
    });
  }
}

/**
 * The route guard's "not in your plan" page: `?module=CODE&from=/the/page/asked/for`. The
 * company's data is not affected. When the selected company does have the module — its plan
 * changed, or SheikhGo staff switched to another company — the page hands over to where the
 * user was going instead of claiming a lock that is no longer there. So it does when the
 * entitlement cannot be read, as the route guard does: the API then answers that page's calls.
 */
@Component({
  selector: 'app-module-locked-page',
  standalone: true,
  imports: [ModuleNotInPlanComponent],
  template: `
    @if (!store.loaded()) {
      <!-- A company switch reloads the entitlement: say so instead of showing the previous company's lock. -->
      <div class="sgs sgs-page" style="max-width:560px;margin:48px auto;text-align:center">
        <p class="sgs-muted" role="status">Checking the plan…</p>
      </div>
    } @else if (locked()) {
      <sgs-module-not-in-plan [module]="module()" />
    }
  `
})
export class ModuleLockedPage {
  readonly store = inject(EntitlementStore);
  private readonly router = inject(Router);
  private readonly params = toSignal(inject(ActivatedRoute).queryParamMap);

  readonly module = computed(() => this.params()?.get('module') ?? '');

  /** Until the entitlement is known no lock is claimed for the selected company. */
  readonly locked = computed(() => !this.store.loaded() || !this.store.companyHasModule(this.module()));

  constructor() {
    // One hand-over per page after a failed read: the guard reads again on the way and, if that
    // fails too, the page opens only once its component has loaded; until then this page waits.
    let handedOver = false;
    effect(() => {
      if (this.store.loadFailed()) {
        // No answer is coming: no "Checking the plan…" for ever, and no lock for a plan not read.
        if (handedOver) return;
        handedOver = true;
      } else if (this.locked()) {
        return;
      }
      void this.router.navigateByUrl(returnUrl(this.params()?.get('from')), { replaceUrl: true });
    });
  }
}

/** Only a page of this app, and never this page again. */
export function returnUrl(from: string | null | undefined): string {
  const url = (from ?? '').trim();
  if (!url.startsWith('/') || url.startsWith('//') || url.startsWith(MODULE_LOCKED_ROUTE)) return '/dashboard';
  return url;
}
