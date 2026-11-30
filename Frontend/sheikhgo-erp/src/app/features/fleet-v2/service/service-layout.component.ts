import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { TenantService } from '../core/tenant.service';
import { SectionHeaderComponent, SectionTab } from '../shared/ui';

/** Fleet v2 · Service: header and tabs around the maintenance screens (design screens 1, 4, 5). */
@Component({
  selector: 'sg-service-layout',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, RouterLink, SectionHeaderComponent],
  template: `
    <sg-section-header crumb="Fleet / Service" title="Maintenance" [tabs]="tabs">
      <a class="btn" routerLink="/fleet-v2/service/requests" [queryParams]="{ new: 1 }">Report issue</a>
      @if (canManageWo) { <a class="btn primary" routerLink="/fleet-v2/service/requests" [queryParams]="{ new: 1 }">+ Work order</a> }
    </sg-section-header>
    <router-outlet />
  `,
})
export class ServiceLayoutComponent {
  private readonly auth = inject(AuthService);
  readonly tenant = inject(TenantService);
  readonly canManageWo = this.auth.hasPermission('Maintenance.WorkOrder.Manage');
  readonly tabs: SectionTab[] = [
    { label: 'Overview', link: '/fleet-v2/service', exact: true },
    { label: 'Work orders', link: '/fleet-v2/service/work-orders' },
    { label: 'Requests', link: '/fleet-v2/service/requests' },
    { label: 'Schedules', link: '/fleet-v2/service/programs' },
    { label: 'AI predictions', link: '/fleet-v2/service/predictions' },
    { label: 'Settings', link: '/fleet-v2/service/settings' },
  ];
}
