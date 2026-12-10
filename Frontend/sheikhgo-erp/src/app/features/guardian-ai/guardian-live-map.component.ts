import { CommonModule } from '@angular/common';
import { Component, Input, computed, signal } from '@angular/core';
import { GoogleMapsModule } from '@angular/google-maps';
import { GuardianVehicleSummary } from './guardian-ai.service';

@Component({
  selector: 'app-guardian-live-map',
  standalone: true,
  imports: [CommonModule, GoogleMapsModule],
  template: `
    <div class="map-layout">
      <div class="card map-list">
        @for (v of vehicles; track v.vehicleId) {
          <button
            type="button"
            class="map-item"
            [class.active]="selected()?.vehicleId === v.vehicleId"
            (click)="selectVehicle(v)">
            <div class="map-item-top">
              <span class="primary-cell">{{ v.vehicleName }} ({{ v.plateNumber }})</span>
              <span
                class="pill"
                [class.pill-ok]="v.isOnline && v.securityStatus === 'Protected'"
                [class.pill-warn]="v.securityStatus === 'Warning'"
                [class.pill-danger]="v.securityStatus === 'Critical'"
                [class.pill-muted]="!v.isOnline">
                {{ v.isOnline ? v.securityStatus : 'Offline' }}
              </span>
            </div>
            <div class="muted">
              {{ v.latitude?.toFixed(5) }}, {{ v.longitude?.toFixed(5) }} ·
              {{ v.speed ?? 0 }} km/h · Risk {{ v.lastRiskScore }}/100
            </div>
          </button>
        } @empty {
          <p class="empty">No vehicles have GPS coordinates yet.</p>
        }
      </div>

      <div class="card map-canvas-wrap">
        @if (googleMapsAvailable && center(); as c) {
          <google-map height="480px" width="100%" [center]="c" [zoom]="13">
            @for (v of vehicles; track v.vehicleId) {
              @if (v.latitude != null && v.longitude != null) {
                <map-marker
                  [position]="{ lat: v.latitude, lng: v.longitude }"
                  [title]="v.vehicleName + ' (' + v.plateNumber + ') · ' + (v.isOnline ? v.securityStatus : 'Offline')"
                  (mapClick)="selectVehicle(v)">
                </map-marker>
              }
            }
          </google-map>
        } @else if (selected(); as sv) {
          <div class="fallback-card">
            <h4>{{ sv.vehicleName }} ({{ sv.plateNumber }})</h4>
            <p class="muted">Coordinates: {{ sv.latitude?.toFixed(5) }}, {{ sv.longitude?.toFixed(5) }} · Speed {{ sv.speed ?? 0 }} km/h</p>
            <a
              class="btn-sm primary"
              target="_blank"
              rel="noopener noreferrer"
              [href]="'https://www.google.com/maps?q=' + sv.latitude + ',' + sv.longitude">
              Open in Google Maps
            </a>
          </div>
        } @else {
          <div class="empty">Select a vehicle with GPS coordinates to inspect its live security position.</div>
        }
      </div>
    </div>
  `,
  styles: [`
    .map-layout { display: grid; grid-template-columns: 340px 1fr; gap: 14px; min-height: 480px; }
    @media (max-width: 900px) { .map-layout { grid-template-columns: 1fr; } }
    .card { background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; overflow: hidden; }
    .map-list { padding: 10px; display: flex; flex-direction: column; gap: 8px; max-height: 500px; overflow-y: auto; }
    .map-item { text-align: left; border: 1px solid #e2e8f0; background: #fff; border-radius: 8px; padding: 10px; cursor: pointer; }
    .map-item.active { border-color: #0f766e; background: #f0fdfa; }
    .map-item-top { display: flex; justify-content: space-between; align-items: center; gap: 8px; margin-bottom: 4px; }
    .primary-cell { font-weight: 600; color: #0f172a; font-size: 13px; }
    .muted { color: #64748b; font-size: 12px; }
    .pill { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 11px; font-weight: 700; }
    .pill-ok { background: #dcfce7; color: #166534; }
    .pill-warn { background: #fef3c7; color: #92400e; }
    .pill-danger { background: #fee2e2; color: #991b1b; }
    .pill-muted { background: #e2e8f0; color: #475569; }
    .map-canvas-wrap { min-height: 480px; display: flex; flex-direction: column; justify-content: center; }
    .fallback-card { padding: 24px; text-align: center; }
    .btn-sm.primary { display: inline-block; margin-top: 10px; background: #0f766e; color: #fff; padding: 8px 14px; border-radius: 8px; text-decoration: none; font-weight: 600; font-size: 13px; }
    .empty { text-align: center; padding: 28px; color: #94a3b8; }
  `]
})
export class GuardianLiveMapComponent {
  @Input() vehicles: GuardianVehicleSummary[] = [];

  private readonly selectedVehicle = signal<GuardianVehicleSummary | null>(null);

  readonly selected = computed(() => this.selectedVehicle() ?? this.vehicles[0] ?? null);

  readonly center = computed<google.maps.LatLngLiteral | null>(() => {
    const v = this.selected();
    if (!v || v.latitude == null || v.longitude == null) return null;
    return { lat: v.latitude, lng: v.longitude };
  });

  get googleMapsAvailable(): boolean {
    return typeof window !== 'undefined' && Boolean((window as unknown as { google?: { maps?: unknown } }).google?.maps);
  }

  selectVehicle(v: GuardianVehicleSummary): void {
    this.selectedVehicle.set(v);
  }
}
