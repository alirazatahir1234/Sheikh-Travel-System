/// <reference types="google.maps" />
import { fakeAsync, flush } from '@angular/core/testing';
import { DEFAULT_DRAWN_RADIUS_M, GeofenceDrawTool, isTypingTarget } from './geofence-map';
import { GeofenceShape } from './geofence.models';
import { FakeMap, at, installFakeGoogleMaps } from '../../../core/google-maps/fake-google-maps.testing';

describe('geofence draw tool', () => {
  let restore: () => void;
  let map: FakeMap;
  let drawn: GeofenceShape[];
  let tool: GeofenceDrawTool;

  beforeEach(() => {
    restore = installFakeGoogleMaps();
    map = new FakeMap();
    drawn = [];
    tool = new GeofenceDrawTool({
      map: map as unknown as google.maps.Map,
      color: () => '#0f766e',
      corridorWidth: () => 200,
      onComplete: shape => drawn.push(shape)
    });
  });

  afterEach(() => {
    tool.destroy();
    restore();
  });

  it('leaves panning alone on a new geofence and places the default circle with a click', fakeAsync(() => {
    tool.start('circle');
    // No press-and-drag handler: a drag on the map pans it.
    expect(map.listenerCount('mousedown')).toBe(0);
    map.trigger('mousedown', at(31.5, 74.3));
    expect(map.options['gestureHandling']).not.toBe('none');
    expect(map.options['draggable']).not.toBeFalse();

    map.trigger('click', at(31.5, 74.3));
    expect(drawn).toEqual([{ areaType: 'circle', center: { lat: 31.5, lng: 74.3 }, radiusMeters: DEFAULT_DRAWN_RADIUS_M }]);
    expect(tool.active).toBeNull();
    expect(map.listenerCount('click')).toBe(0);
    flush();
  }));

  it('sizes the circle by dragging only when the circle tool was picked, and gives panning back on release outside the map', fakeAsync(() => {
    tool.start('circle', { dragToSize: true });
    map.trigger('mousedown', at(31.5, 74.3));
    expect(map.options['gestureHandling']).toBe('none');
    expect(map.options['draggable']).toBeFalse();

    // About 1.1 km north, then the button comes up outside the map.
    map.trigger('mousemove', at(31.51, 74.3));
    document.dispatchEvent(new MouseEvent('mouseup'));

    expect(drawn.length).toBe(1);
    expect(drawn[0].radiusMeters).toBeGreaterThan(1000);
    expect(drawn[0].radiusMeters).toBeLessThan(1200);
    expect(map.options['gestureHandling']).toBe('greedy');
    expect(map.options['draggable']).toBeTrue();
    expect(map.listenerCount('mousedown')).toBe(0);

    // A later release does nothing more.
    document.dispatchEvent(new MouseEvent('mouseup'));
    expect(drawn.length).toBe(1);
    flush();
  }));

  it('finishes a corridor with Enter only when the key is not typed into a form field', fakeAsync(() => {
    tool.start('corridor');
    map.trigger('click', at(31.5, 74.3));
    map.trigger('click', at(31.52, 74.32));

    const input = document.createElement('input');
    document.body.appendChild(input);
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    expect(drawn).toEqual([]);
    expect(tool.active).toBe('corridor');

    document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    expect(drawn.length).toBe(1);
    expect(drawn[0].areaType).toBe('corridor');
    expect(drawn[0].path!.length).toBe(2);
    input.remove();
    flush();
  }));

  it('knows a form field from the map', () => {
    expect(isTypingTarget(document.createElement('input'))).toBeTrue();
    expect(isTypingTarget(document.createElement('textarea'))).toBeTrue();
    expect(isTypingTarget(document.createElement('select'))).toBeTrue();
    expect(isTypingTarget(document.createElement('div'))).toBeFalse();
    expect(isTypingTarget(null)).toBeFalse();
  });
});
