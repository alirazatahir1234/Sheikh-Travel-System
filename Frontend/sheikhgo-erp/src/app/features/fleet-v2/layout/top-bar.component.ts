import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, HostListener, computed, effect, inject, output, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { Subject, debounceTime, distinctUntilChanged, filter, interval, startWith, switchMap } from 'rxjs';
import { activeTimeZone } from '../../../core/utils/zoned-time.util';
import { FleetApi } from '../core/fleet-api.service';
import { GlobalSearchHit, ShellStatus } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { IconComponent } from '../shared/icon.component';
import { TenantSwitcherComponent } from './tenant-switcher.component';

@Component({
  selector: 'sg-top-bar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [IconComponent, TenantSwitcherComponent, RouterLink],
  template: `
    <header class="bar">
      <button type="button" class="menu btn icon" aria-label="Open menu" (click)="menu.emit()"><sg-icon name="menu" /></button>
      <button type="button" class="co" (click)="switcherOpen.set(true)"
              [attr.aria-label]="'Switch company — current: ' + (s()?.tenantName ?? '')" aria-haspopup="dialog">
        <span class="co-av" [style.background]="s()?.tenantColor ?? '#0E3D3A'">{{ s()?.tenantInitials ?? '··' }}</span>
        <span class="co-txt">
          <span class="co-name">{{ s()?.tenantName ?? 'Loading…' }}</span>
          <span class="co-sub"><span class="live-dot"></span>{{ liveText() }}</span>
        </span>
        <sg-icon name="updown" [size]="16" />
      </button>

      <div class="gsearch" role="combobox" [attr.aria-expanded]="hits().length > 0" aria-haspopup="listbox">
        <label class="search-box">
          <sg-icon name="search" [size]="16" />
          <input #q aria-label="Search vehicles, drivers, IMEI or plate" placeholder="Search plate, driver, IMEI, SIM…"
                 (input)="term$.next(q.value)" (keydown)="onSearchKey($event)" (blur)="closeSoon()" />
          <span class="kbd">⌘K</span>
        </label>
        @if (hits().length) {
          <ul class="hits" role="listbox" aria-label="Search results">
            @for (h of hits(); track h.kind + h.id; let i = $index) {
              <li role="option" [attr.aria-selected]="i === active()">
                <a [routerLink]="h.route" (mousedown)="$event.preventDefault()" (click)="pick(h)" [class.on]="i === active()">
                  <sg-icon [name]="h.kind === 'vehicle' ? 'truck' : 'user'" [size]="16" />
                  <span class="h-t">{{ h.title }}</span><span class="h-s">{{ h.subtitle }}</span>
                </a>
              </li>
            }
          </ul>
        }
      </div>

      <div class="spacer"></div>

      <span class="live-pill" [class.down]="!traccarUp()">
        <span class="dot"></span>{{ traccarUp() ? 'Live · Traccar connected' : 'Live feed reconnecting…' }}
      </span>
      <span class="clock">
        <span class="time num">{{ time() }}</span>
        <span class="tz">{{ s()?.timeZoneLabel ?? '' }}</span>
      </span>
      <a class="btn icon bell" routerLink="/fleet-v2/alerts" [attr.aria-label]="'Alerts, ' + (s()?.unreadAlerts ?? 0) + ' new'">
        <sg-icon name="bell" />
        @if ((s()?.unreadAlerts ?? 0) > 0) { <span class="badge">{{ s()!.unreadAlerts > 99 ? '99+' : s()!.unreadAlerts }}</span> }
      </a>
      <a class="btn icon help" href="https://sheikhgo.com/help" target="_blank" rel="noopener" aria-label="Help"><sg-icon name="help" /></a>
      <span class="me">
        <span class="avatar">{{ s()?.userInitials ?? '' }}</span>
        <span class="me-txt"><span class="me-n">{{ s()?.userName }}</span><span class="me-r">{{ s()?.userRole }}</span></span>
      </span>
    </header>
    @if (switcherOpen()) { <sg-tenant-switcher (closed)="switcherOpen.set(false)" /> }
  `,
  styles: [`
    .bar { height: 64px; display: flex; align-items: center; gap: 14px; padding: 0 20px; background: #fff; border-bottom: 1px solid var(--sg-line); position: sticky; top: 0; z-index: 40; }
    .menu { display: none; }
    .co { display: flex; align-items: center; gap: 10px; padding: 6px 10px 6px 6px; border: 1px solid var(--sg-line-2); border-radius: 10px; background: var(--sg-surface-2);
          min-width: 230px; flex-shrink: 0; cursor: pointer; text-align: left; color: var(--sg-ink); }
    .co:hover { border-color: var(--sg-primary); }
    .co-av { width: 36px; height: 36px; border-radius: 8px; color: #fff; display: flex; align-items: center; justify-content: center; font-weight: 700; font-size: 13px; }
    .co-txt { display: flex; flex-direction: column; line-height: 1.25; flex: 1; }
    .co-name { font-size: 14px; font-weight: 600; }
    .co-sub { font-size: 12px; color: var(--sg-muted); display: flex; align-items: center; gap: 5px; }
    .live-dot { width: 7px; height: 7px; border-radius: 50%; background: #16A34A; }
    .gsearch { position: relative; flex: 1 1 260px; max-width: 460px; }
    .search-box { display: flex; align-items: center; gap: 8px; height: 40px; padding: 0 12px; border: 1px solid var(--sg-line); border-radius: 10px; background: var(--sg-bg); color: var(--sg-muted); }
    .search-box:focus-within { border-color: var(--sg-primary); background: #fff; }
    .search-box input { border: 0; background: transparent; outline: none; flex: 1; font-size: 14px; color: var(--sg-ink); min-width: 0; }
    .kbd { font-size: 11px; font-weight: 600; color: var(--sg-muted); border: 1px solid var(--sg-line-2); border-radius: 5px; padding: 1px 6px; background: #fff; }
    .hits { position: absolute; top: 46px; left: 0; right: 0; margin: 0; padding: 6px; list-style: none; background: #fff; border: 1px solid var(--sg-line); border-radius: 12px; box-shadow: var(--shadow-pop); z-index: 60; }
    .hits a { display: flex; align-items: center; gap: 10px; padding: 9px 10px; border-radius: 8px; text-decoration: none; color: var(--sg-ink); }
    .hits a.on, .hits a:hover { background: var(--sg-selected); }
    .h-t { font-weight: 700; font-size: 13px; }
    .h-s { font-size: 12px; color: var(--sg-muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .live-pill { display: flex; align-items: center; gap: 7px; height: 30px; padding: 0 11px; border-radius: 999px; background: var(--sg-primary-tint); color: var(--sg-primary-dark); font-size: 12px; font-weight: 600; white-space: nowrap; }
    .live-pill .dot { width: 8px; height: 8px; border-radius: 50%; background: #16A34A; box-shadow: 0 0 0 3px #BBF7D0; }
    .live-pill.down { background: var(--warn-bg); color: var(--warn-fg); }
    .live-pill.down .dot { background: #F59E0B; box-shadow: 0 0 0 3px #FDE68A; }
    .clock { display: flex; flex-direction: column; align-items: flex-end; line-height: 1.2; white-space: nowrap; }
    .time { font-size: 14px; font-weight: 700; }
    .tz { font-size: 11px; color: var(--sg-muted); }
    .bell { position: relative; color: var(--sg-ink); }
    .badge { position: absolute; top: -5px; right: -5px; min-width: 18px; height: 18px; padding: 0 4px; border-radius: 9px; background: #B91C1C; color: #fff;
             font-size: 10px; font-weight: 700; display: flex; align-items: center; justify-content: center; }
    .me { display: flex; align-items: center; gap: 10px; padding-left: 16px; border-left: 1px solid var(--sg-line); white-space: nowrap; }
    .me .avatar { background: var(--sg-primary); }
    .me-txt { display: flex; flex-direction: column; line-height: 1.25; }
    .me-n { font-size: 13px; font-weight: 600; } .me-r { font-size: 11px; color: var(--sg-muted); }
    @media (max-width: 1180px) { .clock, .me-txt { display: none; } }
    @media (max-width: 900px) { .live-pill { display: none; } .co { min-width: 0; } .co-txt { display: none; } }
    @media (max-width: 720px) { .menu { display: inline-flex; } .bar { padding: 0 10px; gap: 8px; } .me, .help, .kbd, .spacer { display: none; } .gsearch { flex: 1 1 0; min-width: 0; } .hits { position: fixed; left: 8px; right: 8px; top: 60px; } }
  `],
})
export class TopBarComponent {
  private api = inject(FleetApi);
  private tenant = inject(TenantService);
  private router = inject(Router);
  private destroy = inject(DestroyRef);
  private qInput = viewChild<ElementRef<HTMLInputElement>>('q');

