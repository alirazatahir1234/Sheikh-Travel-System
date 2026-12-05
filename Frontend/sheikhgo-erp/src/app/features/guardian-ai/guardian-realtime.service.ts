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
    if (this.hub?.state === signalR.HubConnectionState.Connected) {
      this.connected$.next(true);
      return;
    }

    const hubUrl = this.appConfig.apiUrl.replace(/\/api\/?$/, '/hubs/guardian');
    this.hub = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, { accessTokenFactory: () => this.auth.getToken() ?? '' })
      .configureLogging(signalRLogging())
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .build();

    this.hub.onreconnected(() => this.connected$.next(true));
    this.hub.onreconnecting(() => this.connected$.next(false));
    this.hub.onclose(() => this.connected$.next(false));

    this.hub.on('ReceiveGuardianEvent', (payload: Record<string, unknown>) => {
      this.events$.next({ eventName: 'ReceiveGuardianEvent', payload });
    });

    this.hub.on('SocEscalationReceived', (payload: Record<string, unknown>) => {
      this.events$.next({ eventName: 'SocEscalationReceived', payload });
    });

    try {
      await this.hub.start();
      this.connected$.next(true);
    } catch {
      this.connected$.next(false);
    }
  }

  async disconnect(): Promise<void> {
    if (!this.hub) return;
    try {
      await this.hub.stop();
    } catch { /* ignore */ }
    this.hub = undefined;
    this.connected$.next(false);
  }

  ngOnDestroy(): void {
    void this.disconnect();
    this.events$.complete();
    this.connected$.complete();
  }
}
