import { ChangeDetectionStrategy, Component, ElementRef, HostListener, computed, inject, output, signal, viewChild, AfterViewInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { FleetApi } from '../core/fleet-api.service';
import { TenantCard, TenantSwitcher } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { IconComponent } from '../shared/icon.component';

@Component({
  selector: 'sg-tenant-switcher',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [IconComponent, RouterLink],
  template: `
    <div class="dialog-scrim" (click)="closed.emit()"></div>
    <section class="sw" role="dialog" aria-modal="true" aria-label="Switch company">
      <div class="left">
        <div class="head">
          <div class="h-row">
            <h2>Switch company</h2>
            <span class="muted small">{{ data()?.companies?.length ?? 0 }} companies{{ data()?.isSuperAdmin ? ' · Super admin' : '' }}</span>
          </div>
          <label class="find">
            <sg-icon name="search" [size]="16" />
            <input #find aria-label="Search companies" placeholder="Search company, code or city…" (input)="term.set(find.value)" (keydown)="onListKey($event)" />
            <span class="kbd">Esc</span>
          </label>
        </div>

        @if ((data()?.companies?.length ?? 0) > 1) {
          <button type="button" class="all" (click)="sel.set('all')" [class.on]="sel() === 'all'">
            <span class="all-ico"><sg-icon name="grid" [size]="20" /></span>
            <span class="txt"><span class="t">All companies</span><span class="s">Combined live map and reports · read-only</span></span>
            <span class="cnt">{{ data()?.totalVehiclesAllCompanies }} vehicles</span>
          </button>
        }

        <div class="eyebrow pad">Your companies</div>
        <div class="list" role="listbox" aria-label="Companies">
          @for (c of filtered(); track c.id; let i = $index) {
            <button type="button" role="option" class="co" [attr.aria-selected]="sel() === c.id" [class.on]="sel() === c.id"
                    (click)="sel.set(c.id)" (dblclick)="go(c.id)">
              <span class="av" [style.background]="c.avatarColor">{{ c.initials }}</span>
              <span class="mid">
                <span class="nm"><span class="t">{{ c.name }}</span><span class="role">{{ c.role }}</span></span>
                <span class="bar" aria-hidden="true">
                  <span [style.width.%]="pct(c.counts.moving, c)" style="background:#16A34A"></span>
                  <span [style.width.%]="pct(c.counts.idle, c)" style="background:#F59E0B"></span>
                  <span [style.width.%]="pct(c.counts.parked, c)" style="background:#2563EB"></span>
                  <span [style.width.%]="pct(c.counts.offline, c)" style="background:#94A3B8"></span>
                </span>
                <span class="s">{{ c.counts.moving }} moving · {{ c.counts.idle }} idle · {{ c.counts.parked }} parked · {{ c.counts.offline }} offline</span>
              </span>
              <span class="n"><span class="num v">{{ c.counts.total }}</span><span class="s">vehicles</span></span>
              @if (c.isCurrent) { <sg-icon name="check" [size]="18" [stroke]="2.5" class="cur" role="img" aria-label="Current company" /> }
            </button>
          } @empty {
            <div class="empty">No company matches “{{ term() }}”.</div>
          }
        </div>
        <div class="foot">
          <a routerLink="/settings/companies" (click)="closed.emit()" class="strong">Manage companies</a>
          <span class="muted small">↑ ↓ to move · Enter to switch</span>
        </div>
      </div>

      <div class="right">
        @if (selected(); as s) {
          <div class="r-head">
            <span class="av lg" [style.background]="s.avatarColor">{{ s.initials }}</span>
            <span class="txt"><span class="t">{{ s.name }}</span><span class="s">{{ s.city }} · {{ s.plan }}</span></span>
          </div>
          <div class="stats">
            <div><b style="color:#15803D">{{ s.counts.moving }}</b><span>Moving</span></div>
            <div><b style="color:#B45309">{{ s.counts.idle }}</b><span>Idle</span></div>
            <div><b style="color:#1D4ED8">{{ s.counts.parked }}</b><span>Parked</span></div>
            <div><b style="color:#475569">{{ s.counts.offline }}</b><span>Offline</span></div>
          </div>
          <div class="eyebrow pad">Branches &amp; fleet groups</div>
          <div class="branches">
            @for (b of s.branches; track b.name) {
              <label class="br">
                <input type="checkbox" [checked]="isBranchOn(b.id)" [disabled]="b.id === null" (change)="toggleBranch(b.id)" />
                <span class="spacer">{{ b.name }}</span>
                <span class="muted num">{{ b.vehicles }}</span>
              </label>
            }
          </div>
          <div class="alerts muted">{{ s.alertsToday }} alerts today{{ s.serviceDue ? ' · ' + s.serviceDue + ' vehicle service due' : '' }}{{ s.offlineTrackers > 2 ? ' · ' + s.offlineTrackers + ' trackers offline' : '' }}</div>
          <div class="r-foot">
            <button type="button" class="btn primary lg grow" [disabled]="busy()" (click)="go(s.id)">Switch to {{ s.name }}</button>
            <a class="btn lg" [href]="newTabUrl(s.id)" target="_blank" rel="noopener">Open in new tab</a>
          </div>
        } @else if (sel() === 'all') {
          <div class="r-head">
            <span class="av lg" style="background:#0B7A70"><sg-icon name="grid" [size]="20" /></span>
            <span class="txt"><span class="t">All companies</span><span class="s">{{ data()?.companies?.length }} companies · read-only</span></span>
          </div>
          <div class="stats">
            <div><b style="color:#15803D">{{ sum('moving') }}</b><span>Moving</span></div>
            <div><b style="color:#B45309">{{ sum('idle') }}</b><span>Idle</span></div>
            <div><b style="color:#1D4ED8">{{ sum('parked') }}</b><span>Parked</span></div>
            <div><b style="color:#475569">{{ sum('offline') }}</b><span>Offline</span></div>
          </div>
          <p class="muted pad">Live map and reports across every company you can access. Editing is disabled in this view.</p>
          <div class="r-foot"><button type="button" class="btn primary lg grow" [disabled]="busy()" (click)="go(null)">View all companies</button></div>
        }
      </div>
    </section>
  `,
  styles: [`
    .sw { position: fixed; z-index: 951; left: 96px; top: 72px; width: 820px; max-width: calc(100vw - 112px); max-height: calc(100vh - 96px); background: #fff; border-radius: 16px;
          box-shadow: var(--shadow-dialog); overflow: hidden; display: flex; flex-wrap: wrap; }
    @media (max-width: 720px) { .sw { left: 8px; right: 8px; top: 72px; max-width: none; width: auto; overflow-y: auto; } }
    .left { flex: 1 1 420px; min-width: 0; border-right: 1px solid var(--sg-line); display: flex; flex-direction: column; }
    .right { flex: 1 1 320px; min-width: 0; background: var(--sg-surface-2); display: flex; flex-direction: column; }
    .head { padding: 16px 16px 12px; border-bottom: 1px solid var(--sg-line); }
    .h-row { display: flex; align-items: center; justify-content: space-between; margin-bottom: 10px; }
    h2 { margin: 0; font-size: 16px; font-weight: 700; }
    .small { font-size: 12px; }
    .find { display: flex; align-items: center; gap: 8px; height: 40px; padding: 0 12px; border: 2px solid var(--sg-primary); border-radius: 10px; color: var(--sg-muted); }
    .find input { border: 0; outline: none; flex: 1; font-size: 14px; min-width: 0; color: var(--sg-ink); }
    .kbd { font-size: 11px; font-weight: 600; border: 1px solid var(--sg-line-2); border-radius: 5px; padding: 1px 6px; }
    .all { margin: 10px 10px 0; padding: 12px; border-radius: 12px; border: 1px dashed var(--sg-dashed); background: var(--sg-surface-2); display: flex; align-items: center; gap: 12px; text-align: left; cursor: pointer; }
    .all.on { border-color: var(--sg-primary); border-style: solid; background: var(--sg-selected); }
    .all-ico { width: 38px; height: 38px; border-radius: 10px; background: var(--sg-primary-tint); color: var(--sg-primary); display: flex; align-items: center; justify-content: center; }
    .txt { flex: 1; display: flex; flex-direction: column; line-height: 1.3; }
    .t { font-size: 14px; font-weight: 700; } .s { font-size: 12px; color: var(--sg-muted); }
    .cnt { font-size: 12px; font-weight: 600; color: var(--sg-primary-dark); background: var(--sg-primary-tint); padding: 3px 8px; border-radius: 6px; }
    .pad { padding: 12px 16px 4px; }
    .list { padding: 0 10px 10px; display: flex; flex-direction: column; gap: 4px; overflow-y: auto; }
    .co { display: flex; align-items: center; gap: 12px; padding: 10px; border-radius: 12px; border: 1px solid transparent; background: #fff; text-align: left; cursor: pointer; }
    .co:hover { background: var(--sg-surface-2); }
    .co.on { border-color: var(--sg-primary); background: var(--sg-selected); }
    .av { width: 38px; height: 38px; border-radius: 10px; color: #fff; display: flex; align-items: center; justify-content: center; font-size: 13px; font-weight: 700; flex-shrink: 0; }
    .av.lg { width: 44px; height: 44px; border-radius: 11px; font-size: 15px; }
    .mid { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 5px; }
    .nm { display: flex; align-items: center; gap: 8px; }
    .role { font-size: 11px; font-weight: 600; color: var(--sg-ink-2); background: var(--sg-line-3); padding: 1px 6px; border-radius: 5px; }
    .bar { display: flex; height: 6px; border-radius: 3px; overflow: hidden; background: var(--sg-line); width: 100%; }
    .n { display: flex; flex-direction: column; align-items: flex-end; gap: 2px; } .n .v { font-size: 15px; font-weight: 700; }
    .cur { color: var(--sg-primary); }
    .foot { margin-top: auto; padding: 12px 16px; border-top: 1px solid var(--sg-line); display: flex; justify-content: space-between; align-items: center; font-size: 13px; }
    .strong { font-weight: 600; text-decoration: none; }
    .r-head { padding: 16px; border-bottom: 1px solid var(--sg-line); display: flex; align-items: center; gap: 12px; }
    .stats { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; padding: 14px 16px; }
    .stats div { background: #fff; border: 1px solid var(--sg-line); border-radius: 10px; padding: 8px; display: flex; flex-direction: column; }
    .stats b { font-size: 18px; } .stats span { font-size: 11px; color: var(--sg-muted); }
    .branches { padding: 8px 16px; display: flex; flex-direction: column; gap: 6px; }
    .br { display: flex; align-items: center; gap: 10px; padding: 9px 10px; background: #fff; border: 1px solid var(--sg-line); border-radius: 9px; font-size: 13px; }
    .br input { width: 16px; height: 16px; accent-color: var(--sg-primary); }
    .alerts { padding: 4px 16px 14px; font-size: 12px; }
    .r-foot { margin-top: auto; padding: 14px 16px; border-top: 1px solid var(--sg-line); display: flex; gap: 8px; }
    .grow { flex: 1; }
  `],
})
export class TenantSwitcherComponent implements AfterViewInit {
  private api = inject(FleetApi);
  private tenant = inject(TenantService);
  private toast = inject(ToastService);
  private router = inject(Router);
  private findEl = viewChild<ElementRef<HTMLInputElement>>('find');

  closed = output<void>();
  data = signal<TenantSwitcher | null>(null);
  term = signal('');
  sel = signal<number | 'all'>(0);
  branchSel = signal<Set<number>>(new Set());
  busy = signal(false);

  filtered = computed(() => {
    const t = this.term().trim().toLowerCase();
    const list = this.data()?.companies ?? [];
    return t ? list.filter((c) => [c.name, c.code, c.city].some((x) => x?.toLowerCase().includes(t))) : list;
  });
  selected = computed<TenantCard | undefined>(() => this.data()?.companies.find((c) => c.id === this.sel()));

  constructor() {
    this.api.tenants().subscribe((d) => {
      this.data.set(d);
      const cur = d.companies.find((c) => c.isCurrent) ?? d.companies[0];
      if (this.tenant.isAllCompanies()) this.sel.set('all');
      else if (cur) this.sel.set(cur.id);
      this.branchSel.set(new Set(this.tenant.branchIds()));
    });
  }

  ngAfterViewInit(): void { setTimeout(() => this.findEl()?.nativeElement.focus()); }

  pct(n: number, c: TenantCard): number { return c.counts.total ? Math.round((n / c.counts.total) * 100) : 0; }
  sum(k: 'moving' | 'idle' | 'parked' | 'offline'): number { return (this.data()?.companies ?? []).reduce((a, c) => a + c.counts[k], 0); }

  /** No branch ticked = all branches (stored as an empty filter). */
  isBranchOn(id: number | null): boolean { return id === null || this.branchSel().size === 0 || this.branchSel().has(id); }
  toggleBranch(id: number | null): void {
    if (id === null) return;
    const all = (this.selected()?.branches ?? []).map((b) => b.id).filter((x): x is number => x !== null);
    const cur = this.branchSel().size === 0 ? new Set(all) : new Set(this.branchSel());
    cur.has(id) ? cur.delete(id) : cur.add(id);
    this.branchSel.set(cur.size === all.length ? new Set() : cur);
  }

  newTabUrl(id: number): string { return `${location.origin}${this.router.url.split('?')[0]}?tenant=${id}`; }

  go(id: number | null): void {
    this.busy.set(true);
    const branches = id === null || id !== this.selected()?.id ? [] : [...this.branchSel()];
    this.tenant.switch(id, branches).subscribe({
      next: () => { this.toast.show(id === null ? 'Viewing all companies (read-only)' : `Switched to ${this.data()?.companies.find((c) => c.id === id)?.name}`); this.closed.emit(); },
      error: () => this.busy.set(false),
    });
  }

  @HostListener('document:keydown', ['$event'])
  onDocKey(e: KeyboardEvent): void { if (e.key === 'Escape') this.closed.emit(); }

  onListKey(e: KeyboardEvent): void {
    const ids: (number | 'all')[] = [...((this.data()?.companies.length ?? 0) > 1 && !this.term() ? ['all' as const] : []), ...this.filtered().map((c) => c.id)];
    if (!ids.length) return;
    const i = Math.max(0, ids.indexOf(this.sel()));
    if (e.key === 'ArrowDown') { e.preventDefault(); this.sel.set(ids[(i + 1) % ids.length]); }
    else if (e.key === 'ArrowUp') { e.preventDefault(); this.sel.set(ids[(i - 1 + ids.length) % ids.length]); }
    else if (e.key === 'Enter') { e.preventDefault(); const s = this.sel(); this.go(s === 'all' ? null : s); }
  }
}
