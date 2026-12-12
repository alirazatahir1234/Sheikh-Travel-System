/**
 * Custom geofence drawing helpers — replaces deprecated Maps DrawingManager (removed in v3.65).
 * Produces the same Circle / Polygon / Rectangle overlays the geofences editor already edits.
 */

export type GmapDrawMode = '' | 'circle' | 'polygon' | 'rectangle';

export interface GmapShapeDrawerOptions {
  map: google.maps.Map;
  getColor: () => string;
  isLocked: () => boolean;
  onComplete: (overlay: google.maps.Circle | google.maps.Polygon | google.maps.Rectangle) => void;
  onLockedAttempt?: () => void;
}

const STYLE = (color: string) => ({
  fillColor: color,
  fillOpacity: 0.18,
  strokeColor: color,
  strokeWeight: 2,
  editable: true,
  draggable: true,
  clickable: true
});

function haversineMeters(a: google.maps.LatLng, b: google.maps.LatLng): number {
  const toRad = (d: number) => (d * Math.PI) / 180;
  const dLat = toRad(b.lat() - a.lat());
  const dLng = toRad(b.lng() - a.lng());
  const lat1 = toRad(a.lat());
  const lat2 = toRad(b.lat());
  const h =
    Math.sin(dLat / 2) ** 2 +
    Math.cos(lat1) * Math.cos(lat2) * Math.sin(dLng / 2) ** 2;
  return 2 * 6371000 * Math.asin(Math.min(1, Math.sqrt(h)));
}

/** Screen pixels within which a second click counts as the same corner (the two clicks of a double-click). */
export const DUPLICATE_CORNER_PX = 6;

/** Ground metres per screen pixel at a latitude and zoom (Web Mercator). */
function metersPerPixel(lat: number, zoom: number): number {
  return (156_543.033_92 * Math.cos((lat * Math.PI) / 180)) / 2 ** zoom;
}

/**
 * Drops corners that repeat the one before them (within `toleranceMeters`), and a last corner that repeats the
 * first. A double-click fires two clicks before "dblclick", which would otherwise add the final corner twice.
 */
export function dedupeCorners<T>(
  path: readonly T[],
  toleranceMeters: number,
  distance: (a: T, b: T) => number
): T[] {
  const out: T[] = [];
  for (const p of path) {
    if (out.length && distance(out[out.length - 1], p) <= toleranceMeters) continue;
    out.push(p);
  }
  while (out.length > 1 && distance(out[0], out[out.length - 1]) <= toleranceMeters) out.pop();
  return out;
}

/**
 * Interactive polygon (click vertices) + rectangle (click-drag) drawer.
 * Circle drafts are created by the host via ensureDefaultDraftCircle — not here.
 */
export class GmapShapeDrawer {
  private mode: GmapDrawMode = '';
  private listeners: google.maps.MapsEventListener[] = [];
  private polyPath: google.maps.MVCArray<google.maps.LatLng> | null = null;
  private polyPreview: google.maps.Polygon | null = null;
  private polyMarkers: google.maps.marker.AdvancedMarkerElement[] = [];
  private rectStart: google.maps.LatLng | null = null;
  private rectPreview: google.maps.Rectangle | null = null;
  private drawing = false;
  private zoomRestoreTimer: ReturnType<typeof setTimeout> | null = null;

  constructor(private readonly opts: GmapShapeDrawerOptions) {}

  get currentMode(): GmapDrawMode {
    return this.mode;
  }

  setMode(mode: GmapDrawMode): void {
    this.clearInteraction(false);
    this.mode = mode;
    if (!mode || mode === 'circle') {
      this.opts.map.setOptions({ draggableCursor: undefined });
      return;
    }
    if (this.opts.isLocked()) {
      this.mode = '';
      this.opts.onLockedAttempt?.();
      return;
    }
    // Double-click finishes a polygon; it must not zoom the map while drawing.
    this.cancelZoomRestore();
    this.opts.map.setOptions({ draggableCursor: 'crosshair', disableDoubleClickZoom: true });
    if (mode === 'polygon') this.bindPolygon();
    else if (mode === 'rectangle') this.bindRectangle();
  }

  /** Cancel in-progress draw without completing. */
  cancel(): void {
    this.clearInteraction(true);
    this.mode = '';
    this.opts.map.setOptions({ draggableCursor: undefined });
  }

  destroy(): void {
    this.cancel();
    this.cancelZoomRestore();
    this.opts.map.setOptions({ disableDoubleClickZoom: false });
  }

  /** Corner tolerance in metres: a few screen pixels at the map's zoom. */
  private duplicateToleranceMeters(at: google.maps.LatLng): number {
    return DUPLICATE_CORNER_PX * metersPerPixel(at.lat(), this.opts.map.getZoom() ?? 15);
  }

  private cancelZoomRestore(): void {
    if (this.zoomRestoreTimer) clearTimeout(this.zoomRestoreTimer);
    this.zoomRestoreTimer = null;
  }

  /**
   * Gives double-click zoom back once drawing stops. Deferred, so the very double-click that finished a polygon
   * does not zoom the map on its way out.
   */
  private restoreDoubleClickZoomSoon(): void {
    this.cancelZoomRestore();
    this.zoomRestoreTimer = setTimeout(() => {
      this.zoomRestoreTimer = null;
      if (this.mode !== 'polygon' && this.mode !== 'rectangle') this.opts.map.setOptions({ disableDoubleClickZoom: false });
    }, 400);
  }

