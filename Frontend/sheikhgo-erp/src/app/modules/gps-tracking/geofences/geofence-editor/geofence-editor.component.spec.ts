import { HttpErrorResponse } from '@angular/common/http';
import { fakeAsync, tick } from '@angular/core/testing';
import { Observable, Subject, of, throwError } from 'rxjs';
import { ADDRESS_RADIUS_M, GeofenceEditorComponent, PLACE_SEARCH_DEBOUNCE_MS, PlaceSearchResult, convertShape, placeBounds, placeSearchError, placeSuggestions, shapeAt } from './geofence-editor.component';
import { GeofenceShape } from '../geofence.models';
import { GeofenceEditorModel, defaultEditorModel, errorsUpTo, validateEditor } from '../geofence-editor.model';
import { shapeMetrics } from '../geofence-geometry.util';
import { PlaceSuggestion } from '../../../../core/services/place-search.service';

const SQUARE: GeofenceShape = {
  areaType: 'polygon',
  path: [{ lat: 31.5, lng: 74.3 }, { lat: 31.5, lng: 74.302 }, { lat: 31.498, lng: 74.302 }, { lat: 31.498, lng: 74.3 }]
};

describe('geofence editor shape switching', () => {
  it('keeps the drawing when switching between polygon, rectangle and circle', () => {
    const rect = convertShape(SQUARE, 'rectangle')!;
    expect(rect.areaType).toBe('rectangle');
    expect(rect.path!.length).toBe(4);

    const circle = convertShape(SQUARE, 'circle')!;
    expect(circle.areaType).toBe('circle');
    // Same area as the square.
    expect(Math.abs(shapeMetrics(circle).areaSqMeters - shapeMetrics(SQUARE).areaSqMeters) / shapeMetrics(SQUARE).areaSqMeters).toBeLessThan(0.01);

    const back = convertShape(circle, 'polygon')!;
    expect(back.areaType).toBe('polygon');
    expect(back.path!.length).toBe(16);
  });

  it('starts over for corridors, and leaves an unchanged type alone', () => {
    expect(convertShape(SQUARE, 'corridor')).toBeNull();
    expect(convertShape({ areaType: 'corridor', path: SQUARE.path!.slice(0, 2), corridorWidthMeters: 100 }, 'polygon')).toBeNull();
    expect(convertShape(SQUARE, 'polygon')).toBe(SQUARE);
    expect(convertShape(null, 'circle')).toBeNull();
  });

  it('drops a starting shape at a searched place', () => {
    expect(shapeAt({ lat: 31.5, lng: 74.3 }, 'circle')).toEqual({ areaType: 'circle', center: { lat: 31.5, lng: 74.3 }, radiusMeters: 250 });
    const square = shapeAt({ lat: 31.5, lng: 74.3 }, 'polygon')!;
    expect(square.path!.length).toBe(4);
    expect(shapeMetrics(square).perimeterMeters).toBeGreaterThan(1150);
    expect(shapeMetrics(square).perimeterMeters).toBeLessThan(1250);
    expect(shapeAt({ lat: 31.5, lng: 74.3 }, 'corridor')).toBeNull();
  });
});

