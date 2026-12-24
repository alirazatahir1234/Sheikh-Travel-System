import { inject } from '@angular/core';
import { CanActivateFn, Router, UrlTree } from '@angular/router';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { productHome } from '../navigation/product-home';
import { AuthService } from '../services/auth.service';
import { EntitlementStore } from '../subscription/entitlement.store';

/**
 * `/dashboard` is the GPS & Fleet home. A company that bought TravelNexus or Cargo without GPS is taken
 * to the home of the product it has. Listed before permissionGuard on the route, so its answer counts
 * first: a travel user does not need the fleet dashboard's permission to land somewhere.
 */
export const productHomeGuard: CanActivateFn = (): Observable<boolean | UrlTree> => {
  const auth = inject(AuthService);
  const store = inject(EntitlementStore);
  const router = inject(Router);

  return store.ensureLoaded().pipe(
    map(entitlements => {
      // Not loaded (API unreachable): the page opens as before, the API answers for itself.
      const home = entitlements ? productHome(entitlements.modules, code => auth.hasPermission(code)) : null;
      return home ? router.parseUrl(home) : true;
    })
  );
};
