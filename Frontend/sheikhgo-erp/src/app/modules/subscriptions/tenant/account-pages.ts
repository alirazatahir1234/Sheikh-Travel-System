import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { map } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import { BILLING_ROUTE, EntitlementStore } from '../../../core/subscription/entitlement.store';
import { formatDay, statusToken } from '../../../core/subscription/subscription.util';

/** "CRM", "TRAVEL_AGENCY" → "Crm", "Travel agency": a readable name when only the code is known. */
function readable(code: string): string {
  const text = code.replace(/[_-]+/g, ' ').trim().toLowerCase();
  return text ? text[0].toUpperCase() + text.slice(1) : 'This module';
}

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

/** The route guard's and the API's "not in your plan" page. The company's data is not affected. */
@Component({
  selector: 'app-module-locked-page',
  standalone: true,
  imports: [RouterLink],
  template: `
    <div class="sgs sgs-page" style="max-width:560px;margin:48px auto">
      <div class="sgs-card" style="text-align:center;padding:32px">
        <div style="font-size:28px" aria-hidden="true">🔒</div>
        <h1 class="sgs-title" style="margin:8px 0">{{ moduleName() }} isn't included in your {{ planName() }} plan</h1>
        <p class="sgs-muted">Your data is not affected. The module opens as soon as your plan includes it.</p>
        @if (store.readOnly() && suspendsOn()) {
          <p class="sgs-warn-text">Your account is read-only at the moment; service is suspended on {{ suspendsOn() }} unless the open invoice is paid.</p>
        }
        <div class="sgs-actions" style="justify-content:center;margin-top:16px">
          @if (store.isBillingUser()) {
            <a class="sgs-btn primary" [routerLink]="billingRoute" [queryParams]="{ request: module() }">Request upgrade</a>
          } @else {
            <span class="sgs-muted">Ask your administrator to request an upgrade.</span>
          }
          <a class="sgs-btn" routerLink="/dashboard">Back to dashboard</a>
        </div>
      </div>
    </div>
  `
})
export class ModuleLockedPage {
  readonly store = inject(EntitlementStore);
  private readonly route = inject(ActivatedRoute);

  readonly billingRoute = BILLING_ROUTE;
  readonly module = toSignal(this.route.queryParamMap.pipe(map(p => p.get('module') ?? '')), { initialValue: '' });
  readonly moduleName = computed(() => readable(this.module()));
  readonly planName = computed(() => this.store.entitlements()?.planName ?? 'current');
  readonly suspendsOn = computed(() => {
    const on = this.store.entitlements()?.suspendsOn;
    return on ? formatDay(on, true) : '';
  });
}
