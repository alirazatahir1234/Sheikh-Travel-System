import { Component, DestroyRef, OnChanges, inject, input } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NgClass } from '@angular/common';
import { MatIconModule } from '@angular/material/icon';
import { Router } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { AuthService } from '../../../../core/services/auth.service';
import { GpsTrackingService } from '../../../../core/services/gps-tracking.service';
import { CommandActivityItem, CommandDevice } from '../../../../core/models/gps-tracking.model';
import { TenantDatePipe } from '../../../../shared/pipes/tenant-date.pipe';

/**
 * Vehicle / tracker page — Immobiliser panel (design page 10): engine state, the last engine
 * command, the banner (Awaiting approval / Armed / Immobilised) and the actions. Sending always
 * happens in the Command Center, where the safety checks, reason and typed plate live.
 */
@Component({
  selector: 'app-immobiliser-panel',
  standalone: true,
  imports: [NgClass, MatIconModule, TenantDatePipe],
  template: `
    @if (visible) {
      <section class="imm">
        <div class="imm-head">
          <h2>Immobiliser</h2>
          <span class="imm-state" [ngClass]="stateClass">{{ stateLabel }}</span>
        </div>

        @if (device?.engineState === 'AwaitingApproval' && lastEngine) {
          <div class="imm-banner amber">
            <b>Awaiting approval</b> · requested {{ lastEngine.requestedAt | tenantDate:'d MMM, HH:mm' }}
            by {{ lastEngine.requestedByName || lastEngine.requestedBy || 'system' }}@if (lastEngine.reason) { · “{{ lastEngine.reason }}” }
          </div>
        } @else if (device?.engineState === 'Armed') {
          <div class="imm-banner teal"><b>Armed</b> · {{ lastEngine?.armedReason || 'will immobilise once the vehicle is slow enough' }}</div>
        } @else if (device?.engineState === 'Immobilised' && lastEngine) {
          <div class="imm-banner red">
            <b>Immobilised</b> since {{ (lastEngine.completedAt || lastEngine.requestedAt) | tenantDate:'d MMM, HH:mm' }}
            by {{ lastEngine.approvedByName || lastEngine.requestedByName || lastEngine.requestedBy || 'system' }}
          </div>
        }

        @if (lastEngine) {
          <p class="imm-last">Last engine command: <b>{{ lastEngine.label }}</b> · {{ lastEngine.requestedAt | tenantDate:'d MMM y, HH:mm' }}</p>
        } @else {
          <p class="imm-last">No engine command has been sent to this tracker.</p>
        }

        <div class="imm-actions">
          @if (device?.engineState === 'Immobilised' || device?.engineState === 'Armed' || device?.engineState === 'AwaitingApproval') {
            <button type="button" class="btn btn-primary" (click)="open('engineResume')"><mat-icon>power</mat-icon> Restore engine</button>
          } @else {
            <button type="button" class="btn btn-danger" (click)="open('engineStop')"><mat-icon>power_off</mat-icon> Immobilise</button>
          }
          <button type="button" class="btn btn-secondary" (click)="open(null)"><mat-icon>settings_remote</mat-icon> More commands</button>
        </div>
      </section>
    }
  `,
  styles: [`
    .imm { background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; padding: 16px 18px; margin-bottom: 16px; }
    .imm-head { display: flex; align-items: center; justify-content: space-between; gap: 12px; }
    .imm-head h2 { margin: 0; font-size: 1rem; }
    .imm-state { font-size: 12px; font-weight: 700; padding: 3px 10px; border-radius: 999px; }
    .st-green { background: #f0fdf4; color: #15803d; }
    .st-amber { background: #fffbeb; color: #b45309; }
    .st-red { background: #fef2f2; color: #b91c1c; }
    .imm-banner { margin-top: 12px; padding: 10px 12px; border-radius: 8px; font-size: 13px; }
    .imm-banner.amber { background: #fff7e6; color: #7c4a03; }
    .imm-banner.teal { background: #e6f6f4; color: #0f5e57; }
    .imm-banner.red { background: #fde8e8; color: #7f1d1d; }
    .imm-last { color: #475569; font-size: 13px; margin: 12px 0; }
    .imm-actions { display: flex; flex-wrap: wrap; gap: 8px; }
    .btn { display: inline-flex; align-items: center; gap: 6px; height: 36px; padding: 0 14px; border-radius: 8px;
      border: 1px solid #e2e8f0; background: #fff; font: inherit; font-weight: 600; cursor: pointer; }
    .btn mat-icon { font-size: 18px; width: 18px; height: 18px; }
    .btn-primary { background: #0f766e; border-color: #0f766e; color: #fff; }
    .btn-danger { background: #dc2626; border-color: #dc2626; color: #fff; }
  `]
})
export class ImmobiliserPanelComponent implements OnChanges {
  private readonly gps = inject(GpsTrackingService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly gpsDeviceId = input.required<number>();
  readonly supportsEngineCutoff = input(false);

  device: CommandDevice | null = null;
  lastEngine: CommandActivityItem | null = null;

  get visible(): boolean {
    return this.supportsEngineCutoff() && this.auth.hasPermission('Gps.CommandView') && !!this.device;
  }

  get stateLabel(): string {
    switch (this.device?.engineState) {
      case 'Immobilised': return 'Immobilised';
      case 'Armed': return 'Cut-off armed';
      case 'AwaitingApproval': return 'Awaiting approval';
      case 'Sending': return 'Cut-off sending';
      default: return 'Engine enabled';
    }
  }

  get stateClass(): string {
    switch (this.device?.engineState) {
      case 'Immobilised': return 'st-red';
      case 'Armed': case 'AwaitingApproval': case 'Sending': return 'st-amber';
      default: return 'st-green';
    }
  }

  ngOnChanges(): void {
    const id = this.gpsDeviceId();
    if (!id || !this.supportsEngineCutoff() || !this.auth.hasPermission('Gps.CommandView')) return;
    forkJoin({
      devices: this.gps.getCommandDevices().pipe(catchError(() => of([] as CommandDevice[]))),
      activity: this.gps.getCommandActivity({ gpsDeviceId: id, page: 1, pageSize: 30 }).pipe(catchError(() => of(null)))
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe(({ devices, activity }) => {
      this.device = (devices || []).find(d => d.id === id) ?? null;
      this.lastEngine = (activity?.items ?? []).find(a => a.commandType === 'engineStop' || a.commandType === 'engineResume') ?? null;
    });
  }

  open(command: string | null): void {
    const queryParams: Record<string, string | number> = { deviceId: this.gpsDeviceId() };
    if (command) queryParams['command'] = command;
    void this.router.navigate(['/gps-tracking/commands'], { queryParams });
  }
}
