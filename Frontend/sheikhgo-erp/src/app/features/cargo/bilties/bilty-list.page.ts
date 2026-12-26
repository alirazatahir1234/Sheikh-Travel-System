import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subject, catchError, debounceTime, distinctUntilChanged, forkJoin, map, of, startWith, switchMap } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { IconComponent } from '../../fleet-v2/shared/icon.component';
import { CargoApi } from '../core/cargo-api.service';
import { dayMonth, kg, money, packs, whenWords } from '../core/cargo-format';
import { cargoProducts } from '../core/cargo-products';
import { BiltyListItem, BiltyPage, BiltyStatus, BiltySummary, CARGO_PERMISSIONS, TERMS } from '../core/cargo.models';
import { BiltyStatusComponent, CargoHeaderComponent } from '../shared/cargo-ui';

const PAGE_SIZE = 25;
type Filter = 'all' | BiltyStatus;
const FILTERS: { key: Filter; label: string; count: (s: BiltySummary) => number }[] = [
  { key: 'all', label: 'All', count: (s) => s.all },
  { key: 'Waiting', label: 'Waiting', count: (s) => s.waiting },
  { key: 'OnTheWay', label: 'On the way', count: (s) => s.onTheWay },
  { key: 'Delivered', label: 'Delivered', count: (s) => s.delivered },
  { key: 'Cancelled', label: 'Cancelled', count: (s) => s.cancelled },
];

interface Query { filter: Filter; search: string; page: number; }

