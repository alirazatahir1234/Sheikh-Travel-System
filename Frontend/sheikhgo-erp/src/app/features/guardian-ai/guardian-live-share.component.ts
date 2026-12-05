import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { AppConfigService } from '../../core/services/app-config.service';
import { TheftIncident } from './guardian-ai.service';

@Component({
  selector: 'app-guardian-live-share',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="share-page">
      <div class="share-card">
        <p class="eyebrow">SHEIKHGO GUARDIAN AI · LIVE RECOVERY SHARE</p>
        @if (loading()) {
          <p class="muted">Loading incident telemetry...</p>
        } @else if (error()) {
          <div class="error">{{ error() }}</div>
        } @else if (incident(); as inc) {
          <h1>{{ inc.incidentNumber }}</h1>
          <p class="vehicle">{{ inc.vehicleName }} ({{ inc.plateNumber }})</p>
          <div class="status-row">
            <span class="pill">{{ inc.status }}</span>
            <span class="muted">IMEI: {{ inc.deviceImei || '—' }}</span>
          </div>
          <div class="meta-grid">
            <div>
              <span class="label">Last Known Coordinates</span>
              <strong>
                {{ inc.lastKnownLatitude != null ? (inc.lastKnownLatitude + ', ' + inc.lastKnownLongitude) : 'Unavailable' }}
              </strong>
            </div>
            <div>
              <span class="label">Last Known Address</span>
              <strong>{{ inc.lastKnownAddress || '—' }}</strong>
            </div>
            <div>
              <span class="label">Reported At</span>
              <strong>{{ inc.reportedAt | date:'medium' }}</strong>
            </div>
            <div>
              <span class="label">Police Reference</span>
              <strong>{{ inc.policeReportReference || 'Pending' }}</strong>
            </div>
          </div>
          @if (inc.lastKnownLatitude != null && inc.lastKnownLongitude != null) {
            <a
              class="map-btn"
              target="_blank"
              rel="noopener noreferrer"
              [href]="'https://www.google.com/maps?q=' + inc.lastKnownLatitude + ',' + inc.lastKnownLongitude">
              Open Live Coordinates in Google Maps
            </a>
          }
          <p class="advisory">
            Safety advisory: coordinate with local law enforcement rather than pursuing suspected thieves personally.
          </p>
        }
      </div>
    </div>
  `,
  styles: [`
    .share-page { min-height: 100vh; background: #0f172a; display: flex; align-items: center; justify-content: center; padding: 24px; }
    .share-card { background: #fff; border-radius: 16px; max-width: 560px; width: 100%; padding: 28px; box-shadow: 0 20px 45px rgba(0,0,0,0.28); }
    .eyebrow { font-size: 11px; font-weight: 700; letter-spacing: 0.08em; color: #0f766e; margin: 0 0 6px; }
    h1 { margin: 0; font-size: 24px; color: #0f172a; }
    .vehicle { margin: 4px 0 14px; font-weight: 600; color: #334155; }
    .status-row { display: flex; gap: 12px; align-items: center; margin-bottom: 18px; }
    .pill { background: #fee2e2; color: #991b1b; padding: 4px 10px; border-radius: 999px; font-size: 12px; font-weight: 700; }
    .muted { color: #64748b; font-size: 13px; }
    .meta-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-bottom: 20px; }
    .label { display: block; font-size: 11px; color: #64748b; text-transform: uppercase; margin-bottom: 2px; }
    .map-btn { display: inline-block; background: #0f766e; color: #fff; text-decoration: none; font-weight: 600; padding: 10px 16px; border-radius: 8px; }
    .advisory { margin: 16px 0 0; font-size: 12px; color: #475569; }
    .error { color: #b91c1c; font-weight: 600; }
  `]
})
export class GuardianLiveShareComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  private readonly appConfig = inject(AppConfigService);

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly incident = signal<TheftIncident | null>(null);

  ngOnInit(): void {
    const token = this.route.snapshot.paramMap.get('token');
    if (!token) {
      this.error.set('Invalid live-share link.');
      this.loading.set(false);
      return;
    }

    this.http.get<TheftIncident>(`${this.appConfig.apiUrl}/guardian-ai/incidents/share/${encodeURIComponent(token)}`).subscribe({
      next: (inc) => {
        this.incident.set(inc);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('This live-share recovery link has expired or is invalid.');
        this.loading.set(false);
      }
    });
  }
}