describe('geofence editor place search', () => {
  const LAHORE: PlaceSuggestion = {
    label: 'Lahore, Punjab, Pakistan',
    lat: 31.5204,
    lng: 74.3587,
    bbox: { lon1: 74.1, lat1: 31.3, lon2: 74.6, lat2: 31.7 }
  };

  function typing(search: (text: string) => Observable<PlaceSuggestion[]>) {
    const query$ = new Subject<string>();
    const shown: (PlaceSearchResult | null)[] = [];
    const sub = placeSuggestions(query$, search).subscribe(r => shown.push(r));
    return { query$, shown, sub };
  }

  it('searches once, 350 ms after typing stops, and not again for the same text', fakeAsync(() => {
    const searched: string[] = [];
    const { query$, shown, sub } = typing(text => {
      searched.push(text);
      return of([LAHORE]);
    });

    query$.next('Lah');
    tick(100);
    query$.next('Laho');
    tick(PLACE_SEARCH_DEBOUNCE_MS - 1);
    expect(searched).toEqual([]);
    tick(1);
    expect(searched).toEqual(['Laho']);
    expect(shown[shown.length - 1]).toEqual({ places: [LAHORE], error: null });

    const before = shown.length;
    query$.next('Laho ');
    tick(PLACE_SEARCH_DEBOUNCE_MS);
    expect(searched).toEqual(['Laho']);
    expect(shown.length).toBe(before);
    sub.unsubscribe();
  }));

  it('searches nothing under three characters or for a pasted "lat, lng"', fakeAsync(() => {
    const searched: string[] = [];
    const { query$, shown, sub } = typing(text => {
      searched.push(text);
      return of([LAHORE]);
    });

    query$.next('La');
    tick(PLACE_SEARCH_DEBOUNCE_MS);
    query$.next('31.52, 74.35');
    tick(PLACE_SEARCH_DEBOUNCE_MS);

    expect(searched).toEqual([]);
    expect(shown).toEqual([null, null]);
    sub.unsubscribe();
  }));

  it('drops an older search when newer text arrives, and says the search failed rather than "no places"', fakeAsync(() => {
    const slow = new Subject<PlaceSuggestion[]>();
    const { query$, shown, sub } = typing(text =>
      text === 'Gulberg' ? slow : text === 'Broken' ? throwError(() => new HttpErrorResponse({ status: 401 })) : of([LAHORE]));

    query$.next('Gulberg');
    tick(PLACE_SEARCH_DEBOUNCE_MS);
    query$.next('Lahore');
    tick(PLACE_SEARCH_DEBOUNCE_MS);
    slow.next([{ label: 'Gulberg, Lahore', lat: 31.51, lng: 74.35 }]);
    expect(shown.filter(r => r)).toEqual([{ places: [LAHORE], error: null }]);

    query$.next('Broken');
    tick(PLACE_SEARCH_DEBOUNCE_MS);
    expect(shown[shown.length - 1]).toEqual({ places: [], error: placeSearchError(new HttpErrorResponse({ status: 401 })) });
    sub.unsubscribe();
  }));

  it('empties the list as soon as the text changes, so Enter cannot pick a place from the previous search', fakeAsync(() => {
    const pending = new Subject<PlaceSuggestion[]>();
    const { query$, shown, sub } = typing(text => (text === 'Lahore' ? of([LAHORE]) : pending));

    query$.next('Lahore');
    tick(PLACE_SEARCH_DEBOUNCE_MS);
    expect(shown[shown.length - 1]).toEqual({ places: [LAHORE], error: null });

    query$.next('Gujranwala');
    // Before the debounce ends …
    expect(shown[shown.length - 1]).toBeNull();
    tick(PLACE_SEARCH_DEBOUNCE_MS);
    // … and while Geoapify has not answered yet.
    expect(shown[shown.length - 1]).toBeNull();
    pending.next([{ label: 'Gujranwala, Punjab', lat: 32.16, lng: 74.19 }]);
    expect(shown[shown.length - 1]).toEqual({ places: [{ label: 'Gujranwala, Punjab', lat: 32.16, lng: 74.19 }], error: null });

    // A pasted "lat, lng" lists nothing at all.
    query$.next('31.52, 74.35');
    expect(shown[shown.length - 1]).toBeNull();
    tick(PLACE_SEARCH_DEBOUNCE_MS);
    expect(shown[shown.length - 1]).toBeNull();
    sub.unsubscribe();
  }));

  it('does not let a stale suggestion override a pasted "lat, lng"', () => {
    const page = { placeQueryText: '31.52, 74.35', goTo: jasmine.createSpy('goTo'), markDirty: jasmine.createSpy('markDirty') };
    GeofenceEditorComponent.prototype.onPlaceSuggestion.call(page as never, LAHORE);
    expect(page.goTo).not.toHaveBeenCalled();

    page.placeQueryText = 'Lahore';
    GeofenceEditorComponent.prototype.onPlaceSuggestion.call(page as never, LAHORE);
    expect(page.goTo).toHaveBeenCalledWith({ lat: LAHORE.lat, lng: LAHORE.lng }, placeBounds(LAHORE));
  });

  it('tells a refused key, a used-up quota and a dead connection apart', () => {
    const said = (status: number) => placeSearchError(new HttpErrorResponse({ status }));
    expect(said(401)).toContain('refused');
    expect(said(403)).toBe(said(401));
    expect(said(429)).toContain('usage limit');
    expect(said(0)).toContain('not responding');
    expect(said(500)).toBe(said(0));
  });

  it('fills the address and an empty name from a picked address, and keeps a name already typed', () => {
    const page = {
      model: { address: 'Lah', name: '' },
      addressQuery$: new Subject<string>(),
      goTo: jasmine.createSpy('goTo'),
      markDirty: jasmine.createSpy('markDirty')
    };
    const pick = (place: PlaceSuggestion) => GeofenceEditorComponent.prototype.onAddressSuggestion.call(page as never, place);

    pick(LAHORE);
    expect(page.model).toEqual({ address: 'Lahore, Punjab, Pakistan', name: 'Lahore' });
    expect(page.goTo).toHaveBeenCalledOnceWith({ lat: LAHORE.lat, lng: LAHORE.lng }, placeBounds(LAHORE), ADDRESS_RADIUS_M);
    expect(page.markDirty).toHaveBeenCalledTimes(1);

    page.model.name = 'North depot';
    pick({ label: 'x'.repeat(400), lat: 31.5, lng: 74.3 });
    expect(page.model.name).toBe('North depot');
    expect(page.model.address.length).toBe(300);
  });

  it('fits the map to a town, but shows a shop or a short street like a point', () => {
    expect(placeBounds(LAHORE)).toEqual({ minLat: 31.3, maxLat: 31.7, minLng: 74.1, maxLng: 74.6 });
    // Boxes as Geoapify sends them: about 10 m for a shop, about 250 m for a short street.
    expect(placeBounds({ label: 'Shop', lat: 31.5113, lng: 74.345, bbox: { lon1: 74.34496, lat1: 31.51123, lon2: 74.34506, lat2: 31.51133 } })).toBeNull();
    expect(placeBounds({ label: 'Street', lat: 31.51, lng: 74.3445, bbox: { lon1: 74.3433, lat1: 31.5089, lon2: 74.3458, lat2: 31.5112 } })).toBeNull();
    expect(placeBounds({ label: 'No box', lat: 31.5, lng: 74.3 })).toBeNull();
  });
});

