import {
  AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, NgZone, OnDestroy, effect, inject, input, output, signal, untracked, viewChild,
} from '@angular/core';
import { environment } from '../../../../environments/environment';
import { GoogleMapsLoaderService } from '../../../core/services/google-maps-loader.service';
import { LiveStatus, VehicleLive } from '../../fleet-v2/core/models';
import { PAKISTAN_CENTER, vehicleMarkerElement } from '../../fleet-v2/shared/fleet-map';
import { VehicleTone } from '../core/cargo-format';

export interface CargoMapVehicle { id: number; plate: string; lat: number; lng: number; heading: number | null; tone: VehicleTone; }
export interface CargoMapStop { name: string; lat: number; lng: number; }
interface Point { lat: number; lng: number; }

/** Marker colours of the fleet map: green moving, amber stopped, blue loaded and waiting, grey when the position is old. */
const MARKER: Record<VehicleTone, LiveStatus> = { moving: 'Moving', stopped: 'Idle', loaded: 'Parked', old: 'Offline' };
const ROUTE = '#0B7A70';

/** Vehicles with goods on them, the way travelled (solid) and the road ahead (dotted). */
@Component({
  selector: 'cg-map',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div #el class="map" role="application" [attr.aria-label]="label()"></div>
    @if (error(); as e) { <div class="err" role="alert">{{ e }}</div> }`,
  styles: [`
    :host { display: block; position: absolute; inset: 0; background: #EAF0EC; }
    /* A size of its own: Google Maps sets position: relative on this element, which would undo an inset. */
    .map { width: 100%; height: 100%; }
    .err { position: absolute; z-index: 1; left: 50%; top: 64px; transform: translateX(-50%); width: max-content; max-width: min(440px, 90%); padding: 10px 14px;
      border-radius: 10px; background: var(--bad-bg); color: var(--bad-fg); border: 1px solid var(--bad-line); font-size: 13px; font-weight: 600; }
  `],
})
export class CargoMapComponent implements AfterViewInit, OnDestroy {
  readonly label = input('Map');
  readonly vehicles = input<CargoMapVehicle[]>([]);
  readonly selectedId = input<number | null>(null);
  readonly travelled = input<Point[]>([]);
  readonly aheadPolyline = input<string | null>(null);
  readonly stops = input<CargoMapStop[]>([]);
  /** The map moves to show everything once for each value; between those the user's own view is left alone. */
  readonly fitKey = input<string | number>(0);
  readonly picked = output<number>();

  readonly error = signal<string | null>(null);
  private readonly el = viewChild.required<ElementRef<HTMLDivElement>>('el');
  private readonly loader = inject(GoogleMapsLoaderService);
  private readonly zone = inject(NgZone);
  private readonly map = signal<google.maps.Map | null>(null);
  private readonly markers = new Map<number, google.maps.marker.AdvancedMarkerElement>();
  private stopMarkers: google.maps.marker.AdvancedMarkerElement[] = [];
  private doneLine?: google.maps.Polyline;
  private aheadLine?: google.maps.Polyline;
  private fitted: string | number | null = null;
  private gone = false;

  constructor() {
    effect(() => {
      const map = this.map(), list = this.vehicles(), sel = this.selectedId();
      if (map) untracked(() => this.drawVehicles(map, list, sel));
    });
    effect(() => {
      const map = this.map(), done = this.travelled(), ahead = this.aheadPolyline(), stops = this.stops();
      if (map) untracked(() => this.drawRoute(map, done, ahead, stops));
    });
    effect(() => {
      const map = this.map(), key = this.fitKey();
      this.vehicles(); this.travelled(); this.stops();
      if (map && key !== this.fitted) untracked(() => this.fit(map, key));
    });
  }

  async ngAfterViewInit(): Promise<void> {
    try {
      if (!(await this.loader.load())) throw new Error(this.loader.failureMessage || 'The map could not be loaded.');
      await this.loader.importLibrary('maps');
      await this.loader.importLibrary('marker');
      await this.loader.importLibrary('geometry');
    } catch (e) {
      if (!this.gone) this.error.set(this.loader.failureMessage || (e instanceof Error && e.message) || 'The map could not be loaded.');
      return;
    }
    if (this.gone) return;
    this.map.set(new google.maps.Map(this.el().nativeElement, {
      center: PAKISTAN_CENTER, zoom: 6, maxZoom: 20, backgroundColor: '#EAF0EC', clickableIcons: false,
      disableDefaultUI: true, zoomControl: true, gestureHandling: 'cooperative',
      mapId: (environment as { googleMapsMapId?: string }).googleMapsMapId?.trim() || 'DEMO_MAP_ID',
    }));
  }

  ngOnDestroy(): void {
    this.gone = true;
    for (const m of this.markers.values()) m.map = null;
    for (const m of this.stopMarkers) m.map = null;
    this.doneLine?.setMap(null);
    this.aheadLine?.setMap(null);
  }

  private drawVehicles(map: google.maps.Map, list: CargoMapVehicle[], selected: number | null): void {
    const keep = new Set(list.map((v) => v.id));
    for (const [id, m] of this.markers) if (!keep.has(id)) { m.map = null; this.markers.delete(id); }
    for (const v of list) {
      const look = { plate: v.plate, status: MARKER[v.tone], course: v.heading } as VehicleLive;
      const content = vehicleMarkerElement(look, v.id === selected, true);
      let m = this.markers.get(v.id);
      if (m) { m.position = { lat: v.lat, lng: v.lng }; m.content = content; }
      else {
        m = new google.maps.marker.AdvancedMarkerElement({ map, position: { lat: v.lat, lng: v.lng }, content, gmpClickable: true, title: v.plate });
        m.addListener('click', () => this.zone.run(() => this.picked.emit(v.id)));
        this.markers.set(v.id, m);
      }
      m.zIndex = v.id === selected ? 1000 : 10;
    }
  }

  private drawRoute(map: google.maps.Map, done: Point[], ahead: string | null, stops: CargoMapStop[]): void {
    this.doneLine ??= new google.maps.Polyline({ strokeColor: ROUTE, strokeWeight: 5, strokeOpacity: 1, clickable: false });
    this.aheadLine ??= new google.maps.Polyline({
      strokeOpacity: 0, clickable: false,
      icons: [{ icon: { path: google.maps.SymbolPath.CIRCLE, scale: 2.5, fillColor: ROUTE, fillOpacity: 0.55, strokeOpacity: 0 }, offset: '0', repeat: '12px' }],
    });
    this.doneLine.setPath(done);
    this.doneLine.setMap(done.length > 1 ? map : null);
    const path = ahead ? google.maps.geometry.encoding.decodePath(ahead) : [];
    this.aheadLine.setPath(path);
    this.aheadLine.setMap(path.length > 1 ? map : null);

    for (const m of this.stopMarkers) m.map = null;
    this.stopMarkers = stops.map((s) => {
      const content = document.createElement('div');
      content.style.cssText = 'transform:translateY(50%);display:flex;flex-direction:column;align-items:center;gap:3px;font:700 12px Inter,system-ui,sans-serif;color:#0F1F1D';
      const dot = document.createElement('span');
      dot.style.cssText = `width:13px;height:13px;border-radius:50%;background:#fff;border:3px solid ${ROUTE}`;
      const name = document.createElement('span');
      name.style.cssText = 'padding:1px 7px;border-radius:6px;background:rgba(255,255,255,.92)';
      name.textContent = s.name;
      content.append(dot, name);
      return new google.maps.marker.AdvancedMarkerElement({ map, position: { lat: s.lat, lng: s.lng }, content, zIndex: 1, title: s.name });
    });
  }

  private fit(map: google.maps.Map, key: string | number): void {
    const bounds = new google.maps.LatLngBounds();
    const points: Point[] = [...this.vehicles(), ...this.travelled(), ...this.stops()].map((p) => ({ lat: p.lat, lng: p.lng }));
    if (!points.length) return;
    this.fitted = key;
    if (points.length === 1) { map.setCenter(points[0]); map.setZoom(12); return; }
    for (const p of points) bounds.extend(p);
    map.fitBounds(bounds, 56);
    google.maps.event.addListenerOnce(map, 'idle', () => { if ((map.getZoom() ?? 0) > 14) map.setZoom(14); });
  }
}
