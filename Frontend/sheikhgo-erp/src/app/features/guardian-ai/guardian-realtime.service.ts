import { Injectable, OnDestroy, inject } from '@angular/core';
import { Subject } from 'rxjs';
import * as signalR from '@microsoft/signalr';
import { AppConfigService } from '../../core/services/app-config.service';
import { AuthService } from '../../core/services/auth.service';
import { signalRLogging } from '../../core/utils/signalr-logging';

export interface GuardianRealtimeEvent {
  eventName: 'ReceiveGuardianEvent' | 'SocEscalationReceived';
  payload: Record<string, unknown>;
}

function isAlive(state: signalR.HubConnectionState): boolean {
  return state === signalR.HubConnectionState.Connected
    || state === signalR.HubConnectionState.Connecting
    || state === signalR.HubConnectionState.Reconnecting;
}

@Injectable({ providedIn: 'root' })
export class GuardianRealtimeService implements OnDestroy {
  private readonly appConfig = inject(AppConfigService);
  private readonly auth = inject(AuthService);

  private hub?: signalR.HubConnection;
  private readonly events$ = new Subject<GuardianRealtimeEvent>();
  private readonly connected$ = new Subject<boolean>();

  readonly events = this.events$.asObservable();
  readonly connectionState = this.connected$.asObservable();

  async connect(): Promise<void> {
    const current = this.hub;
    if (current && isAlive(current.state)) {
      // One live connection is enough: connected, or already on its way (connecting / reconnecting).
      this.connected$.next(current.state === signalR.HubConnectionState.Connected);
      return;
    }

    const hubUrl = this.appConfig.apiUrl.replace(/\/api\/?$/, '/hubs/guardian');
    const hub = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, { accessTokenFactory: () => this.auth.getToken() ?? '' })
      .configureLogging(signalRLogging())
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .build();
    this.hub = hub;

    // A connection replaced by a newer one (page left and reopened) must not report state or events.
    hub.onreconnected(() => this.reportState(hub, true));
    hub.onreconnecting(() => this.reportState(hub, false));
    hub.onclose(() => this.reportState(hub, false));

    hub.on('ReceiveGuardianEvent', (payload: Record<string, unknown>) => {
      if (this.hub === hub) this.events$.next({ eventName: 'ReceiveGuardianEvent', payload });
    });

    hub.on('SocEscalationReceived', (payload: Record<string, unknown>) => {
      if (this.hub === hub) this.events$.next({ eventName: 'SocEscalationReceived', payload });
    });

    try {
      await hub.start();
      this.reportState(hub, true);
    } catch {
      this.reportState(hub, false);
    }
  }

  async disconnect(): Promise<void> {
    const hub = this.hub;
    if (!hub) return;
    // Let go of it before the stop finishes: a connect() that arrives meanwhile builds its own
    // connection, and this stop can no longer wipe that newer one out (it used to leak it).
    this.hub = undefined;
    this.connected$.next(false);
    try {
      await hub.stop();
    } catch { /* ignore */ }
  }

  private reportState(hub: signalR.HubConnection, connected: boolean): void {
    if (this.hub === hub) this.connected$.next(connected);
  }

  ngOnDestroy(): void {
    void this.disconnect();
    this.events$.complete();
    this.connected$.complete();
  }
}
