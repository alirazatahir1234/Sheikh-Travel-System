import { TestBed } from '@angular/core/testing';
import { DOCUMENT } from '@angular/common';
import { WebsiteI18nService } from './website-i18n.service';
import { WEBSITE_LANGUAGE_STORAGE_KEY } from './i18n/website-language';

describe('WebsiteI18nService', () => {
  let doc: Document;

  const make = (): WebsiteI18nService => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [WebsiteI18nService] });
    return TestBed.inject(WebsiteI18nService);
  };

  beforeEach(() => {
    localStorage.removeItem(WEBSITE_LANGUAGE_STORAGE_KEY);
    doc = TestBed.inject(DOCUMENT);
    doc.documentElement.dir = 'ltr';
    doc.documentElement.lang = 'en';
  });

  afterEach(() => {
    localStorage.removeItem(WEBSITE_LANGUAGE_STORAGE_KEY);
    doc.documentElement.dir = 'ltr';
    doc.documentElement.lang = 'en';
  });

  it('starts in English and left-to-right', () => {
    const i18n = make();
    i18n.applyToDocument();
    expect(i18n.lang()).toBe('en');
    expect(doc.documentElement.dir).toBe('ltr');
  });

  it('does not touch the document until the website shell asks it to', () => {
    localStorage.setItem(WEBSITE_LANGUAGE_STORAGE_KEY, 'ar');
    const i18n = make();
    // The ERP is English-only, so merely constructing the service must not
    // mirror the whole app.
    expect(i18n.lang()).toBe('ar');
    expect(doc.documentElement.dir).toBe('ltr');
    i18n.applyToDocument();
    expect(doc.documentElement.dir).toBe('rtl');
  });

  it('restores the ERP default when the website shell is left', () => {
    const i18n = make();
    i18n.setLanguage('ar');
    expect(doc.documentElement.dir).toBe('rtl');
    i18n.resetDocument();
    expect(doc.documentElement.dir).toBe('ltr');
    expect(doc.documentElement.lang).toBe('en');
    // The visitor's choice is remembered even though the document was reset.
    expect(i18n.lang()).toBe('ar');
  });

  it('switches the document to Arabic and right-to-left', () => {
    const i18n = make();
    i18n.setLanguage('ar');
    expect(i18n.lang()).toBe('ar');
    expect(doc.documentElement.lang).toBe('ar');
    expect(doc.documentElement.dir).toBe('rtl');
  });

  it('returns to left-to-right when leaving Arabic', () => {
    const i18n = make();
    i18n.setLanguage('ar');
    i18n.setLanguage('en');
    expect(doc.documentElement.dir).toBe('ltr');
    expect(doc.documentElement.lang).toBe('en');
  });

  it('remembers the choice for the next visit', () => {
    make().setLanguage('ar');
    const next = make();
    next.applyToDocument();
    expect(next.lang()).toBe('ar');
    expect(doc.documentElement.dir).toBe('rtl');
  });

  it('serves English until a lazily loaded dictionary arrives, then the translation', async () => {
    const i18n = make();
    const english = i18n.t('nav.home');
    i18n.setLanguage('ar');

    // Arabic is a lazy chunk, so the very first read still returns English.
    expect(i18n.t('nav.home')).toBe(english);

    await i18n.whenLanguageReady('ar');

    const arabic = i18n.t('nav.home');
    expect(arabic).not.toBe(english);
    expect(arabic).toMatch(/[\u0600-\u06FF]/);
  });

  it('falls back to English for a key the active language does not define', async () => {
    const i18n = make();
    i18n.setLanguage('de');
    await i18n.whenLanguageReady('de');
    // German has no 'home.v2.*' keys, so it must fall back to the English text.
    expect(i18n.t('home.v2.hero.mockTitle')).toBe('Live map');
  });


  it('returns the supplied fallback for a key no dictionary defines', () => {
    expect(make().t('nope.not.a.key', 'Fallback text')).toBe('Fallback text');
  });
});
