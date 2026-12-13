import { CommonModule, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import {
  AfterViewInit,
  Component,
  ElementRef,
  NgZone,
  OnDestroy,
  OnInit,
  ViewChild,
  computed,
  inject,
  signal,
} from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { AppConfigService } from '../../core/services/app-config.service';
import { GoogleMapsLoaderService } from '../../core/services/google-maps-loader.service';

/** One fix of a shared trip, as the API sends it. */
interface SharedPoint {
  timestamp: string;
  latitude: number;
  longitude: number;
  speedKmh: number;
  heading?: number | null;
  ignition?: boolean | null;
  address?: string | null;
}

interface SharedStop {
  startTime: string;
  endTime: string;
  latitude: number;
  longitude: number;
  address?: string | null;
  durationMinutes: number;
}

interface SharedEvent {
  time: string;
  type: string;
  label?: string | null;
  address?: string | null;
  speedKmh?: number | null;
}

interface SharedTrip {
  vehicleName?: string | null;
  plateNumber?: string | null;
  from: string;
  to: string;
  expiresAt: string;
  route: SharedPoint[];
  playback: SharedPoint[];
  stops: SharedStop[];
  events: SharedEvent[];
  summary?: { distanceKm: number; drivingMinutes: number; maxSpeedKmh: number } | null;
}

/** Same bands as the mobile playback (playback_activity.dart). */
const OVERSPEED_KMH = 90;
const SLOW_KMH = 20;
const STANDING_KMH = 3;

function activityColor(p: SharedPoint): string {
  if (p.speedKmh >= OVERSPEED_KMH) return '#DC2626';
  if (p.speedKmh >= SLOW_KMH) return '#16A34A';
  if (p.speedKmh >= STANDING_KMH) return '#F59E0B';
  return p.ignition ? '#EA580C' : '#94A3B8';
}

/**
 * Public, read-only trip playback opened from a "Share trip link" in the app.
 * No login: the signed token in the URL is the only access, and it expires.
 */
@Component({
  selector: 'app-trip-share-page',
  standalone: true,
  imports: [CommonModule, DatePipe, DecimalPipe],
  template: `
    <div class="page">
      <header class="bar">
        <div class="brand">SheikhGo · Trip playback</div>
        @if (trip(); as t) {
          <div class="who">
            <strong>{{ t.vehicleName || 'Vehicle' }}</strong>
            @if (t.plateNumber) { <span>{{ t.plateNumber }}</span> }
          </div>
          <div class="when">
            {{ t.from | date: 'd MMM, h:mm a' }} → {{ t.to | date: 'h:mm a' }}
            <span class="exp">Link valid until {{ t.expiresAt | date: 'd MMM, h:mm a' }}</span>
          </div>
        }
      </header>

      @if (loading()) {
        <p class="state">Loading trip…</p>
      } @else if (error()) {
        <p class="state error">{{ error() }}</p>
      } @else {
        <div class="body">
          <div class="map-wrap">
            <div #mapEl class="map" role="region" aria-label="Trip map"></div>
            @if (mapError()) { <p class="map-error">{{ mapError() }}</p> }
            <div class="legend">
              <span><i style="background:#16A34A"></i>Normal</span>
              <span><i style="background:#F59E0B"></i>Slow</span>
              <span><i style="background:#DC2626"></i>Overspeed</span>
              <span><i style="background:#EA580C"></i>Idle</span>
            </div>
          </div>

          <aside class="panel">
            @if (trip(); as t) {
              <div class="kpis">
                <div><b>{{ (t.summary?.distanceKm ?? 0) | number: '1.1-1' }} km</b><small>Distance</small></div>
                <div><b>{{ t.summary?.drivingMinutes ?? 0 }} min</b><small>Driving</small></div>
                <div><b>{{ maxSpeed() | number: '1.0-0' }} km/h</b><small>Max speed</small></div>
                <div><b>{{ t.stops.length }}</b><small>Stops</small></div>
              </div>

              @if (current(); as c) {
                <div class="now">
                  <b>{{ c.speedKmh | number: '1.0-0' }} km/h · {{ c.timestamp | date: 'h:mm:ss a' }}</b>
                  <span>{{ c.ignition === false ? 'Ignition off' : c.ignition ? 'Ignition on' : '' }}{{ c.address ? ' · ' + c.address : '' }}</span>
                </div>
              }

              <div class="scrub">
                <button type="button" class="play" (click)="togglePlay()" [attr.aria-label]="playing() ? 'Pause' : 'Play'">
                  {{ playing() ? '❚❚' : '▶' }}
                </button>
                <input type="range" min="0" [max]="maxIndex()" [value]="index()"
                       aria-label="Trip position" (input)="seek(+$any($event.target).value)" />
                <button type="button" class="speed" (click)="cycleSpeed()" aria-label="Playback speed">{{ rate() }}×</button>
              </div>

              <h2>Events</h2>
              @if (!t.events.length && !t.stops.length) {
                <p class="muted">No events on this trip.</p>
              }
              <ul class="events">
                @for (e of timeline(); track $index) {
                  <li>
                    <button type="button" (click)="seekTime(e.time)">
                      <span class="dot" [style.background]="e.color"></span>
                      <span class="txt"><b>{{ e.title }}</b><small>{{ e.time | date: 'h:mm a' }}{{ e.place ? ' · ' + e.place : '' }}</small></span>
                    </button>
                  </li>
                }
              </ul>
            }
          </aside>
        </div>
      }
    </div>
  `,
  styles: [`
    :host { display: block; }
    .page { min-height: 100vh; display: flex; flex-direction: column; background: #f4f6f5; font-family: Inter, system-ui, sans-serif; color: #0f172a; }
    .bar { display: flex; flex-wrap: wrap; gap: 6px 18px; align-items: baseline; padding: 14px 20px; background: #fff; border-bottom: 1px solid #e2e8f0; }
    .brand { font-weight: 800; color: #0e4b52; }
    .who strong { margin-right: 8px; }
    .who span, .when { color: #475569; font-size: 13px; }
    .exp { display: inline-block; margin-left: 8px; color: #64748b; font-size: 12px; }
    .state { padding: 40px 20px; text-align: center; color: #475569; }
    .state.error { color: #b91c1c; font-weight: 600; }
    .body { flex: 1; display: flex; flex-wrap: wrap; min-height: 0; }
    .map-wrap { position: relative; flex: 999 1 560px; min-width: 0; min-height: 360px; }
    .map { position: absolute; inset: 0; }
    .map-error { position: absolute; inset: 0; display: flex; align-items: center; justify-content: center; color: #475569; padding: 20px; text-align: center; }
    .legend { position: absolute; left: 12px; top: 12px; display: flex; flex-wrap: wrap; gap: 6px; }
    .legend span { background: #fff; border-radius: 999px; padding: 4px 9px; font-size: 11px; font-weight: 600; color: #334155; box-shadow: 0 2px 8px rgba(15,23,42,.12); }
    .legend i { display: inline-block; width: 8px; height: 8px; border-radius: 50%; margin-right: 5px; }
    .panel { flex: 1 1 340px; max-width: 100%; background: #fff; padding: 16px; box-sizing: border-box; overflow: auto; }
    .kpis { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; margin-bottom: 12px; }
    .kpis b { display: block; font-size: 15px; }
    .kpis small, .muted { color: #64748b; font-size: 11px; }
    .now { background: #0f172a; color: #fff; border-radius: 12px; padding: 10px 12px; margin-bottom: 12px; display: flex; flex-direction: column; gap: 2px; }
    .now span { color: #cbd5e1; font-size: 12px; }
    .scrub { display: flex; align-items: center; gap: 10px; margin-bottom: 16px; }
    .scrub input { flex: 1; accent-color: #0e4b52; min-height: 44px; }
    .play { width: 48px; height: 48px; border-radius: 50%; border: none; background: #0e4b52; color: #fff; font-size: 16px; cursor: pointer; }
    .speed { min-width: 48px; height: 44px; border-radius: 12px; border: 1px solid #cbd5e1; background: #fff; font-weight: 800; cursor: pointer; }
    h2 { font-size: 14px; margin: 0 0 8px; }
    .events { list-style: none; margin: 0; padding: 0; }
    .events button { width: 100%; display: flex; gap: 10px; align-items: flex-start; text-align: left; background: none; border: none; border-bottom: 1px solid #edf0ee; padding: 10px 0; cursor: pointer; min-height: 44px; }
    .dot { width: 10px; height: 10px; border-radius: 50%; margin-top: 4px; flex: 0 0 auto; }
    .txt { display: flex; flex-direction: column; gap: 2px; }
    .txt small { color: #64748b; }
    @media (max-width: 600px) { .kpis { grid-template-columns: repeat(2, minmax(0, 1fr)); } .map-wrap { min-height: 52vh; } }
  `],
})
export class TripSharePage implements OnInit, AfterViewInit, OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  private readonly appConfig = inject(AppConfigService);
  private readonly mapsLoader = inject(GoogleMapsLoaderService);
  private readonly zone = inject(NgZone);

  @ViewChild('mapEl') private mapEl?: ElementRef<HTMLDivElement>;

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly mapError = signal<string | null>(null);
  readonly trip = signal<SharedTrip | null>(null);
  readonly index = signal(0);
  readonly playing = signal(false);
  readonly rate = signal(4);

  readonly points = computed(() => {
    const t = this.trip();
    return t ? (t.playback.length ? t.playback : t.route) : [];
  });
  readonly maxIndex = computed(() => Math.max(0, this.points().length - 1));
  readonly current = computed(() => this.points()[this.index()] ?? null);
  readonly maxSpeed = computed(() =>
    this.trip()?.summary?.maxSpeedKmh ?? Math.max(0, ...this.points().map(p => p.speedKmh)));
  readonly timeline = computed(() => {
    const t = this.trip();
    if (!t) return [];
    const items = [
      ...t.events.map(e => ({
        time: e.time,
        title: e.label || e.type,
        place: e.address ?? '',
        color: /overspeed|sos|panic/i.test(`${e.type} ${e.label}`) ? '#DC2626'
          : /harsh/i.test(`${e.type} ${e.label}`) ? '#B45309' : '#334155',
      })),
      ...t.stops.map(s => ({
        time: s.startTime,
        title: `Stopped ${s.durationMinutes} min`,
        place: s.address ?? '',
        color: '#0E4B52',
      })),
    ];
    return items.sort((a, b) => a.time.localeCompare(b.time));
  });

  private map?: google.maps.Map;
  private marker?: google.maps.Marker;
  private timer?: ReturnType<typeof setInterval>;
  private viewReady = false;

  ngOnInit(): void {
    const token = this.route.snapshot.paramMap.get('token');
    if (!token) {
      this.error.set('This trip link is invalid.');
      this.loading.set(false);
      return;
    }
    this.http
      .get<{ success?: boolean; data?: SharedTrip } | SharedTrip>(
        `${this.appConfig.apiUrl}/gps/trip-share/${encodeURIComponent(token)}`)
      .subscribe({
        next: res => {
          const trip = (res as { data?: SharedTrip }).data ?? (res as SharedTrip);
          this.trip.set(trip);
          this.loading.set(false);
          // The map element only exists once loading is false.
          setTimeout(() => void this.drawMap());
        },
        error: () => {
          this.error.set('This trip link is invalid or has expired. Ask for a new one.');
          this.loading.set(false);
        },
      });
  }

  ngAfterViewInit(): void {
    this.viewReady = true;
  }

  ngOnDestroy(): void {
    this.stop();
  }

  togglePlay(): void {
    if (this.playing()) {
      this.stop();
      return;
    }
    if (this.index() >= this.maxIndex()) this.seek(0);
    this.playing.set(true);
    // Step through fixes in real time × rate, outside Angular, at 10 Hz.
    this.zone.runOutsideAngular(() => {
      let carry = 0;
      this.timer = setInterval(() => {
        const pts = this.points();
        const i = this.index();
        if (i >= pts.length - 1) {
          this.zone.run(() => this.stop());
          return;
        }
        carry += 100 * this.rate();
        const gap = Date.parse(pts[i + 1].timestamp) - Date.parse(pts[i].timestamp);
        if (carry >= Math.max(gap, 1)) {
          carry = 0;
          this.zone.run(() => this.seek(i + 1));
        }
      }, 100);
    });
  }

  cycleSpeed(): void {
    const speeds = [1, 2, 4, 8, 16, 32];
    this.rate.set(speeds[(speeds.indexOf(this.rate()) + 1) % speeds.length]);
  }

  seek(i: number): void {
    const clamped = Math.max(0, Math.min(this.maxIndex(), Math.round(i)));
    this.index.set(clamped);
    const p = this.points()[clamped];
    if (p && this.marker) {
      this.marker.setPosition({ lat: p.latitude, lng: p.longitude });
      const icon = this.marker.getIcon() as google.maps.Symbol;
      this.marker.setIcon({ ...icon, rotation: p.heading ?? 0 });
    }
  }

  seekTime(iso: string): void {
    this.stop();
    const target = Date.parse(iso);
    const pts = this.points();
    let best = 0;
    for (let i = 0; i < pts.length; i++) {
      if (Math.abs(Date.parse(pts[i].timestamp) - target) <
          Math.abs(Date.parse(pts[best].timestamp) - target)) best = i;
    }
    this.seek(best);
    const p = pts[best];
    if (p) this.map?.panTo({ lat: p.latitude, lng: p.longitude });
  }

  private stop(): void {
    if (this.timer) clearInterval(this.timer);
    this.timer = undefined;
    this.playing.set(false);
  }

  private async drawMap(): Promise<void> {
    const t = this.trip();
    const el = this.mapEl?.nativeElement;
    if (!t || !el || !this.viewReady) return;
    try {
      await this.mapsLoader.importLibrary('maps');
    } catch (e) {
      this.mapError.set(e instanceof Error ? e.message : 'Map unavailable.');
      return;
    }
    const route = t.route.length ? t.route : t.playback;
    if (!route.length) {
      this.mapError.set('No GPS positions in this trip.');
      return;
    }

    this.map = new google.maps.Map(el, {
      center: { lat: route[0].latitude, lng: route[0].longitude },
      zoom: 14,
      streetViewControl: false,
      mapTypeControl: false,
      fullscreenControl: true,
    });

    // Speed-coloured route: one polyline per run of the same band.
    let run: google.maps.LatLngLiteral[] = [];
    let color = activityColor(route[0]);
    const flush = () => {
      if (run.length > 1) {
        new google.maps.Polyline({ map: this.map, path: run, strokeColor: color, strokeWeight: 6 });
      }
    };
    for (const p of route) {
      const c = activityColor(p);
      const ll = { lat: p.latitude, lng: p.longitude };
      if (c !== color) {
        run.push(ll);
        flush();
        run = [run[run.length - 1]];
        color = c;
      } else {
        run.push(ll);
      }
    }
    flush();

    const pin = (pos: google.maps.LatLngLiteral, label: string, fill: string, title: string) =>
      new google.maps.Marker({
        map: this.map,
        position: pos,
        title,
        label: { text: label, color: '#fff', fontSize: '11px', fontWeight: '800' },
        icon: { path: google.maps.SymbolPath.CIRCLE, scale: 11, fillColor: fill, fillOpacity: 1, strokeColor: '#fff', strokeWeight: 3 },
      });
    const first = route[0];
    const last = route[route.length - 1];
    pin({ lat: first.latitude, lng: first.longitude }, 'A', '#16A34A', 'Start');
    pin({ lat: last.latitude, lng: last.longitude }, 'B', '#0F172A', 'End');
    t.stops.forEach(s => pin({ lat: s.latitude, lng: s.longitude }, 'P', '#0E4B52', `Stopped ${s.durationMinutes} min`));

    this.marker = new google.maps.Marker({
      map: this.map,
      zIndex: 10,
      position: { lat: first.latitude, lng: first.longitude },
      icon: {
        path: google.maps.SymbolPath.FORWARD_CLOSED_ARROW,
        scale: 6,
        fillColor: '#2563EB',
        fillOpacity: 1,
        strokeColor: '#fff',
        strokeWeight: 2,
        rotation: first.heading ?? 0,
      },
    });

    const bounds = new google.maps.LatLngBounds();
    route.forEach(p => bounds.extend({ lat: p.latitude, lng: p.longitude }));
    this.map.fitBounds(bounds, 48);
    this.seek(0);
  }
}
