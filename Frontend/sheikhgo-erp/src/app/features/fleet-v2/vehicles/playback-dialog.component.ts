import { AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, HostListener, OnDestroy, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import * as L from 'leaflet';
import { FleetApi } from '../core/fleet-api.service';
import { fmtDate, fromLocalInput, toLocalInput } from '../core/format';
import { RoutePoint, VehicleLive } from '../core/models';
import { FLEET_MAP_TILES } from '../shared/fleet-map';
import { IconComponent } from '../shared/icon.component';

/** Route playback for one vehicle (Traccar /reports/route). Also used inline on the vehicle profile "Live & history" tab. */
@Component({
  selector: 'sg-playback-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [IconComponent, DecimalPipe],
  template: `
    @if (!inline()) { <div class="dialog-scrim" (click)="closed.emit()"></div> }
    <section [class.dialog]="!inline()" [class.inline]="inline()" role="dialog" [attr.aria-modal]="!inline()" [attr.aria-label]="'Playback ' + vehicle().plate">
      @if (!inline()) {
        <div class="dl-head"><h2 class="spacer">Playback · {{ vehicle().plate }}</h2><button type="button" class="close-x" aria-label="Close" (click)="closed.emit()">×</button></div>
      }
      <div class="range">
        <label class="field">From<input type="datetime-local" [value]="fromLocal()" (change)="fromLocal.set($any($event.target).value)" /></label>
        <label class="field">To<input type="datetime-local" [value]="toLocal()" (change)="toLocal.set($any($event.target).value)" /></label>
        <button type="button" class="btn primary" (click)="load()" [disabled]="loading()">{{ loading() ? 'Loading…' : 'Load route' }}</button>
      </div>
      <div #map class="pmap"></div>
      <div class="bar">
        <button type="button" class="btn icon" [attr.aria-label]="playing() ? 'Pause' : 'Play'" (click)="toggle()" [disabled]="pts().length < 2">
          <sg-icon [name]="playing() ? 'pause' : 'play'" /></button>
        <input type="range" min="0" [max]="Math.max(0, pts().length - 1)" [value]="idx()" (input)="seek(+$any($event.target).value)" aria-label="Playback position" class="spacer" />
        <select class="select sm" aria-label="Playback speed" (change)="rate.set(+$any($event.target).value)">
          <option value="1">1×</option><option value="4" selected>4×</option><option value="16">16×</option>
        </select>
      </div>
      <div class="info muted">
        @if (cur(); as p) { {{ time(p.atUtc) }} · <b class="num">{{ p.speedKmh | number: '1.0-0' }} km/h</b> · ignition {{ p.ignition === false ? 'off' : 'on' }} · {{ pts().length }} points }
        @else if (!loading()) { No positions in this range. }
      </div>
    </section>
  `,
  styles: [`
    .dialog { width: min(920px, calc(100vw - 32px)); top: 6vh; max-height: 88vh; }
    .inline { display: block; }
    .range { display: flex; flex-wrap: wrap; gap: 10px; align-items: flex-end; padding: 12px 16px; }
    .pmap { height: 420px; margin: 0 16px; border-radius: 12px; overflow: hidden; border: 1px solid var(--sg-line); }
    .inline .pmap { margin: 0; }
    .inline .range, .inline .bar, .inline .info { padding-left: 0; padding-right: 0; }
    .bar { display: flex; align-items: center; gap: 10px; padding: 12px 16px 4px; }
    input[type=range] { accent-color: var(--sg-primary); }
    .info { padding: 0 16px 16px; font-size: 13px; }
  `],
  providers: [],
})
export class PlaybackDialogComponent implements AfterViewInit, OnDestroy {
  private api = inject(FleetApi);
  private tiles = inject(FLEET_MAP_TILES);
  private el = viewChild.required<ElementRef<HTMLDivElement>>('map');
  readonly Math = Math;

  vehicle = input.required<VehicleLive>();
  inline = input(false);
  closed = output<void>();

  fromLocal = signal(toLocalInput(new Date(new Date().setHours(0, 0, 0, 0)).toISOString()));
  toLocal = signal(toLocalInput(new Date().toISOString()));
  pts = signal<RoutePoint[]>([]);
  idx = signal(0);
  playing = signal(false);
  rate = signal(4);
  loading = signal(false);
  cur = computed(() => this.pts()[this.idx()]);

  private map?: L.Map;
  private line?: L.Polyline;
  private marker?: L.CircleMarker;
  private timer?: ReturnType<typeof setInterval>;

  time = (iso: string) => fmtDate(iso, 'd MMM, h:mm a');

  ngAfterViewInit(): void {
    this.map = L.map(this.el().nativeElement, { zoomControl: true });
    L.tileLayer(this.tiles.street, { maxZoom: 19, attribution: this.tiles.attribution }).addTo(this.map);
    const v = this.vehicle();
    this.map.setView([v.lat ?? 31.5, v.lng ?? 74.3], 12);
    this.load();
  }

  ngOnDestroy(): void { this.stop(); this.map?.remove(); }

  @HostListener('document:keydown.escape') esc(): void { if (!this.inline()) this.closed.emit(); }

  load(): void {
    this.stop();
    this.loading.set(true);
    this.api.vehicleRoute(this.vehicle().id, fromLocalInput(this.fromLocal()), fromLocalInput(this.toLocal())).subscribe({
      next: (p) => { this.loading.set(false); this.pts.set(p); this.idx.set(0); this.draw(); },
      error: () => this.loading.set(false),
    });
  }

  private draw(): void {
    if (!this.map) return;
    this.line?.remove(); this.marker?.remove();
    const latlngs = this.pts().map((p) => [p.lat, p.lng] as L.LatLngTuple);
    if (!latlngs.length) return;
    this.line = L.polyline(latlngs, { color: '#0B7A70', weight: 4, opacity: 0.85 }).addTo(this.map);
    this.marker = L.circleMarker(latlngs[0], { radius: 8, color: '#fff', weight: 3, fillColor: '#0E3D3A', fillOpacity: 1 }).addTo(this.map);
    this.map.fitBounds(this.line.getBounds(), { padding: [30, 30] });
  }

  seek(i: number): void {
    this.idx.set(i);
    const p = this.pts()[i];
    if (p) this.marker?.setLatLng([p.lat, p.lng]);
  }

  toggle(): void { this.playing() ? this.stop() : this.play(); }

  private play(): void {
    if (this.idx() >= this.pts().length - 1) this.seek(0);
    this.playing.set(true);
    this.timer = setInterval(() => {
      const next = this.idx() + 1;
      if (next >= this.pts().length) { this.stop(); return; }
      this.seek(next);
    }, Math.max(30, 400 / this.rate()));
  }

  private stop(): void { this.playing.set(false); if (this.timer) clearInterval(this.timer); this.timer = undefined; }
}
