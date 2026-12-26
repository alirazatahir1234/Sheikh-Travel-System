import { ChangeDetectionStrategy, Component, ViewEncapsulation, inject } from '@angular/core';
import { ActivatedRoute, Router, RouterOutlet } from '@angular/router';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { ToastHostComponent } from '../core/toast.service';
import { TenantService } from '../core/tenant.service';

/**
 * Hosts the fleet screens (Vehicles, Drivers, Assignments) inside the ERP layout: the ERP's sidebar and
 * header stay, and this only adds the scoped design theme (.fx …), the toasts and the company-pick notice.
 */
@Component({
  selector: 'sg-fleet-host',
  changeDetection: ChangeDetectionStrategy.OnPush,
  encapsulation: ViewEncapsulation.None,
  host: { class: 'fx' },
  imports: [RouterOutlet, ToastHostComponent],
  template: `
    @if (tenant.needsCompanyPick()) {
      <main class="page-body">
        <div class="card card-pad pick">
          <h2>Pick a company</h2>
          <p class="muted">You are signed in as a platform user. Choose a company in the header to open its {{ opens }}.</p>
        </div>
      </main>
    } @else {
      <router-outlet />
    }
    <sg-toasts />
  `,
  styleUrl: './fleet-host.component.scss',
})
export class FleetHostComponent {
  readonly tenant = inject(TenantService);
  /** What the pages under this host show; the cargo routes say "bilties". */
  readonly opens: string = inject(ActivatedRoute).snapshot.data['opens'] ?? 'fleet';

  constructor() {
    // A link for one company carries ?tenantId=<id> (platform admin → company → Vehicles / Drivers, as the old
    // lists took it) or ?tenant=<id|all> (the earlier preview's "open in new tab").
    const route = inject(ActivatedRoute), router = inject(Router), ctx = inject(TenantContextService);
    const q = route.snapshot.queryParamMap;
    const t = q.get('tenantId') ?? q.get('tenant');
    if (t && ctx.canUseSwitcher) {
      if (t === 'all') ctx.selectAll(); else if (Number(t) > 0) ctx.selectTenantById(Number(t));
      void router.navigate([], { relativeTo: route, queryParams: { tenant: null, tenantId: null }, queryParamsHandling: 'merge', replaceUrl: true });
    }
  }
}
