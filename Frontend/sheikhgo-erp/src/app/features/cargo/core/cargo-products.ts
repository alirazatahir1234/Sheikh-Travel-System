import { Signal, computed, effect, inject, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { EntitlementStore } from '../../../core/subscription/entitlement.store';

/**
 * What the selected company has next to Cargo. Without GPS nobody knows where a vehicle is: no map, distance or arrival
 * time. Without Fleet the company writes its vehicles down on the cargo pages. Read it in a constructor or a field.
 */
export function cargoProducts(): { tracked: Signal<boolean>; ownVehicles: Signal<boolean> } {
  const store = inject(EntitlementStore);
  return { tracked: computed(() => store.companyHasModule('GPS')), ownVehicles: computed(() => !store.companyHasModule('FLEET')) };
}

/** Goes back to the bilties when the selected company has no use for this page, also after the company was changed in the header. */
export function onlyWhen(allowed: Signal<boolean>): void {
  const store = inject(EntitlementStore), router = inject(Router);
  effect(() => { if (store.loaded() && !allowed()) untracked(() => void router.navigate(['/cargo'], { replaceUrl: true })); });
}
