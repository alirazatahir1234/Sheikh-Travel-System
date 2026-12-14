import { Injectable, NgZone, inject, signal } from '@angular/core';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { Subject, Subscription } from 'rxjs';
import { PositionDto } from '../../../core/models/gps-tracking.model';
import { GpsRealtimeService } from '../../../core/services/gps-realtime.service';
import { applyPosition } from './erp-bridge';
import { VehicleLive } from './models';

/**
 * Live positions for the fleet-v2 screens, on top of the ERP's existing TrackingHub connection
 * (GpsRealtimeService, `dispatchers` group). The hub only sends positions, so the last full
 * VehicleLive we loaded is remembered and each position is merged into it and re-classified
 * with the same rule the ERP uses (resolveFleetStatus).
 */
@Injectable({ providedIn: 'root' })
export class FleetLiveService {
  private readonly zone = inject(NgZone);
  private readonly hub = inject(GpsRealtimeService);
  private readonly known = new Map<number, VehicleLive>();
  private sub?: Subscription;
  private stateSub?: Subscription;
  private refs = 0;

  readonly connected = signal(false);
  readonly vehicle$ = new Subject<VehicleLive>();
  /** Emitted after this browser changes an assignment, so open timelines refresh. */
  readonly assignment$ = new Subject<{ id: number; number: string; change: string }>();

  constructor() {
    // Platform users get every company's positions (platform dispatchers group): forget the
    // previous company's vehicles on a switch so none of them is merged into the new screens.
    inject(TenantContextService).companyChanged$.subscribe(() => this.known.clear());
  }

  /** The adapter calls this with every VehicleLive it returns, so hub positions can be merged. */
  remember(list: VehicleLive[]): void { for (const v of list) this.known.set(v.id, v); }

  acquire(): void {
    this.refs++;
    if (this.refs > 1) return;
    this.stateSub = this.hub.connectionState$.subscribe((s) => this.zone.run(() => this.connected.set(s === 'connected')));
    this.sub = this.hub.locationUpdates$.subscribe((p) => this.onPosition(p));
    void this.hub.connect({ asDispatcher: true }).catch(() => this.zone.run(() => this.connected.set(false)));
  }

  release(): void {
    this.refs = Math.max(0, this.refs - 1);
    if (this.refs > 0) return;
    this.sub?.unsubscribe();
    this.stateSub?.unsubscribe();
    void this.hub.releaseDispatcher();
  }

  private onPosition(p: PositionDto): void {
    const prev = this.known.get(p.vehicleId);
    if (!prev) return;
    const next = applyPosition(prev, p);
    this.known.set(next.id, next);
    this.zone.run(() => this.vehicle$.next(next));
  }
}
