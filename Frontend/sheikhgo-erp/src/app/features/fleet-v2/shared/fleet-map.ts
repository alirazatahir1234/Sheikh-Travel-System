import { InjectionToken } from '@angular/core';
import * as L from 'leaflet';
import { STATUS } from '../core/format';
import { VehicleLive } from '../core/models';
import { MAP_TILE_STACKS } from '../../../core/leaflet/leaflet-map-tiles';

export interface MapTiles { street: string; satellite: string; traffic?: string | null; attribution: string; satelliteAttribution: string; }

/** Same tile stack the ERP live map uses (core/leaflet/leaflet-map-tiles.ts). */
export const FLEET_MAP_TILES = new InjectionToken<MapTiles>('FLEET_MAP_TILES', {
  factory: () => ({
    street: MAP_TILE_STACKS.street[0].url,
    satellite: MAP_TILE_STACKS.satellite[0].url,
    traffic: null,
    attribution: MAP_TILE_STACKS.street[0].attribution,
    satelliteAttribution: MAP_TILE_STACKS.satellite[0].attribution,
  }),
});

export const PAKISTAN_CENTER: L.LatLngExpression = [31.75, 74.35];

function esc(s: string): string {
  return s.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]!));
}

/** Pill-shaped pin from the design: coloured by status, arrow rotated to heading, plate label. */
export function vehicleIcon(v: VehicleLive, selected: boolean, showLabel: boolean): L.DivIcon {
  const m = STATUS[v.status];
  const ring = selected ? '0 0 0 4px rgba(11,122,112,0.35), 0 4px 10px rgba(12,42,39,0.25)' : '0 2px 6px rgba(12,42,39,0.25)';
  const rot = v.status === 'Moving' ? Math.round(v.course ?? 0) : 0;
  const label = showLabel ? `<span style="margin-left:6px">${esc(v.plate)}</span>` : '';
  const html = `
    <div role="img" aria-label="${esc(v.plate)}, ${m.label}" style="display:inline-flex;align-items:center;padding:4px ${showLabel ? 9 : 4}px 4px 4px;border-radius:999px;
      border:2px solid #fff;background:${m.fg};color:#fff;font:700 12px Inter,system-ui,sans-serif;box-shadow:${ring};white-space:nowrap;transform:translate(-50%,-50%);cursor:pointer">
      <span style="width:20px;height:20px;border-radius:50%;background:rgba(255,255,255,0.22);display:flex;align-items:center;justify-content:center">
        <svg width="12" height="12" viewBox="0 0 24 24" fill="#fff" style="transform:rotate(${rot}deg)"><path d="M12 2 20 21l-8-4-8 4z"/></svg>
      </span>${label}
    </div>`;
  return L.divIcon({ html, className: 'sg-pin', iconSize: [0, 0] });
}
