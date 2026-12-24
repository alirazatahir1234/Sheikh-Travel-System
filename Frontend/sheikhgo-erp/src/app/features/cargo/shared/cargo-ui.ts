import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { IconComponent } from '../../fleet-v2/shared/icon.component';
import { cargoProducts } from '../core/cargo-products';
import { BILTY_STATUS, BiltyStatus } from '../core/cargo.models';

/** Title, a short line under it, the page's buttons and the tabs. The live map needs GPS; the company's own vehicles are for one without Fleet. */
@Component({
  selector: 'cg-header',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterLinkActive],
  template: `
    <div class="page-head">
      <div class="row">
        <div>
          <div class="crumb">Cargo</div>
          <h1>{{ title() }}</h1>
          @if (sub()) { <div class="muted">{{ sub() }}</div> }
        </div>
        <div class="actions" [class.beside]="beside()"><ng-content /></div>
      </div>
      <nav class="tabs" aria-label="Cargo sections">
        <a routerLink="/cargo" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }" ariaCurrentWhenActive="page">Bilties</a>
        @if (products.ownVehicles()) { <a routerLink="/cargo/vehicles" routerLinkActive="active" ariaCurrentWhenActive="page">Vehicles</a> }
        @if (products.tracked()) { <a routerLink="/cargo/live" routerLinkActive="active" ariaCurrentWhenActive="page">Live map</a> }
      </nav>
    </div>`,
  styles: ['@media (max-width: 640px) { .page-head .actions.beside { width: auto; } }'],
})
export class CargoHeaderComponent {
  readonly products = cargoProducts();
  title = input.required<string>();
  sub = input('');
  /** One short button: on a phone it stays beside the title. */
  beside = input(false);
}

/** The thin bar of the step-by-step pages: what is being done, and Close. */
@Component({
  selector: 'cg-task-bar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, IconComponent],
  template: `<div class="bar"><h1>{{ title() }}</h1><span class="spacer"></span><a class="btn ghost" routerLink="/cargo"><sg-icon name="close" [size]="16" />Close</a></div>`,
  styles: [`
    .bar { padding: 14px 24px; background: var(--sg-surface); border-bottom: 1px solid var(--sg-line); display: flex; align-items: center; gap: 12px; }
    h1 { margin: 0; font-size: 18px; font-weight: 700; }
    @media (max-width: 640px) { .bar { padding: 10px 14px; } }
  `],
})
export class CargoTaskBarComponent { title = input.required<string>(); }

@Component({
  selector: 'cg-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="pill" [class]="m().cls"><span class="dot" aria-hidden="true"></span>{{ m().label }}</span>`,
  styles: ['.info { background: #DBEAFE; color: #1E40AF; }'],
})
export class BiltyStatusComponent {
  status = input.required<BiltyStatus>();
  m = computed(() => BILTY_STATUS[this.status()]);
}