describe('geofence editor place drop', () => {
  it('drops 500 m for an address, 250 m for a map search, and leaves an existing shape alone', () => {
    const page = { shape: null as GeofenceShape | null, shapeMode: 'circle', setShape: jasmine.createSpy('setShape') };
    const goTo = (...args: unknown[]) => (GeofenceEditorComponent.prototype as unknown as { goTo: (...a: unknown[]) => void }).goTo.apply(page, args);
    const at = { lat: 31.5, lng: 74.3 };
    goTo(at, null, ADDRESS_RADIUS_M);
    goTo(at);
    expect(page.setShape.calls.allArgs().map(a => a[0].radiusMeters)).toEqual([500, 250]);
    page.shape = SQUARE;
    goTo(at, null, ADDRESS_RADIUS_M);
    expect(page.setShape).toHaveBeenCalledTimes(2);
  });
});

describe('new geofence wizard', () => {
  const proto = GeofenceEditorComponent.prototype;

  function page(model: Partial<GeofenceEditorModel>, shape: GeofenceShape | null) {
    return {
      isEdit: false, step: 1, lastStep: 4, submitted: false, errors: {}, picker: null,
      model: { ...defaultEditorModel(), ...model }, shape,
      flushBurst: () => undefined, scrollToError: () => undefined,
      validate() { return validateEditor(this.model, this.shape); }
    };
  }

  it('does not leave a step with errors, and reports only what has been shown', () => {
    const p = page({ name: '', speedOn: true, speedLimitKmh: 0 }, null);
    proto.goToStep.call(p as never, 2);
    expect(p.step).toBe(1);
    expect(Object.keys(p.errors).sort()).toEqual(['name', 'shape']);

    p.model.name = 'Depot';
    p.shape = SQUARE;
    proto.goToStep.call(p as never, 2);
    expect(p.step).toBe(2);
    expect(p.errors).toEqual({});
  });

  it('cannot jump over a step with errors, but always goes back', () => {
    const p = page({ name: 'Depot', speedOn: true, speedLimitKmh: 0 }, SQUARE);
    proto.goToStep.call(p as never, 4);
    expect(p.step).toBe(2);
    expect(Object.keys(p.errors)).toEqual(['speedLimitKmh']);
    proto.goToStep.call(p as never, 1);
    expect(p.step).toBe(1);
  });

  it('shows one step at a time for a new geofence and everything when editing', () => {
    const p = page({}, null);
    expect([1, 2, 3, 4].map(s => proto.shows.call(p as never, s))).toEqual([true, false, false, false]);
    expect([1, 2, 3, 4].every(s => proto.shows.call({ ...p, isEdit: true } as never, s))).toBeTrue();
    expect(errorsUpTo({ cooldownMinutes: 'x', name: 'y' }, 3)).toEqual({ name: 'y' });
  });
});
