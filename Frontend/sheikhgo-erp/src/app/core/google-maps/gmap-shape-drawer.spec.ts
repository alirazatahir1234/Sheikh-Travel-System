/// <reference types="google.maps" />
import { fakeAsync, tick } from '@angular/core/testing';
import { GmapShapeDrawer, dedupeCorners } from './gmap-shape-drawer';
import { FakeMap, FakePolygon, at, installFakeGoogleMaps } from './fake-google-maps.testing';

describe('GmapShapeDrawer polygon', () => {
  let restore: () => void;
  let map: FakeMap;
  let done: FakePolygon[];
  let drawer: GmapShapeDrawer;

  beforeEach(() => {
    restore = installFakeGoogleMaps();
    map = new FakeMap();
    done = [];
    drawer = new GmapShapeDrawer({
      map: map as unknown as google.maps.Map,
      getColor: () => '#0f766e',
      isLocked: () => false,
      onComplete: overlay => done.push(overlay as unknown as FakePolygon)
    });
  });

  afterEach(() => {
    drawer.destroy();
    restore();
  });

  it('finishes on double-click without a repeated last corner, and keeps the map from zooming meanwhile', fakeAsync(() => {
    drawer.setMode('polygon');
    expect(map.options['disableDoubleClickZoom']).toBeTrue();

    map.trigger('click', at(31.5, 74.3));
    map.trigger('click', at(31.5, 74.31));
    // Double-click on the third corner: click, click, dblclick.
    map.trigger('click', at(31.51, 74.31));
    map.trigger('click', at(31.51, 74.31));
    map.trigger('dblclick', at(31.51, 74.31));

    expect(done.length).toBe(1);
    expect(done[0].getPath().getLength()).toBe(3);
    // Still off for the double-click that just finished; back on a moment later.
    expect(map.options['disableDoubleClickZoom']).toBeTrue();
    tick(500);
    expect(map.options['disableDoubleClickZoom']).toBeFalse();
  }));

  it('gives double-click zoom back when drawing is cancelled', fakeAsync(() => {
    drawer.setMode('rectangle');
    expect(map.options['disableDoubleClickZoom']).toBeTrue();
    drawer.cancel();
    tick(500);
    expect(map.options['disableDoubleClickZoom']).toBeFalse();
  }));

  it('drops corners that repeat the previous one or the first', () => {
    const d = (a: number, b: number) => Math.abs(a - b);
    expect(dedupeCorners([0, 10, 10.5, 20, 0.2], 1, d)).toEqual([0, 10, 20]);
    expect(dedupeCorners([0, 10, 20], 1, d)).toEqual([0, 10, 20]);
  });
});
