import { age, barPct, budgetPct, healthTone, money, sparkPoints } from './service.util';

describe('service.util', () => {
  it('formats money in the company currency, never a default one', () => {
    expect(money(19000, 'PKR')).toBe('PKR 19,000');
    expect(money(6.8, 'pkr')).toBe('PKR 6.80');
    expect(money(184000, 'PKR', { compact: true })).toBe('PKR 184k');
    expect(money(2500, 'AED', { compact: true })).toBe('AED 2.5k');
    expect(money(1200, '')).toBe('1,200');
    expect(money(null, 'PKR')).toBe('—');
  });

  it('shows queue age in short units', () => {
    const now = Date.parse('2026-11-30T12:00:00Z');
    expect(age('2026-11-30T11:59:30Z', now)).toBe('just now');
    expect(age('2026-11-30T11:30:00Z', now)).toBe('30 min');
    expect(age('2026-11-30T10:00:00Z', now)).toBe('2 h');
    expect(age('2026-11-27T12:00:00Z', now)).toBe('3 d');
    expect(age(null, now)).toBe('—');
  });

  it('has no fake budget or bar values', () => {
    expect(budgetPct(184000, 250000)).toBe(74);
    expect(budgetPct(184000, null)).toBeNull();
    expect(barPct(31000, 62000)).toBe(50);
    expect(barPct(0, 0)).toBe(0);
  });

  it('tones health like the design legend and keeps no-data grey', () => {
    expect(healthTone(85).bg).toBe('#D6EFE6');
    expect(healthTone(55).bg).toBe('#FDE7C7');
    expect(healthTone(12).bg).toBe('#F7C9C4');
    expect(healthTone(null).bg).toBe('#EEF1F0');
  });

  it('draws trend lines only from real points', () => {
    expect(sparkPoints([null, 12.4, null])).toBe('');
    expect(sparkPoints([12.4, 12.2, 12.0], 96, 28)).toBe('0,2 48,14 96,26');
  });
});
