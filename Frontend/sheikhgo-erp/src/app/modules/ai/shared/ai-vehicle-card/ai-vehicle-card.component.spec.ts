import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { AiAnswerCard } from '../../../../core/services/ai-platform.service';
import { AuthService } from '../../../../core/services/auth.service';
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
      { kind: 'live_map', label: 'Track live', route: '/gps-tracking/live', queryParams: { vehicleId: '2005' } },
      {
        kind: 'playback', label: 'History', route: '/gps-tracking/history',
        queryParams: { vehicleId: '2005', preset: 'custom', from: '2026-11-29T19:00:00Z', to: '2026-11-30T11:40:00Z' }
      },
      { kind: 'alerts', label: 'Alerts', route: '/gps-tracking/alerts', queryParams: { vehicleId: '2005', tab: 'events' } },
      { kind: 'assign_trip', label: 'Assign trip', route: '/trips/new', queryParams: { vehicleId: '2005', driverId: '41' } },
      { kind: 'bad', label: 'Bad', route: 'https://evil.example', queryParams: {} }
    ],
    ...over
  });

  let permissions: string[];

  beforeEach(() => {
    permissions = ['Trip.Create'];
    TestBed.configureTestingModule({
      imports: [AiVehicleCardComponent],
      providers: [
        provideRouter([]),
        provideNoopAnimations(),
        { provide: AuthService, useValue: { hasPermission: (p: string) => permissions.includes(p) } }
      ]
    });
    fixture = TestBed.createComponent(AiVehicleCardComponent);
  });

  const render = (c: AiAnswerCard): HTMLElement => {
    fixture.componentRef.setInput('card', c);
    fixture.detectChanges();
    return fixture.nativeElement;
  };

  const facts = (el: HTMLElement): Record<string, string> =>
    Object.fromEntries(
      Array.from(el.querySelectorAll('.vcard__fact')).map(f => [
        f.querySelector('dt')?.textContent?.trim() ?? '',
        f.querySelector('dd')?.textContent?.replace(/\s+/g, ' ').trim() ?? ''
      ])
    );

  it('shows plate, model, status, the four facts and the driver with a call link', () => {
    const el = render(card({
      latitude: 32.26137, longitude: 74.66131, address: 'Pasrur, Punjab, Pakistan',
      model: 'Toyota Hiace 2022', driverId: 41, driverName: 'Ahmed Khan', driverPhone: '0300-1234567',
      lastUpdateUtc: new Date(Date.now() - 60_000).toISOString()
    }));

    expect(el.querySelector('.vcard__title strong')?.textContent).toContain('BWY 217');
    expect(el.querySelector('.vcard__title span')?.textContent).toContain('Toyota Hiace 2022');
    expect(el.querySelector('.vcard__chip')?.textContent).toContain('Parked');
    expect(el.querySelector('.vcard__place')?.textContent).toContain('Pasrur, Punjab');
    expect(el.querySelector<HTMLAnchorElement>('.vcard__open')?.href)
      .toBe('https://www.google.com/maps/search/?api=1&query=32.261370,74.661310');

    const f = facts(el);
    expect(f['Location']).toBe('Pasrur');
    expect(f['Speed']).toBe('0 km/h');
    expect(f['GPS coordinates']).toBe('32.2614°N, 74.6613°E');
    expect(f['Last update']).toMatch(/^\d{1,2}:\d{2} [AP]M$/);

    expect(el.querySelector('.vcard__avatar')?.textContent?.trim()).toBe('AK');
    expect(el.querySelector('.vcard__who strong')?.textContent).toContain('Ahmed Khan');
    expect(el.querySelector<HTMLAnchorElement>('.vcard__call')?.getAttribute('href')).toBe('tel:03001234567');
  });

  it('shows Track live, History and Assign trip, in that order, with their links', () => {
    const el = render(card());
    const links = Array.from(el.querySelectorAll<HTMLAnchorElement>('a.vcard__btn'));

    expect(links.map(a => a.textContent?.trim())).toEqual(['my_locationTrack live', 'historyHistory', 'alt_routeAssign trip']);
    expect(links[0].classList).toContain('vcard__btn--primary');
    expect(links[0].getAttribute('href')).toBe('/gps-tracking/live?vehicleId=2005');
    expect(links[1].getAttribute('href')).toContain('/gps-tracking/history?vehicleId=2005&preset=custom&from=2026-11-29T19:00:00Z');
    expect(links[2].getAttribute('href')).toBe('/trips/new?vehicleId=2005&driverId=41');
  });

  it('hides Assign trip from users who cannot create trips', () => {
    permissions = [];
    const el = render(card());
    expect(Array.from(el.querySelectorAll('a.vcard__btn')).map(a => a.textContent?.trim()))
      .toEqual(['my_locationTrack live', 'historyHistory']);
  });

  it('without a position or driver: no map, "No driver assigned", an age badge for an old fix', () => {
    const el = render(card());
    expect(el.querySelector('.vcard__nomap')).not.toBeNull();
    expect(el.querySelector('.vcard__open')).toBeNull();
    expect(el.querySelector('.vcard__who strong')?.textContent).toContain('No driver assigned');
    expect(el.querySelector('.vcard__call')).toBeNull();
    expect(el.querySelector('.vcard__fresh')?.textContent?.trim()).toBe('5 h ago');
    expect(el.querySelector('.vcard__title span')?.textContent).toContain('Corolla');
  });

  it('draws the mini map when the vehicle has a position', async () => {
    fixture.componentRef.setInput('card', card({ latitude: 32.2615, longitude: 74.6613 }));
    fixture.detectChanges();
    await fixture.componentInstance.ngAfterViewInit();
    expect(fixture.nativeElement.querySelector('.vcard__map.leaflet-container')).not.toBeNull();
  });
});