  menu = output<void>();
  s = signal<ShellStatus | null>(null);
  switcherOpen = signal(false);
  hits = signal<GlobalSearchHit[]>([]);
  active = signal(0);
  time = signal(this.clock());
  term$ = new Subject<string>();

  traccarUp = computed(() => this.s()?.traccarConnected ?? true);
  liveText = computed(() => {
    const s = this.s();
    if (!s) return '…';
    const c = s.counts;
    const live = c.moving + c.idle + c.parked;
    return `${live} of ${c.total} live${s.branchLabel ? ' · ' + s.branchLabel : ''}`;
  });

  constructor() {
    // status refresh: on load, on company switch, every 60 s
    effect(() => {
      this.tenant.version();
      this.api.shell().subscribe({ next: (x) => this.s.set(x), error: () => void 0 });
    });
    interval(60_000).pipe(takeUntilDestroyed(this.destroy)).subscribe(() => this.api.shell().subscribe({ next: (x) => this.s.set(x), error: () => void 0 }));
    interval(15_000).pipe(startWith(0), takeUntilDestroyed(this.destroy)).subscribe(() => this.time.set(this.clock()));
    this.term$.pipe(debounceTime(200), distinctUntilChanged(), filter(() => true),
      switchMap((t) => (t.trim().length < 2 ? [[]] : this.api.search(t.trim()))), takeUntilDestroyed(this.destroy))
      .subscribe((h) => { this.hits.set(h as GlobalSearchHit[]); this.active.set(0); });
  }

  private clock(): string {
    return new Intl.DateTimeFormat('en-US', { hour: 'numeric', minute: '2-digit', timeZone: this.s?.()?.timeZoneId ?? activeTimeZone() }).format(new Date());
  }

  @HostListener('document:keydown', ['$event'])
  onKey(e: KeyboardEvent): void {
    if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); this.qInput()?.nativeElement.focus(); }
  }

  onSearchKey(e: KeyboardEvent): void {
    const n = this.hits().length;
    if (e.key === 'ArrowDown' && n) { e.preventDefault(); this.active.set((this.active() + 1) % n); }
    else if (e.key === 'ArrowUp' && n) { e.preventDefault(); this.active.set((this.active() - 1 + n) % n); }
    else if (e.key === 'Enter' && n) { e.preventDefault(); this.pick(this.hits()[this.active()]); }
    else if (e.key === 'Escape') { this.hits.set([]); (e.target as HTMLInputElement).blur(); }
  }

  pick(h: GlobalSearchHit): void {
    this.hits.set([]);
    const el = this.qInput()?.nativeElement; if (el) { el.value = ''; el.blur(); }
    void this.router.navigateByUrl(h.route);
  }

  closeSoon(): void { setTimeout(() => this.hits.set([]), 150); }
}
