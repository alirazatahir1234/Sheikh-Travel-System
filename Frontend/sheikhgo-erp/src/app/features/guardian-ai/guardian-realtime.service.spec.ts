import { TestBed } from '@angular/core/testing';
import * as signalR from '@microsoft/signalr';
import { AppConfigService } from '../../core/services/app-config.service';
import { AuthService } from '../../core/services/auth.service';
import { GuardianRealtimeEvent, GuardianRealtimeService } from './guardian-realtime.service';

interface Deferred {
  promise: Promise<void>;
  resolve: () => void;
  reject: (reason?: unknown) => void;
}

function deferred(): Deferred {
  let resolve!: () => void;
  let reject!: (reason?: unknown) => void;
  const promise = new Promise<void>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

/** Stand-in for a SignalR connection whose start and stop finish only when the test says so. */
class FakeHub {
  state = signalR.HubConnectionState.Disconnected;
  readonly starting = deferred();
  readonly stopping = deferred();
  private readonly handlers = new Map<string, (payload: Record<string, unknown>) => void>();
  private closed?: () => void;

  readonly start = jasmine.createSpy('start').and.callFake(() => {
    this.state = signalR.HubConnectionState.Connecting;
    return this.starting.promise.then(() => {
      this.state = signalR.HubConnectionState.Connected;
    });
  });

  readonly stop = jasmine.createSpy('stop').and.callFake(() => {
    this.state = signalR.HubConnectionState.Disconnecting;
    return this.stopping.promise.then(() => {
      this.state = signalR.HubConnectionState.Disconnected;
      this.closed?.();
    });
  });

  on(name: string, handler: (payload: Record<string, unknown>) => void): void {
    this.handlers.set(name, handler);
  }

  onclose(handler: () => void): void {
    this.closed = handler;
  }

  onreconnecting(): void { /* not used by these tests */ }
  onreconnected(): void { /* not used by these tests */ }

  push(name: string, payload: Record<string, unknown>): void {
    this.handlers.get(name)?.(payload);
  }
}

describe('GuardianRealtimeService (one live connection, no leak when the page is left and reopened)', () => {
  let service: GuardianRealtimeService;
  let hubs: FakeHub[];
  let states: boolean[];
  let events: GuardianRealtimeEvent[];

  beforeEach(() => {
    hubs = [];
    spyOn(signalR.HubConnectionBuilder.prototype, 'build').and.callFake(() => {
      const hub = new FakeHub();
      hubs.push(hub);
      return hub as unknown as signalR.HubConnection;
    });
    TestBed.configureTestingModule({
      providers: [
        { provide: AppConfigService, useValue: { apiUrl: 'https://api.example.test/api' } },
        { provide: AuthService, useValue: { getToken: () => 'token' } },
      ],
    });
    service = TestBed.inject(GuardianRealtimeService);
    states = [];
    events = [];
    service.connectionState.subscribe((connected) => states.push(connected));
    service.events.subscribe((event) => events.push(event));
  });

  it('reports the connection as live once it has started', async () => {
    const connecting = service.connect();
    hubs[0].starting.resolve();
    await connecting;

    expect(states[states.length - 1]).toBeTrue();
  });

  it('reports not live when the connection cannot start, so the page keeps refreshing on its timer', async () => {
    const connecting = service.connect();
    hubs[0].starting.reject(new Error('negotiation failed'));
    await connecting;

    expect(states[states.length - 1]).toBeFalse();
  });

  it('does not open a second connection while the first is still connecting', async () => {
    const first = service.connect();
    const second = service.connect();
    hubs[0].starting.resolve();
    await Promise.all([first, second]);

    expect(hubs.length).toBe(1);
    expect(states[states.length - 1]).toBeTrue();
  });

  it('keeps the new connection when the old one finishes stopping after the page was reopened', async () => {
    const firstConnect = service.connect();
    hubs[0].starting.resolve();
    await firstConnect;

    // Page left: the stop is still running when the page is opened again.
    const leaving = service.disconnect();
    const reopening = service.connect();
    expect(hubs.length).toBe(2);
    hubs[1].starting.resolve();
    await reopening;

    hubs[0].stopping.resolve();
    await leaving;

    // The late stop of the old connection must not flip the state back or drop the new connection.
    expect(states[states.length - 1]).toBeTrue();

    hubs[1].push('ReceiveGuardianEvent', { type: 'SecurityAlertRaised' });
    hubs[0].push('ReceiveGuardianEvent', { type: 'late event from the closed connection' });
    expect(events.map((event) => event.payload['type'])).toEqual(['SecurityAlertRaised']);

    // Leaving again stops the connection that is actually open (it used to be left running).
    const leavingAgain = service.disconnect();
    hubs[1].stopping.resolve();
    await leavingAgain;
    expect(hubs[1].stop).toHaveBeenCalledTimes(1);
    expect(states[states.length - 1]).toBeFalse();
  });
});
