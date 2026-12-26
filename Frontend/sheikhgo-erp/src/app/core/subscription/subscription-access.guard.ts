import { inject } from '@angular/core';
import { ActivatedRouteSnapshot, CanActivateChildFn, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { AuthService } from '../services/auth.service';
import { EntitlementStore, MODULE_LOCKED_ROUTE, blockedLanding, isOpenWhileBlocked } from './entitlement.store';

/**
 * Runs for every page inside the signed-in shell.
 *  - A company with billing-only access reaches only the billing pages: whoever can settle the
 *    invoice lands on it, everybody else on the "account paused" notice.
 *  - A route that names its module (`data.subscriptionModule`) opens the locked-module page
 *    when the plan does not include it.
 * Platform staff are never held back by a company's status. A module the selected company is not
 * licensed for is the one exception: the API refuses it for staff too (402 MODULE_NOT_LICENSED),
 * so its pages could only show errors; staff get the locked-module page with a link to the
 * company's plan instead. This only chooses what to show; the API answers 402 for the same cases
 * whatever the client does.
 */
export const subscriptionAccessGuard: CanActivateChildFn = (
  route: ActivatedRouteSnapshot,
  state: RouterStateSnapshot
): Observable<boolean | UrlTree> | boolean => {
  const auth = inject(AuthService);
  if (!auth.isLoggedIn()) return true;

  const store = inject(EntitlementStore);
  const router = inject(Router);

  return store.ensureLoaded().pipe(
    map(entitlements => {
      // Not loaded (API unreachable): let the page open; its own calls will be answered by the API.
      if (!entitlements) return true;

      if (store.blocked() && !isOpenWhileBlocked(state.url)) {
        return router.parseUrl(blockedLanding(entitlements));
      }

      const module = moduleOf(route);
      if (module && !store.companyHasModule(module) && !isOpenWhileBlocked(state.url)) {
        return router.createUrlTree([MODULE_LOCKED_ROUTE], { queryParams: { module, from: state.url } });
      }
      return true;
    })
  );
};

/** The module the deepest route in the tree asks for, if any. */
export function moduleOf(route: ActivatedRouteSnapshot): string | null {
  let current: ActivatedRouteSnapshot | null = route;
  let found: string | null = null;
  while (current) {
    const code = current.data?.['subscriptionModule'];
    if (typeof code === 'string' && code) found = code;
    current = current.firstChild;
  }
  return found;
}
