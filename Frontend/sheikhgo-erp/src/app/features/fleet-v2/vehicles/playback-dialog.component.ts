import { AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, HostListener, OnDestroy, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { FleetApi } from '../core/fleet-api.service';
import { fmtDate, fromLocalInput, toLocalInput } from '../core/format';
import { RoutePoint, VehicleLive } from '../core/models';
import { GoogleMapsLoaderService } from '../../../core/services/google-maps-loader.service';
import { environment } from '../../../../environments/environment';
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
      @if (mapError()) { <div class="pmap-err" role="alert">{{ mapError() }}</div> }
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
    .pmap-err { margin: 0 16px; padding: 10px 14px; background: var(--bad-bg); color: var(--bad-fg); border: 1px solid var(--bad-line); border-radius: 10px; font-size: 12.5px; font-weight: 600; line-height: 1.45; }
  `],
  providers: [],
})
export class PlaybackDialogComponent implements AfterViewInit, OnDestroy {
  private api = inject(FleetApi);
  private loader = inject(GoogleMapsLoaderService);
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

  private map?: google.maps.Map;
  mapError = signal<string | null>(null);
  private line?: google.maps.Polyline;
  private marker?: google.maps.marker.AdvancedMarkerElement;
  private timer?: ReturnType<typeof setInterval>;

  time = (iso: string) => fmtDate(iso, 'd MMM, h:mm a');

  async ngAfterViewInit(): Promise<void> {
    const ok = await this.loader.load();
    if (!ok || this.loader.authFailed) { this.mapError.set(this.loader.failureMessage || 'Google Maps failed to load.'); return; }
    await this.loader.importLibrary('maps');
    await this.loader.importLibrary('marker');
    const v = this.vehicle();
    this.map = new google.maps.Map(this.el().nativeElement, {
      center: { lat: v.lat ?? 31.5, lng: v.lng ?? 74.3 },
      zoom: 12,
      maxZoom: 20,
      backgroundColor: '#EEF2F1',
      disableDefaultUI: true,
      zoomControl: true,
      clickableIcons: false,
      mapId: (environment as { googleMapsMapId?: string }).googleMapsMapId?.trim() || 'DEMO_MAP_ID',
    });
    this.load();
  }

  ngOnDestroy(): void { this.stop(); if (this.marker) this.marker.map = null; this.line?.setMap(null); this.map = undefined; }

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
    this.line?.setMap(null);
    if (this.marker) this.marker.map = null;
    const path = this.pts().map((p) => ({ lat: p.lat, lng: p.lng }));
    if (!path.length) return;
    this.line = new google.maps.Polyline({ map: this.map, path, strokeColor: '#0B7A70', strokeWeight: 4, strokeOpacity: 0.85 });
    this.marker = new google.maps.marker.AdvancedMarkerElement({ map: this.map, position: path[0], content: this.dot() });
    const bounds = new google.maps.LatLngBounds();
    for (const p of path) bounds.extend(p);
    this.map.fitBounds(bounds, 30);
  }

  private dot(): HTMLElement {
    const el = document.createElement('div');
    el.style.cssText = 'width:16px;height:16px;border-radius:50%;background:#0E3D3A;border:3px solid #fff;box-shadow:0 2px 6px rgba(12,42,39,.35);transform:translateY(50%)';
    return el;
  }

  seek(i: number): void {
    this.idx.set(i);
    const p = this.pts()[i];
    if (p && this.marker) this.marker.position = { lat: p.lat, lng: p.lng };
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