/** Every bilty of the last days, and older ones still on their way. The address keeps the filter, so Back returns to it. */
@Component({
  selector: 'cg-bilty-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, IconComponent, CargoHeaderComponent, BiltyStatusComponent],
  template: `
    <cg-header title="Bilties" [sub]="window()">
      @if (canLoad) { <a class="btn" routerLink="/cargo/load"><sg-icon name="truck" [size]="16" />Load a vehicle</a> }
      @if (canMake) { <a class="btn primary" routerLink="/cargo/new"><sg-icon name="plus" [size]="16" />New bilty</a> }
    </cg-header>
    <main class="page-body">
      <div class="tools">
        <div class="chips" role="group" aria-label="Status">
          @for (f of filters(); track f.key) {
            <button type="button" class="chip" [attr.aria-pressed]="q().filter === f.key" (click)="go({ filter: f.key, page: 1 })">
              {{ f.label }} @if (f.n != null) { <span class="n">{{ f.n }}</span> }
            </button>
          }
        </div>
        <label class="search"><sg-icon name="search" [size]="16" />
          <input type="search" aria-label="Search bilties" placeholder="Bilty number, name, city or vehicle" [value]="q().search" (input)="typed.next($any($event.target).value)" /></label>
      </div>

      <section class="card list" [attr.aria-busy]="loading()">
        @if (error(); as e) {
          <div class="empty" role="alert"><p>{{ e }}</p><button type="button" class="btn" (click)="retry.next()">Try again</button></div>
        } @else if (page(); as p) {
          @if (p.items.length) {
            <table class="tbl">
              <thead><tr><th scope="col">Bilty</th><th scope="col">Route</th><th scope="col">Sender and receiver</th><th scope="col">Goods</th>
                <th scope="col">Status</th><th scope="col">Vehicle</th><th scope="col" class="r">Freight</th></tr></thead>
              <tbody>
                @for (b of p.items; track b.id) {
                  <tr>
                    <th scope="row" class="c-no"><a class="strong" [routerLink]="['/cargo', b.id]">{{ b.biltyNo }}</a><div class="sub">{{ day(b.createdAt) }}</div></th>
                    <td class="c-route"><div class="b">{{ b.originCity }} to {{ b.destinationCity }}</div><div class="sub">{{ whereTo(b) }}</div></td>
                    <td class="c-people"><div>{{ b.senderName }}</div><div class="sub">{{ b.receiverName }}</div></td>
                    <td class="c-goods"><div>{{ packs(b.packageCount, b.packing) }}</div><div class="sub">{{ kg(b.weightKg) }}</div></td>
                    <td class="c-status"><cg-status [status]="b.status" /></td>
                    <td class="c-vehicle">
                      @if (b.vehiclePlate) { <span class="b nowrap">{{ b.vehiclePlate }}</span> }
                      @else if (b.status === 'Waiting' && canLoad) { <a class="load" [routerLink]="['/cargo/load']" [queryParams]="{ bilty: b.id }">Load</a> }
                    </td>
                    <td class="c-freight r"><div class="b num nowrap">{{ money(b.freight, b.currencyCode) }}</div><div class="sub">{{ terms[b.paymentTerm].label }}</div></td>
                  </tr>
                }
              </tbody>
            </table>
            @if (p.totalCount > p.items.length) {
              <nav class="pages" aria-label="Pages">
                <span class="muted num">{{ range(p) }}</span>
                <button type="button" class="btn md" [disabled]="p.page <= 1" (click)="go({ page: p.page - 1 })">Previous</button>
                <button type="button" class="btn md" [disabled]="p.page * p.pageSize >= p.totalCount" (click)="go({ page: p.page + 1 })">Next</button>
              </nav>
            }
          } @else {
            <div class="empty">
              @if (q().search) { No bilty matches this search. Check the number, or show all bilties. }
              @else if (q().filter !== 'all') { No bilties here now. }
              @else { No bilties yet. The first one takes about a minute. }
            </div>
          }
        } @else {
          <div class="empty">Loading bilties…</div>
        }
      </section>
    </main>`,
  styles: [`
    .tools { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 12px; }
    .chips { display: flex; flex-wrap: wrap; gap: 8px; }
    .chip { height: 36px; padding: 0 14px; font-size: 13px; }
    .search { flex: 0 1 360px; min-width: 0; height: 40px; }
    .list { overflow-x: auto; }
    .tbl { min-width: 880px; }
    tbody th { text-transform: none; letter-spacing: 0; background: transparent; border-bottom: 1px solid var(--sg-line-3); padding: 12px; font-size: 13px; font-weight: 400; color: var(--sg-ink); }
    .b { font-weight: 600; }
    .r { text-align: right !important; }
    .nowrap { white-space: nowrap; }
    .load { min-height: 36px; display: inline-flex; align-items: center; font-weight: 600; }
    .pages { display: flex; align-items: center; justify-content: flex-end; gap: 8px; padding: 12px 16px; }
    .pages .muted { margin-right: 8px; font-size: 13px; }
    .empty p { margin: 0 0 12px; }
    @media (max-width: 720px) {
      .search { flex: 1 1 100%; height: 44px; }
      .tbl { min-width: 0; display: block; }
      thead { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
      tbody { display: block; }
      tr { display: grid; grid-template-columns: 1fr auto; gap: 8px 12px; padding: 14px; border-bottom: 1px solid var(--sg-line-3); }
      tbody th, td { display: block; padding: 0 !important; border: 0 !important; }
      .c-status, .c-vehicle, .c-freight { text-align: right; justify-self: end; }
      .c-no { order: 1; } .c-status { order: 2; } .c-route { order: 3; } .c-vehicle { order: 4; } .c-people { order: 5; grid-column: 1 / -1; } .c-goods { order: 6; } .c-freight { order: 7; }
      .load { min-height: 44px; }
    }
  `],
})
export class BiltyListPage {
  private readonly api = inject(CargoApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly destroy = inject(DestroyRef);
  private readonly auth = inject(AuthService);
  private readonly tracked = cargoProducts().tracked;
  readonly canMake = this.auth.hasPermission(CARGO_PERMISSIONS.manage);
  readonly canLoad = this.auth.hasPermission(CARGO_PERMISSIONS.loads);

  readonly terms = TERMS;
  readonly packs = packs; readonly kg = kg; readonly money = money;
  readonly day = (iso: string) => dayMonth(iso);
  readonly typed = new Subject<string>();
  readonly retry = new Subject<void>();
  readonly page = signal<BiltyPage | null>(null);
  readonly summary = signal<BiltySummary | null>(null);
  readonly error = signal<string | null>(null);
  readonly loading = signal(true);

  private readonly query$ = this.route.queryParamMap.pipe(map((p): Query => ({
    filter: FILTERS.find((f) => f.key === p.get('status'))?.key ?? 'all',
    search: p.get('search') ?? '',
    page: Math.max(1, Number(p.get('page')) || 1),
  })));
  readonly q = toSignal(this.query$, { requireSync: true });
  readonly window = computed(() => (this.q().search ? 'Search looks at every date' : this.summary() ? `Last ${this.summary()!.days} days` : ' '));
  /** The counters come from the server for the whole window; a search is not counted, so they are hidden then. */
  readonly filters = computed(() => {
    const s = this.q().search ? null : this.summary();
    return FILTERS.filter((f) => f.key !== 'Cancelled' || this.q().filter === 'Cancelled' || (s?.cancelled ?? 0) > 0)
      .map((f) => ({ key: f.key, label: f.label, n: s ? f.count(s) : null }));
  });

  constructor() {
    this.typed.pipe(map((t) => t.trim()), debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroy))
      .subscribe((search) => this.go({ search, page: 1 }));

    this.query$.pipe(
      switchMap((q) => this.retry.pipe(startWith(undefined), map(() => q))),
      switchMap((q) => {
        this.loading.set(true);
        return forkJoin({
          page: this.api.bilties({ status: q.filter === 'all' ? null : q.filter, search: q.search, page: q.page, pageSize: PAGE_SIZE }),
          summary: this.api.summary(),
        }).pipe(
          map((r) => ({ ...r, error: null as string | null })),
          catchError((e) => of({ page: null, summary: null, error: apiErrorMessage(e, 'The bilties could not be loaded.') })),
        );
      }),
      takeUntilDestroyed(this.destroy),
    ).subscribe((r) => {
      this.loading.set(false);
      this.error.set(r.error);
      if (r.page) this.page.set(r.page);
      if (r.summary) this.summary.set(r.summary);
    });
  }

  go(change: Partial<Query>): void {
    const next = { ...this.q(), ...change };
    void this.router.navigate([], {
      relativeTo: this.route, replaceUrl: change.search !== undefined,
      queryParams: { status: next.filter === 'all' ? null : next.filter, search: next.search || null, page: next.page > 1 ? next.page : null },
    });
  }

  whereTo(b: BiltyListItem): string {
    switch (b.status) {
      case 'Waiting': return `Waiting at ${b.currentPlace}`;
      case 'OnTheWay': return !this.tracked() ? `Loaded on ${b.vehiclePlate ?? 'a vehicle'}` : b.expectedAt ? `Expected ${whenWords(b.expectedAt)}` : b.hasLeft ? 'No arrival time yet' : 'Loaded, not left yet';
      case 'Delivered': return b.deliveredAt ? `Delivered ${whenWords(b.deliveredAt)}` : 'Delivered';
      default: return 'Cancelled';
    }
  }

  range(p: BiltyPage): string {
    const from = (p.page - 1) * p.pageSize + 1;
    return `${from} to ${from + p.items.length - 1} of ${p.totalCount}`;
  }
}
