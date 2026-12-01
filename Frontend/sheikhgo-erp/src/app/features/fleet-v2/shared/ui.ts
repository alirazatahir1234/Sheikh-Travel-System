import { ChangeDetectionStrategy, Component, HostListener, computed, input, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { STATUS, sinceLabel } from '../core/format';
import { LiveStatus, VehicleLive } from '../core/models';

export interface SectionTab { label: string; link: string; exact?: boolean; badge?: number | null; }

/** Breadcrumb + title + actions + tab strip (Vehicles / Drivers / Assignments headers). */
@Component({
  selector: 'sg-section-header',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterLinkActive],
  template: `
    <div class="page-head">
      <div class="row">
        <div>
          <div class="crumb">{{ crumb() }}</div>
          <h1>{{ title() }}</h1>
        </div>
        <div class="actions"><ng-content /></div>
      </div>
      <nav class="tabs" [attr.aria-label]="title() + ' sections'">
        @for (t of tabs(); track t.link) {
          <a [routerLink]="t.link" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: t.exact ?? false }" ariaCurrentWhenActive="page">
            {{ t.label }} @if (t.badge) { <span class="badge">{{ t.badge }}</span> }
          </a>
        }
      </nav>
    </div>`,
})
export class SectionHeaderComponent {
  crumb = input.required<string>();
  title = input.required<string>();
  tabs = input<SectionTab[]>([]);
}

/** Modal dialog with scrim, Esc to close, focus stays inside via native dialog semantics. */
@Component({
  selector: 'sg-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="dialog-scrim" (click)="closed.emit()"></div>
    <section class="dialog" role="dialog" aria-modal="true" [attr.aria-label]="title()" [style.width]="width()">
      <div class="dl-head"><h2 class="spacer">{{ title() }}</h2><button type="button" class="close-x" aria-label="Close" (click)="closed.emit()">×</button></div>
      <div class="dl-body"><ng-content /></div>
      <div class="dl-foot"><ng-content select="[foot]" /></div>
    </section>`,
})
export class DialogComponent {
  title = input.required<string>();
  width = input('min(560px, calc(100vw - 32px))');
  closed = output<void>();
  @HostListener('document:keydown.escape') esc(): void { this.closed.emit(); }
}

@Component({
  selector: 'sg-status-pill',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="pill" [style.background]="m().bg" [style.color]="m().fg"><span class="dot"></span>{{ label() ?? m().label }}</span>`,
})
export class StatusPillComponent {
  status = input.required<LiveStatus>();
  label = input<string | null>(null);
  m = computed(() => STATUS[this.status()]);
}

/** "Parked 12 min" chip in the status tint. */
@Component({
  selector: 'sg-since',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="pill sq" [style.background]="m().bg" [style.color]="m().fg">{{ text() }}</span>`,
})
export class SinceChipComponent {
  v = input.required<VehicleLive>();
  tick = input(0);
  m = computed(() => STATUS[this.v().status]);
  text = computed(() => { this.tick(); return sinceLabel(this.v()); });
}

@Component({
  selector: 'sg-truck-tile',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="tile" [style.background]="bg()" [style.color]="fg()" [style.width.px]="size()" [style.height.px]="size()">
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" aria-hidden="true">
      <path d="M3 7h11v9H3zM14 10h4l3 3v3h-7"/><circle cx="7" cy="17" r="2"/><circle cx="17" cy="17" r="2"/></svg></span>`,
  styles: [':host{display:inline-flex}.tile{border-radius:9px;display:flex;align-items:center;justify-content:center;flex-shrink:0}'],
})
export class TruckTileComponent {
  status = input<LiveStatus | null>(null);
  size = input(34);
  bg = computed(() => (this.status() ? STATUS[this.status()!].bg : '#EEF2F1'));
  fg = computed(() => (this.status() ? STATUS[this.status()!].fg : '#33433F'));
}
