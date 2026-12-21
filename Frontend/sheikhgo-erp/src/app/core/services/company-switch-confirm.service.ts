import { Injectable } from '@angular/core';
import { Router } from '@angular/router';
import { UiConfirmService } from '../../shared/components/ui/confirm-dialog/ui-confirm.service';
import { TenantContextService } from './tenant-context.service';

/**
 * Navigates to a page that works on one company. When the header shows a different company (or All),
 * asks first; otherwise navigates silently. The target page's own ?tenantId handling still applies.
 */
@Injectable({ providedIn: 'root' })
export class CompanySwitchConfirmService {
  constructor(
    private router: Router,
    private confirm: UiConfirmService,
    private tenantContext: TenantContextService
  ) {}

  /**
   * Navigate to `commands` for the given company. If the header already shows that company,
   * navigate immediately. Otherwise ask with a confirmation dialog.
   *
   * @param company  The target company `{ id, name }`.
   * @param commands Router commands, e.g. `['/users']`.
   * @param extras   Extra query params merged with `tenantId`.
   */
  async openIn(
    company: { id: number; name: string },
    commands: any[],
    extras?: Record<string, string | number>
  ): Promise<void> {
    const headerTenantId = this.tenantContext.currentTenantId;
    const alreadySelected = headerTenantId === company.id && !this.tenantContext.isAllCompanies;

    if (!alreadySelected) {
      const yes = await this.confirm.open({
        variant: 'info',
        title: `Switch to ${company.name}?`,
        message:
          'This page works on one company. The header will switch to ' +
          company.name +
          ' for every page until you change it.',
        confirmText: 'Switch and open',
        cancelText: 'Stay here'
      });
      if (!yes) return;
    }

    const queryParams = { tenantId: company.id, ...extras };
    const navigated = await this.router.navigate(commands, { queryParams });

    // Switch the header only after navigation succeeds, to avoid rebuilding the page being left.
    if (navigated && this.tenantContext.currentTenantId !== company.id) {
      this.tenantContext.selectTenantById(company.id);
    }
  }
}
