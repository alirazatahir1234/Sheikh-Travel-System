import { agoLabel, cardStatusMeta, freshness, ignitionLabel, isSafeRoute, speedLabel } from './ai-vehicle-card.util';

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
});
