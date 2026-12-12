/**
 * A small stand-in for the parts of google.maps the geofence drawing and layer code touch. Specs only: it records
 * listeners and options so a test can fire map events and read what the code asked the map to do.
 */
/* eslint-disable @typescript-eslint/no-explicit-any */

type Handler = (e?: any) => void;

export class FakeLatLng {
  constructor(private readonly la: number, private readonly ln: number) {}
  lat(): number {
    return this.la;
  }
  lng(): number {
    return this.ln;
  }
}

const toLatLng = (p: any): FakeLatLng => (p instanceof FakeLatLng ? p : new FakeLatLng(p.lat, p.lng));

export class FakeMVCObject {
  readonly handlers = new Map<string, Handler[]>();
  options: Record<string, any> = {};
  map: any = null;

  constructor(opts?: Record<string, any>) {
    if (opts) {
      this.options = { ...opts };
      this.map = opts['map'] ?? null;
    }
    FAKE_CREATED.push(this);
  }

  addListener(event: string, fn: Handler): { remove(): void } {
    const list = this.handlers.get(event) ?? [];
    list.push(fn);
    this.handlers.set(event, list);
    return {
      remove: () => {
        const l = this.handlers.get(event) ?? [];
        const i = l.indexOf(fn);
        if (i >= 0) l.splice(i, 1);
      }
    };
  }

  listenerCount(event: string): number {
    return this.handlers.get(event)?.length ?? 0;
  }

  trigger(event: string, e: any = {}): void {
    for (const h of (this.handlers.get(event) ?? []).slice()) h({ stop: () => undefined, ...e });
  }

  setMap(map: any): void {
    this.map = map;
  }

  setOptions(o: Record<string, any>): void {
    Object.assign(this.options, o);
  }

  get(key: string): any {
    return this.options[key];
  }
}

export class FakeMap extends FakeMVCObject {
  zoom = 15;
  getZoom(): number {
    return this.zoom;
  }
}

export class FakeCircle extends FakeMVCObject {
  setRadius(r: number): void {
    this.options['radius'] = r;
  }
  getRadius(): number {
    return this.options['radius'];
  }
  getCenter(): FakeLatLng {
    return toLatLng(this.options['center']);
  }
}

export class FakePolyline extends FakeMVCObject {
  setPath(p: any): void {
    this.options['path'] = p;
  }
}

export class FakeMVCArray<T> {
  private readonly items: T[] = [];
  push(x: T): void {
    this.items.push(x);
  }
  getLength(): number {
    return this.items.length;
  }
  getAt(i: number): T {
    return this.items[i];
  }
  getArray(): T[] {
    return this.items;
  }
}

export class FakePolygon extends FakeMVCObject {
  getPath(): FakeMVCArray<FakeLatLng> {
    const paths = this.options['paths'];
    const list: any[] = paths instanceof FakeMVCArray ? paths.getArray() : paths ?? [];
    const out = new FakeMVCArray<FakeLatLng>();
    list.forEach(p => out.push(toLatLng(p)));
    return out;
  }
}

export class FakeRectangle extends FakeMVCObject {}

export class FakeFeature {
  private readonly props = new Map<string, any>();
  constructor(readonly geoJson: unknown) {}
  getProperty(key: string): any {
    return this.props.get(key);
  }
  setProperty(key: string, value: any): void {
    this.props.set(key, value);
  }
}

export class FakeData extends FakeMVCObject {
  readonly features: FakeFeature[] = [];
  style: any = null;
  addGeoJson(geo: unknown): FakeFeature[] {
    const f = new FakeFeature(geo);
    this.features.push(f);
    return [f];
  }
  setStyle(style: any): void {
    this.style = style;
  }
  /** The style the layer gives one feature. */
  styleOf(f: FakeFeature): any {
    return typeof this.style === 'function' ? this.style(f) : this.style;
  }
}

export const FAKE_CREATED: FakeMVCObject[] = [];

/** Puts the fake on `window.google` and returns a function that puts back what was there. */
export function installFakeGoogleMaps(): () => void {
  const w = window as any;
  const previous = w.google;
  FAKE_CREATED.length = 0;
  w.google = {
    maps: {
      Map: FakeMap,
      Circle: FakeCircle,
      Polyline: FakePolyline,
      Polygon: FakePolygon,
      Rectangle: FakeRectangle,
      Data: FakeData,
      MVCArray: FakeMVCArray,
      LatLng: FakeLatLng,
      marker: undefined
    }
  };
  return () => {
    if (previous === undefined) delete w.google;
    else w.google = previous;
  };
}

/** A map mouse event at a point. */
export function at(lat: number, lng: number): { latLng: FakeLatLng } {
  return { latLng: new FakeLatLng(lat, lng) };
}
