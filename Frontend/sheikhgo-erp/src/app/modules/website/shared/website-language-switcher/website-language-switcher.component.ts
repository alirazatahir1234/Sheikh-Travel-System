import { Component, computed, inject } from '@angular/core';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WEBSITE_LANGUAGES, WebsiteLanguage } from '../../core/i18n/website-language';
import { WebsiteSelectMenuComponent, WebsiteSelectOption } from '../website-select-menu/website-select-menu.component';

/** Each language is listed in its own script, so a visitor can find theirs whatever the page language is. */
const NATIVE_NAMES: Record<WebsiteLanguage, string> = {
  en: 'English',
  ar: 'العربية',
  de: 'Deutsch',
};

/** Header language dropdown. */
@Component({
  selector: 'app-website-language-switcher',
  standalone: true,
  imports: [WebsiteSelectMenuComponent],
  template: `
    <app-website-select-menu
      icon="language"
      [options]="options"
      [value]="i18n.lang()"
      [ariaLabel]="label()"
      (valueChange)="pick($event)"
    />
  `,
  styles: `
    :host {
      display: inline-flex;
      flex-shrink: 0;
      position: relative;
      z-index: 2;
    }
  `,
})
export class WebsiteLanguageSwitcherComponent {
  readonly i18n = inject(WebsiteI18nService);

  readonly options: readonly WebsiteSelectOption[] = WEBSITE_LANGUAGES.map(l => ({
    value: l.code,
    short: l.nativeLabel,
    label: NATIVE_NAMES[l.code],
    lang: l.code,
  }));

  readonly label = computed(() => {
    this.i18n.lang();
    return this.i18n.t('lang.switchLabel');
  });

  pick(code: string): void {
    this.i18n.setLanguage(code as WebsiteLanguage);
  }
}