  private bindPolygon(): void {
    this.polyPath = new google.maps.MVCArray<google.maps.LatLng>();
    this.polyPreview = new google.maps.Polygon({
      map: this.opts.map,
      paths: this.polyPath,
      ...STYLE(this.opts.getColor()),
      editable: false,
      draggable: false
    });

    this.listeners.push(
      this.opts.map.addListener('click', (e: google.maps.MapMouseEvent) => {
        if (!e.latLng || this.opts.isLocked()) return;
        this.addPolygonVertex(e.latLng);
      })
    );
    this.listeners.push(
      this.opts.map.addListener('dblclick', (e: google.maps.MapMouseEvent) => {
        e.stop?.();
        this.finishPolygon();
      })
    );
  }

  private addPolygonVertex(latLng: google.maps.LatLng): void {
    if (!this.polyPath) return;

    // Close when clicking near the first vertex (≥3 points).
    if (this.polyPath.getLength() >= 3) {
      const first = this.polyPath.getAt(0);
      if (haversineMeters(first, latLng) < 25) {
        this.finishPolygon();
        return;
      }
    }

    // The second click of a double-click lands on the corner just added.
    const n = this.polyPath.getLength();
    if (n && haversineMeters(this.polyPath.getAt(n - 1), latLng) <= this.duplicateToleranceMeters(latLng)) return;

    this.polyPath.push(latLng);
    if (google.maps.marker?.AdvancedMarkerElement) {
      const isFirst = this.polyPath.getLength() === 1;
      const size = isFirst ? 14 : 8;
      const dot = document.createElement('div');
      dot.style.cssText = [
        `width:${size}px`,
        `height:${size}px`,
        'border-radius:50%',
        'background:#fff',
        `border:2px solid ${this.opts.getColor()}`,
        'box-sizing:border-box',
        'transform:translateY(50%)',
        isFirst ? 'cursor:pointer' : 'pointer-events:none'
      ].join(';');
      const marker = new google.maps.marker.AdvancedMarkerElement({
        map: this.opts.map,
        position: latLng,
        content: dot,
        gmpClickable: isFirst,
        title: isFirst ? 'Click to finish polygon' : undefined,
        zIndex: 999
      });
      if (isFirst) {
        marker.addListener('click', () => {
          if ((this.polyPath?.getLength() ?? 0) >= 3) this.finishPolygon();
        });
      }
      this.polyMarkers.push(marker);
    }
  }

  private finishPolygon(): void {
    if (!this.polyPath || this.polyPath.getLength() < 3) return;
    const corners = this.polyPath.getArray();
    const tolerance = this.duplicateToleranceMeters(corners[0]);
    const path = dedupeCorners(corners, tolerance, haversineMeters).map(ll => ({ lat: ll.lat(), lng: ll.lng() }));
    if (path.length < 3) return;
    this.clearInteraction(true);
    this.mode = '';
    this.opts.map.setOptions({ draggableCursor: undefined });
    const polygon = new google.maps.Polygon({
      map: this.opts.map,
      paths: path,
      ...STYLE(this.opts.getColor())
    });
    this.opts.onComplete(polygon);
  }

  private bindRectangle(): void {
    this.listeners.push(
      this.opts.map.addListener('mousedown', (e: google.maps.MapMouseEvent) => {
        if (!e.latLng || this.opts.isLocked() || this.drawing) return;
        this.drawing = true;
        this.rectStart = e.latLng;
        this.opts.map.setOptions({ draggable: false, gestureHandling: 'none' });
        this.rectPreview = new google.maps.Rectangle({
          map: this.opts.map,
          bounds: new google.maps.LatLngBounds(e.latLng, e.latLng),
          ...STYLE(this.opts.getColor()),
          editable: false,
          draggable: false
        });
      })
    );
    this.listeners.push(
      this.opts.map.addListener('mousemove', (e: google.maps.MapMouseEvent) => {
        if (!this.drawing || !this.rectStart || !e.latLng || !this.rectPreview) return;
        this.rectPreview.setBounds(new google.maps.LatLngBounds(this.rectStart, e.latLng));
      })
    );
    const end = (e: google.maps.MapMouseEvent) => {
      if (!this.drawing || !this.rectStart) return;
      const endLl = e.latLng ?? this.rectPreview?.getBounds()?.getNorthEast() ?? null;
      this.drawing = false;
      this.opts.map.setOptions({ draggable: true, gestureHandling: 'greedy' });
      if (!endLl) {
        this.clearInteraction(true);
        return;
      }
      const bounds = new google.maps.LatLngBounds(this.rectStart, endLl);
      const ne = bounds.getNorthEast();
      const sw = bounds.getSouthWest();
      const tooSmall =
        Math.abs(ne.lat() - sw.lat()) < 1e-6 && Math.abs(ne.lng() - sw.lng()) < 1e-6;
      this.clearInteraction(true);
      this.mode = '';
      this.opts.map.setOptions({ draggableCursor: undefined });
      if (tooSmall) return;
      const rect = new google.maps.Rectangle({
        map: this.opts.map,
        bounds,
        ...STYLE(this.opts.getColor())
      });
      this.opts.onComplete(rect);
    };
    this.listeners.push(this.opts.map.addListener('mouseup', end));
  }

  private clearInteraction(removePreview: boolean): void {
    for (const l of this.listeners) l.remove();
    this.listeners = [];
    for (const m of this.polyMarkers) m.map = null;
    this.polyMarkers = [];
    if (removePreview) {
      this.polyPreview?.setMap(null);
      this.rectPreview?.setMap(null);
    }
    this.polyPreview = null;
    this.polyPath = null;
    this.rectPreview = null;
    this.rectStart = null;
    this.drawing = false;
    this.opts.map.setOptions({ draggable: true, gestureHandling: 'greedy' });
    this.restoreDoubleClickZoomSoon();
  }
}

