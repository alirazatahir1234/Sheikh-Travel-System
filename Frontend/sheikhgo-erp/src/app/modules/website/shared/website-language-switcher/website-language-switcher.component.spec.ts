import { ComponentFixture, TestBed } from '@angular/core/testing';
import { WebsiteLanguageSwitcherComponent } from './website-language-switcher.component';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WEBSITE_LANGUAGE_STORAGE_KEY } from '../../core/i18n/website-language';

describe('WebsiteLanguageSwitcherComponent', () => {
  let fixture: ComponentFixture<WebsiteLanguageSwitcherComponent>;
  let i18n: WebsiteI18nService;

  const el = (selector: string): HTMLElement | null =>
    fixture.nativeElement.querySelector(selector);
  const options = (): HTMLElement[] =>
    Array.from(fixture.nativeElement.querySelectorAll('.lang-option'));
  const trigger = (): HTMLElement => el('.lang-trigger')!;
  const isOpen = (): boolean => trigger().getAttribute('aria-expanded') === 'true';

  beforeEach(async () => {
    localStorage.removeItem(WEBSITE_LANGUAGE_STORAGE_KEY);
    await TestBed.configureTestingModule({
      imports: [WebsiteLanguageSwitcherComponent],
    }).compileComponents();
    fixture = TestBed.createComponent(WebsiteLanguageSwitcherComponent);
    i18n = TestBed.inject(WebsiteI18nService);
    i18n.setLanguage('en');
    fixture.detectChanges();
  });

  afterEach(() => {
    localStorage.removeItem(WEBSITE_LANGUAGE_STORAGE_KEY);
    document.documentElement.dir = 'ltr';
    document.documentElement.lang = 'en';
  });

  it('starts closed and shows the current language on the trigger', () => {
    expect(isOpen()).toBe(false);
    expect(el('.lang-code')!.textContent!.trim()).toBe('EN');
    expect(trigger().getAttribute('aria-haspopup')).toBe('listbox');
  });

  it('opens and closes when the trigger is clicked', () => {
    trigger().click();
    fixture.detectChanges();
    expect(isOpen()).toBe(true);

    trigger().click();
    fixture.detectChanges();
    expect(isOpen()).toBe(false);
  });

  it('lists every language with its own name and marks the selected one', () => {
    trigger().click();
    fixture.detectChanges();

    const names = options().map(o => o.querySelector('.lang-option-name')!.textContent!.trim());
    expect(names).toEqual(['English', 'العربية', 'Deutsch']);

    const selected = options().filter(o => o.getAttribute('aria-selected') === 'true');
    expect(selected.length).toBe(1);
    expect(selected[0].id).toBe('website-language-option-en');
  });

  it('tags each language name with its own lang attribute', () => {
    trigger().click();
    fixture.detectChanges();
    const arabic = options()[1].querySelector('.lang-option-name')!;
    // Without this the browser picks a Latin face for Arabic and the direction is wrong.
    expect(arabic.getAttribute('lang')).toBe('ar');
    expect(arabic.getAttribute('dir')).toBe('auto');
  });

  it('switches the language and closes when an option is picked', () => {
    trigger().click();
    fixture.detectChanges();

    options()[1].click();
    fixture.detectChanges();

    expect(i18n.lang()).toBe('ar');
    expect(isOpen()).toBe(false);
    expect(el('.lang-code')!.textContent!.trim()).toBe('AR');
  });

  it('closes on Escape without changing the language', () => {
    trigger().click();
    fixture.detectChanges();

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();

    expect(isOpen()).toBe(false);
    expect(i18n.lang()).toBe('en');
  });

  it('closes when a click lands outside the switcher', () => {
    trigger().click();
    fixture.detectChanges();

    document.body.click();
    fixture.detectChanges();

    expect(isOpen()).toBe(false);
  });

  it('stays open when a click lands inside the menu', () => {
    trigger().click();
    fixture.detectChanges();

    el('.lang-menu')!.click();
    fixture.detectChanges();

    expect(isOpen()).toBe(true);
  });

  it('opens on ArrowDown from the trigger', () => {
    trigger().dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    fixture.detectChanges();
    expect(isOpen()).toBe(true);
  });

  it('moves the focused option with the arrow keys', () => {
    trigger().click();
    fixture.detectChanges();

    options()[0].focus();
    options()[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    fixture.detectChanges();
    expect(document.activeElement).toBe(options()[1]);

    options()[1].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp', bubbles: true }));
    fixture.detectChanges();
    expect(document.activeElement).toBe(options()[0]);
  });

  it('wraps from the last option round to the first', () => {
    trigger().click();
    fixture.detectChanges();

    const last = options()[options().length - 1];
    last.focus();
    last.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    fixture.detectChanges();

    expect(document.activeElement).toBe(options()[0]);
  });

  it('only exposes the options to the tab order while it is open', () => {
    expect(options().map(o => o.getAttribute('tabindex'))).toEqual(['-1', '-1', '-1']);

    trigger().click();
    fixture.detectChanges();

    expect(options().map(o => o.getAttribute('tabindex'))).toEqual(['0', '0', '0']);
  });
});
