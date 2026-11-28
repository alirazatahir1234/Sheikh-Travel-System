import { Directive, TemplateRef, ViewContainerRef, effect, inject, input } from '@angular/core';
import { EntitlementStore } from './entitlement.store';

/**
 * Renders its template only when the company's subscription includes the module:
 * `<a *sgHasModule="'CRM'" routerLink="/customers">Customers</a>`.
 * Hides UI only; the API answers 402 MODULE_NOT_LICENSED for the same module.
 */
@Directive({
  selector: '[sgHasModule]',
  standalone: true
})
export class HasModuleDirective {
  private readonly store = inject(EntitlementStore);
  private readonly tpl = inject(TemplateRef<unknown>);
  private readonly vcr = inject(ViewContainerRef);

  readonly sgHasModule = input.required<string>();

  private rendered = false;

  constructor() {
    effect(() => {
      // Read the entitlement signal so a plan change re-evaluates the template.
      this.store.entitlements();
      const allowed = this.store.hasModule(this.sgHasModule());
      if (allowed && !this.rendered) {
        this.vcr.createEmbeddedView(this.tpl);
        this.rendered = true;
      } else if (!allowed && this.rendered) {
        this.vcr.clear();
        this.rendered = false;
      }
    });
  }
}
