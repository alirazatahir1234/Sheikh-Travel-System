/// <reference types="google.maps" />
import {
  FALLBACK_CORRIDOR_WIDTH_M,
  addGmapGeofenceBoundary,
  clearGmapGeofences,
  corridorFromGeofence,
  corridorStrokePixels,
  createGmapGeofenceLayer
} from './gmap-geofence-layer';
import { Geofence } from '../models/gps-tracking.model';
import { FakeData, FakeMap, FakePolyline, installFakeGoogleMaps } from './fake-google-maps.testing';

const square = (lng: number) => JSON.stringify({
  type: 'Feature',
  properties: {},
  geometry: { type: 'Polygon', coordinates: [[[lng, 31.5], [lng + 0.01, 31.5], [lng + 0.01, 31.51], [lng, 31.51], [lng, 31.5]]] }
});

function fence(overrides: Partial<Geofence>): Geofence {
  return { id: 1, name: 'Zone', areaType: 'polygon', centerLat: 31.5, centerLng: 74.3, radiusMeters: 0, geoJson: null, isActive: true, ...overrides };
}

const CORRIDOR = fence({
  id: 3, name: 'GT Road', areaType: 'corridor', color: '#7c3aed', corridorWidthMeters: 300,
  geoJson: JSON.stringify({ type: 'Feature', properties: {}, geometry: { type: 'LineString', coordinates: [[74.3, 31.5], [74.4, 31.6]] } })
});

describe('live map geofence layer', () => {
  let restore: () => void;
  let map: FakeMap;

  beforeEach(() => {
    restore = installFakeGoogleMaps();
    map = new FakeMap();
  });

  afterEach(() => restore());

  it('keeps each polygon in its own colour', () => {
    const handle = createGmapGeofenceLayer();
    const gmap = map as unknown as google.maps.Map;
    addGmapGeofenceBoundary(gmap, handle, fence({ id: 1, color: '#0f766e', geoJson: square(74.3) }));
    addGmapGeofenceBoundary(gmap, handle, fence({ id: 2, color: '#dc2626', geoJson: square(74.4) }));

    const data = handle.dataLayer as unknown as FakeData;
    expect(data.features.length).toBe(2);
    expect(data.features.map(f => data.styleOf(f).strokeColor)).toEqual(['#0f766e', '#dc2626']);
    expect(data.features.map(f => data.styleOf(f).fillColor)).toEqual(['#0f766e', '#dc2626']);
  });

  it('draws a corridor as a band as wide as the corridor, re-sized on zoom, and clears it', () => {
    const handle = createGmapGeofenceLayer();
    const drawn = addGmapGeofenceBoundary(map as unknown as google.maps.Map, handle, CORRIDOR);
    expect(drawn).not.toBeNull();

    const lines = handle.overlays.filter(o => o instanceof FakePolyline) as unknown as FakePolyline[];
    expect(lines.length).toBe(2);
    const band = lines[0];
    expect(band.options['path']).toEqual([{ lat: 31.5, lng: 74.3 }, { lat: 31.6, lng: 74.4 }]);
    expect(band.options['strokeColor']).toBe('#7c3aed');
    const atZoom15 = band.options['strokeWeight'];
    expect(atZoom15).toBeCloseTo(corridorStrokePixels(31.5, 15, 300), 5);

    map.zoom = 16;
    map.trigger('zoom_changed');
    expect(band.options['strokeWeight']).toBeCloseTo(atZoom15 * 2, 5);

    clearGmapGeofences(handle);
    expect(lines.every(l => l.map === null)).toBeTrue();
    expect(map.listenerCount('zoom_changed')).toBe(0);
  });

  it('reads a corridor’s line and width, with a fallback width when the API sends none', () => {
    expect(corridorFromGeofence(CORRIDOR)).toEqual({ path: [{ lat: 31.5, lng: 74.3 }, { lat: 31.6, lng: 74.4 }], widthMeters: 300 });
    expect(corridorFromGeofence({ ...CORRIDOR, corridorWidthMeters: null })!.widthMeters).toBe(FALLBACK_CORRIDOR_WIDTH_M);
    expect(corridorFromGeofence(fence({ geoJson: square(74.3) }))).toBeNull();
    expect(corridorFromGeofence({ ...CORRIDOR, geoJson: 'not json' })).toBeNull();
    // About 300 m at zoom 15 near Lahore is roughly 74 px.
    expect(corridorStrokePixels(31.5, 15, 300)).toBeGreaterThan(70);
    expect(corridorStrokePixels(31.5, 15, 300)).toBeLessThan(78);
  });
});
