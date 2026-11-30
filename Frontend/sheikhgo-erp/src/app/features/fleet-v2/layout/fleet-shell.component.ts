import { ChangeDetectionStrategy, Component, ViewEncapsulation, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { TenantService } from '../core/tenant.service';
import { IconComponent } from '../shared/icon.component';
import { ToastHostComponent } from '../core/toast.service';
import { TopBarComponent } from './top-bar.component';

/**
 * Full-screen shell for /fleet-v2 (side rail + top bar from the design). Loads the scoped design
 * theme (.fx …) so none of it leaks into the classic ERP screens.
 */
@Component({
  selector: 'sg-fleet-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  encapsulation: ViewEncapsulation.None,
  host: { class: 'fx' },
  imports: [RouterOutlet, RouterLink, RouterLinkActive, IconComponent, TopBarComponent, ToastHostComponent],
  template: `
    <div class="fx-shell" [class.rail-open]="railOpen()">
      <nav class="fx-rail" aria-label="Main">
        <a class="logo" routerLink="/fleet-v2/vehicles" aria-label="SheikhGo Nexus home">SG</a>
        @for (item of nav; track item.label) {
          <a [routerLink]="item.link" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: false }"
             [attr.aria-label]="item.label" (click)="railOpen.set(false)">
            <sg-icon [name]="item.icon" [size]="20" />{{ item.short }}
          </a>
        }
        <span class="spacer"></span>
        <a routerLink="/vehicles" aria-label="Back to the classic ERP screens" title="Classic ERP"><sg-icon name="external" [size]="18" />Classic</a>
      </nav>
      <div class="fx-main">
        <sg-top-bar (menu)="railOpen.set(!railOpen())" />
        @if (tenant.needsCompanyPick()) {
          <main class="page-body">
            <div class="card card-pad pick">
              <h2>Pick a company</h2>
              <p class="muted">You are signed in as a platform user. Use the company button at the top left to choose which company's fleet to open.</p>
            </div>
          </main>
        } @else {
          <router-outlet />
        }
      </div>
    </div>
    <sg-toasts />
  `,
  styleUrl: './fleet-shell.component.scss',
})
export class FleetShellComponent {
  readonly tenant = inject(TenantService);
  railOpen = signal(false);

  constructor() {
    // "Open in new tab" from the company switcher lands here with ?tenant=<id>
    const route = inject(ActivatedRoute), router = inject(Router), ctx = inject(TenantContextService);
    const t = route.snapshot.queryParamMap.get('tenant');
    if (t && ctx.canUseSwitcher) {
      if (t === 'all') ctx.selectAll(); else if (Number(t) > 0) ctx.selectTenantById(Number(t));
      void router.navigate([], { queryParams: { tenant: null }, queryParamsHandling: 'merge', replaceUrl: true });
    }
  }

  /** Home/Trips/Fuel/Reports open the ERP's existing modules; Service is the redesigned maintenance section. */
  readonly nav = [
    { label: 'Home', short: 'Home', icon: 'home', link: '/dashboard' },
    { label: 'Vehicles', short: 'Vehicles', icon: 'truck', link: '/fleet-v2/vehicles' },
    { label: 'Drivers', short: 'Drivers', icon: 'user', link: '/fleet-v2/drivers' },
    { label: 'Assignments', short: 'Assign', icon: 'clipboard', link: '/fleet-v2/assignments' },
    { label: 'Trips', short: 'Trips', icon: 'route', link: '/trips' },
    { label: 'Service', short: 'Service', icon: 'wrench', link: '/fleet-v2/service' },
    { label: 'Fuel', short: 'Fuel', icon: 'fuel', link: '/fuel-logs' },
    { label: 'Reports', short: 'Reports', icon: 'chart', link: '/reports' },
  ];
}
