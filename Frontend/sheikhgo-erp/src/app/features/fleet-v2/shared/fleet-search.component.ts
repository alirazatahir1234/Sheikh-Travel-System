import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, HostListener, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { Subject, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { GlobalSearchHit } from '../core/models';
import { IconComponent } from './icon.component';

/** Plate, driver, IMEI or SIM search (it was in fleet-v2's own top bar); ⌘K / Ctrl+K focuses it. */
@Component({
  selector: 'sg-fleet-search',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [IconComponent, RouterLink],
  template: `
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
  `,
  styles: [`
    :host { display: block; flex: 1 1 260px; min-width: 200px; max-width: 360px; }
    .gsearch { position: relative; }
    .search-box { display: flex; align-items: center; gap: 8px; height: 38px; padding: 0 12px; border: 1px solid var(--sg-line); border-radius: 10px; background: var(--sg-bg); color: var(--sg-muted); }
    .search-box:focus-within { border-color: var(--sg-primary); background: #fff; }
    .search-box input { border: 0; background: transparent; outline: none; flex: 1; font-size: 14px; color: var(--sg-ink); min-width: 0; }
    .kbd { font-size: 11px; font-weight: 600; color: var(--sg-muted); border: 1px solid var(--sg-line-2); border-radius: 5px; padding: 1px 6px; background: #fff; }
    .hits { position: absolute; top: 44px; left: 0; right: 0; min-width: 280px; margin: 0; padding: 6px; list-style: none; background: #fff; border: 1px solid var(--sg-line); border-radius: 12px; box-shadow: var(--shadow-pop); z-index: 60; }
    .hits a { display: flex; align-items: center; gap: 10px; padding: 9px 10px; border-radius: 8px; text-decoration: none; color: var(--sg-ink); }
    .hits a.on, .hits a:hover { background: var(--sg-selected); }
    .h-t { font-weight: 700; font-size: 13px; }
    .h-s { font-size: 12px; color: var(--sg-muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    @media (max-width: 720px) { :host { max-width: none; flex-basis: 100%; } .kbd { display: none; } }
  `],
})
export class FleetSearchComponent {
  private api = inject(FleetApi);
  private router = inject(Router);
  private qInput = viewChild<ElementRef<HTMLInputElement>>('q');

  hits = signal<GlobalSearchHit[]>([]);
  active = signal(0);
  term$ = new Subject<string>();

  constructor() {
    this.term$.pipe(debounceTime(200), distinctUntilChanged(),
      switchMap((t) => (t.trim().length < 2 ? of([] as GlobalSearchHit[]) : this.api.search(t.trim()))), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe((h) => { this.hits.set(h); this.active.set(0); });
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
