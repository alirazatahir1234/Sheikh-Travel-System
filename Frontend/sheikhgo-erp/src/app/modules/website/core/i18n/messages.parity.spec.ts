import { MESSAGES_AR } from './messages.ar';
import { MESSAGES_EN } from './messages.en';

/**
 * Keys whose Arabic value is deliberately identical to the English one:
 * product, brand and protocol names that are written in Latin script in Arabic
 * copy too. Anything else matching English means a missed translation.
 */
const UNTRANSLATED_BY_DESIGN = new Set<string>([
  'pages.pricing.starter.name',
  'pages.pricing.pro.name',
  'pages.pricing.enterprise.name',
  'home.v2.tab.ai.label',
  'home.v2.tab.ai.window',
  'home.v2.ai.eyebrow',
  'wa.fabLabel',
  'legal.privacy.p1',
  'legal.deleteAccount.p1',
  'pages.aiSolutions.group.surfaces.toastTitle',
  'pages.gpsAlerts.mock.vehicle',
  'pages.liveTracking.road.vehicle',
  'features.v2.hero.t3',
  'features.v2.hw.jimi',
  'features.v2.hw.queclink',
  'features.v2.hw.teltonika',
]);

/** Values short enough to be a bare product name, a code or a number. */
const isTrivial = (value: string): boolean => /^[A-Za-z0-9 .&·|/+()-]*$/.test(value);

describe('website message dictionaries', () => {
  it('has an Arabic entry for every English key', () => {
    const missing = Object.keys(MESSAGES_EN).filter(key => !(key in MESSAGES_AR));
    expect(missing).toEqual([]);
  });

  it('has no Arabic key that English does not define', () => {
    const orphans = Object.keys(MESSAGES_AR).filter(key => !(key in MESSAGES_EN));
    expect(orphans).toEqual([]);
  });

  it('never leaves an Arabic value empty', () => {
    const blank = Object.entries(MESSAGES_AR)
      .filter(([, value]) => !value || !value.trim())
      .map(([key]) => key);
    expect(blank).toEqual([]);
  });

  it('does not leave Arabic copy identical to the English source', () => {
    const untranslated = Object.entries(MESSAGES_AR)
      .filter(([key, value]) => value === MESSAGES_EN[key])
      .filter(([key, value]) => !UNTRANSLATED_BY_DESIGN.has(key) && !isTrivial(value))
      .map(([key]) => key);
    expect(untranslated).toEqual([]);
  });

  it('writes Arabic values in Arabic script', () => {
    const noArabicScript = Object.entries(MESSAGES_AR)
      .filter(([key]) => !UNTRANSLATED_BY_DESIGN.has(key))
      .filter(([, value]) => !isTrivial(value) && !/[؀-ۿ]/.test(value))
      .map(([key]) => key);
    expect(noArabicScript).toEqual([]);
  });
});
