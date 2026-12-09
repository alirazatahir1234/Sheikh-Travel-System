import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { AiAnswerCard } from '../../../../core/services/ai-platform.service';
import { AiVehicleCardComponent } from './ai-vehicle-card.component';

describe('AiVehicleCardComponent', () => {
  let fixture: ComponentFixture<AiVehicleCardComponent>;

  const card = (over: Partial<AiAnswerCard> = {}): AiAnswerCard => ({
    kind: 'vehicle',
    vehicleId: 2005,
    plate: 'BWY 217',
    name: 'Corolla',
    status: 'Parked',
    latitude: null,
    longitude: null,
    address: 'Pasrur, Punjab',
    speedKmh: 0,
    ignition: false,
    lastUpdateUtc: new Date(Date.now() - 5 * 3_600_000).toISOString(),
    actions: [
      { kind: 'live_map', label: 'Live Map', route: '/gps-tracking/live', queryParams: { vehicleId: '2005' } },
      {
        kind: 'playback', label: 'Playback', route: '/gps-tracking/history',
        queryParams: { vehicleId: '2005', preset: 'custom', from: '2026-11-29T19:00:00Z', to: '2026-11-30T11:40:00Z' }
      },
      { kind: 'alerts', label: 'Alerts', route: '/gps-tracking/alerts', queryParams: { vehicleId: '2005', tab: 'events' } },
      { kind: 'bad', label: 'Bad', route: 'https://evil.example', queryParams: {} }
    ],
    ...over
  });

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [AiVehicleCardComponent],
      providers: [provideRouter([]), provideNoopAnimations()]
    });
    fixture = TestBed.createComponent(AiVehicleCardComponent);
  });

  it('shows plate, status, address, ignition, "5 h ago" and the three in-app buttons', () => {
    fixture.componentRef.setInput('card', card());
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;

    expect(el.querySelector('.vcard__title strong')?.textContent).toContain('BWY 217');
    expect(el.querySelector('.vcard__chip')?.textContent).toContain('Parked');
    expect(el.textContent).toContain('Pasrur, Punjab');
    expect(el.textContent).toContain('5 h ago');
    expect(el.querySelector('.vcard__fresh')?.textContent?.trim()).toBe('Offline');
    expect(el.querySelector('.vcard__nomap')).not.toBeNull();

    const links = Array.from(el.querySelectorAll<HTMLAnchorElement>('a.vcard__btn'));
    expect(links.map(a => a.textContent?.trim())).toEqual(['mapLive Map', 'play_circlePlayback', 'notificationsAlerts']);
    expect(links[0].getAttribute('href')).toBe('/gps-tracking/live?vehicleId=2005');
    expect(links[1].getAttribute('href')).toContain('/gps-tracking/history?vehicleId=2005&preset=custom&from=2026-11-29T19:00:00Z');
    expect(links[2].getAttribute('href')).toBe('/gps-tracking/alerts?vehicleId=2005&tab=events');
  });

  it('renders the mini map region when the vehicle has a position', () => {
    fixture.componentRef.setInput('card', card({ latitude: 32.2615, longitude: 74.6613 }));
    fixture.detectChanges();
    // Google Static Maps <img> when a key is configured, otherwise the grey placeholder — either way a map region, and never the "no position" state.
    expect(fixture.nativeElement.querySelector('.vcard__map')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.vcard__nomap')).toBeNull();
  });
});
