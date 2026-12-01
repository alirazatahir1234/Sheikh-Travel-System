import {
  agoLabel,
  cardStatusMeta,
  coordinatesLabel,
  freshness,
  ignitionLabel,
  initials,
  isSafeRoute,
  placeLabel,
  speedLabel,
  telHref
} from './ai-vehicle-card.util';

describe('ai-vehicle-card.util', () => {
  const now = new Date('2026-11-30T11:40:00Z');

  it('says how long ago the last fix was', () => {
    expect(agoLabel('2026-11-30T11:40:00Z', now)).toBe('just now');
    expect(agoLabel('2026-11-30T11:28:00Z', now)).toBe('12 min ago');
    expect(agoLabel('2026-11-30T06:40:00Z', now)).toBe('5 h ago');
    expect(agoLabel('2026-11-30T06:20:00', now)).toBe('5 h 20 min ago'); // no Z = UTC from the API
    expect(agoLabel('2026-11-28T11:40:00Z', now)).toBe('2 days ago');
    expect(agoLabel(null, now)).toBe('');
  });

  it('marks telemetry Live, Stale or Offline', () => {
    expect(freshness('2026-11-30T11:37:00Z', now)).toBe('Live');
    expect(freshness('2026-11-30T11:20:00Z', now)).toBe('Stale');
    expect(freshness('2026-11-30T06:40:00Z', now)).toBe('Offline');
    expect(freshness(null, now)).toBe('Offline');
  });

  it('labels status, ignition and speed', () => {
    expect(cardStatusMeta('Parked').label).toBe('Parked');
    expect(cardStatusMeta('SOS').fg).toBe('#B91C1C');
    expect(cardStatusMeta('weird').label).toBe('Unknown');
    expect(ignitionLabel(true)).toBe('On');
    expect(ignitionLabel(null)).toBe('—');
    expect(speedLabel(42.6)).toBe('43 km/h');
    expect(speedLabel(null)).toBe('—');
  });

  it('follows only in-app routes', () => {
    expect(isSafeRoute('/gps-tracking/history')).toBeTrue();
    expect(isSafeRoute('https://evil.example')).toBeFalse();
    expect(isSafeRoute('//evil.example')).toBeFalse();
    expect(isSafeRoute('javascript:alert(1)')).toBeFalse();
  });

  it('writes coordinates with hemispheres', () => {
    expect(coordinatesLabel(32.26137, 74.66131)).toBe('32.2614°N, 74.6613°E');
    expect(coordinatesLabel(-33.9, -70.65)).toBe('33.9000°S, 70.6500°W');
    expect(coordinatesLabel(null, 74)).toBe('');
  });

  it('shortens an address to a place', () => {
    expect(placeLabel('Pasrur, Punjab, Pakistan', 1)).toBe('Pasrur');
    expect(placeLabel('Pasrur, Punjab, Pakistan', 2)).toBe('Pasrur, Punjab');
    expect(placeLabel(' , Sialkot', 2)).toBe('Sialkot');
    expect(placeLabel(null, 2)).toBe('');
  });

  it('makes driver initials and a dialable tel: link', () => {
    expect(initials('Ahmed Khan')).toBe('AK');
    expect(initials('Muhammad Ali Raza')).toBe('MR');
    expect(initials('Ahmed')).toBe('AH');
    expect(initials('  ')).toBe('');
    expect(telHref('0300-123 4567')).toBe('tel:03001234567');
    expect(telHref('+92 300 1234567')).toBe('tel:+923001234567');
    expect(telHref('n/a')).toBe('');
  });
});
