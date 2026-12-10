import { STATUS } from '../core/format';
import { VehicleLive } from '../core/models';

/** Map centre over the Lahore / Punjab region, as a Google Maps LatLngLiteral. */
export const PAKISTAN_CENTER: google.maps.LatLngLiteral = { lat: 31.75, lng: 74.35 };

function esc(s: string): string {
  return s.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]!));
}

/**
 * Pill-shaped marker element for a Google Maps AdvancedMarkerElement.content:
 * coloured by status, arrow rotated to heading, optional plate label.
 * Google anchors content by its bottom-centre, so the host is nudged down half its
 * height to sit centred on the vehicle's coordinate (same visual as the old Leaflet pin).
 */
export function vehicleMarkerElement(v: VehicleLive, selected: boolean, showLabel: boolean): HTMLElement {
  const m = STATUS[v.status];
  const ring = selected
    ? '0 0 0 4px rgba(11,122,112,0.35), 0 4px 10px rgba(12,42,39,0.25)'
    : '0 2px 6px rgba(12,42,39,0.25)';
  const rot = v.status === 'Moving' ? Math.round(v.course ?? 0) : 0;
  const label = showLabel ? `<span style="margin-left:6px">${esc(v.plate)}</span>` : '';

  const host = document.createElement('div');
  host.className = 'sg-pin';
  host.style.transform = 'translateY(50%)';
  host.innerHTML = `
    <div role="img" aria-label="${esc(v.plate)}, ${m.label}" style="display:inline-flex;align-items:center;padding:4px ${showLabel ? 9 : 4}px 4px 4px;border-radius:999px;
      border:2px solid #fff;background:${m.fg};color:#fff;font:700 12px Inter,system-ui,sans-serif;box-shadow:${ring};white-space:nowrap;cursor:pointer">
      <span style="width:20px;height:20px;border-radius:50%;background:rgba(255,255,255,0.22);display:flex;align-items:center;justify-content:center">
        <svg width="12" height="12" viewBox="0 0 24 24" fill="#fff" style="transform:rotate(${rot}deg)"><path d="M12 2 20 21l-8-4-8 4z"/></svg>
      </span>${label}
    </div>`;
  return host;
}
