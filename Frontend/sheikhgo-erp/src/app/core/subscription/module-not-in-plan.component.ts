import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../services/auth.service';
import { BILLING_ROUTE, EntitlementStore } from './entitlement.store';
import { formatDay } from './subscription.util';

/** The names the product uses for these modules; any other code is turned into readable words. */
const MODULE_NAMES: Record<string, string> = {
  GPS: 'GPS tracking',
  FLEET: 'Fleet management',
  TRAVEL_AGENCY: 'TravelNexus',
  CARGO_CLEARANCE: 'Cargo & Customs'
};

/** "CRM", "TRAVEL_AGENCY" → "Crm", "Travel agency": a readable name when only the code is known. */
function readable(code: string): string {
  const text = code.replace(/[_-]+/g, ' ').trim().toLowerCase();
  return text ? text[0].toUpperCase() + text.slice(1) : 'This module';
}

/** The name shown for a module code. */
export function moduleDisplayName(code: string | null | undefined): string {
  const key = (code ?? '').trim().toUpperCase();
  return MODULE_NAMES[key] ?? readable(key);
}

/** Where SheikhGo staff change what a company's plan includes. Needs `Platform.Subscriptions.View`. */
export function companyPlanRoute(tenantId: number): (string | number)[] {
  return ['/platform/subscriptions', tenantId, 'entitlements'];
}

/**
 * The one "not in the plan" message, shown by the locked-module page and by a module's own page
 * when the API answers 402 MODULE_NOT_LICENSED. The next step depends on who is looking:
 *  - SheikhGo staff: the selected company's plan (Subscriptions → Entitlements)
 *  - whoever handles the company's billing: the upgrade request on the billing page
 *  - everybody else: ask their administrator
 * It only explains; the API refuses the module whatever the client shows.
 */
@Component({
  selector: 'sgs-module-not-in-plan',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="sgs sgs-page" style="max-width:560px;margin:48px auto">
      <div class="sgs-card" style="text-align:center;padding:32px" role="status">
        <div style="font-size:28px" aria-hidden="true">🔒</div>
        <h1 class="sgs-title" style="margin:8px 0">{{ heading() }}</h1>
        <p class="sgs-muted">{{ note() }}</p>
        @if (store.readOnly() && suspendsOn()) {
          <p class="sgs-warn-text">Your account is read-only at the moment; service is suspended on {{ suspendsOn() }} unless the open invoice is paid.</p>
        }
        <div class="sgs-actions" style="justify-content:center;margin-top:16px">
          @if (!store.loaded()) {
            <!-- Who is looking is not known yet (the entitlement is loading): no next step is guessed. -->
          } @else if (staff()) {
            @if (planRoute(); as route) {
              <a class="sgs-btn primary" [routerLink]="route">Open this company's plan</a>
            } @else {
              <span class="sgs-muted">Ask a SheikhGo subscriptions administrator to add it to this company's plan.</span>
            }
          } @else if (store.isBillingUser()) {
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
export class ModuleNotInPlanComponent {
  readonly store = inject(EntitlementStore);
  private readonly auth = inject(AuthService);

  /** The module code the API or the route guard refused, e.g. `TRAVEL_AGENCY`. */
  readonly module = input.required<string>();

  readonly billingRoute = BILLING_ROUTE;
  readonly staff = computed(() => this.store.isPlatformStaff());
  readonly heading = computed(() => {
    const name = moduleDisplayName(this.module());
    const plan = this.store.entitlements()?.planName;
    if (!plan) return `${name} isn't included in the current plan`;
    // A read-only account has every module but the core ones held back, whatever the plan
    // includes: say what is certain, the line below it says why and until when.
    if (this.store.readOnly()) return `${name} isn't available while your account is read-only`;
    return `${name} isn't included in ${this.staff() ? "this company's" : 'your'} ${plan} plan`;
  });
  readonly note = computed(() => {
    if (!this.store.loaded()) return 'No data is affected.';
    if (this.store.readOnly()) return 'Your data is not affected.';
    return this.staff()
      ? "The company's data is not affected. The module opens as soon as its plan includes it."
      : 'Your data is not affected. The module opens as soon as your plan includes it.';
  });
  readonly suspendsOn = computed(() => {
    const on = this.store.entitlements()?.suspendsOn;
    return on ? formatDay(on, true) : '';
  });

  /** The selected company's plan screen, for staff who may open the Subscriptions pages. */
  readonly planRoute = computed(() => {
    const tenantId = this.store.entitlements()?.tenantId;
    if (!tenantId || !this.auth.hasPermission('Platform.Subscriptions.View')) return null;
    return companyPlanRoute(tenantId);
  });
}
