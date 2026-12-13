import { Component, computed, inject } from '@angular/core';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteMarket, WebsiteMarketService } from '../../core/website-market.service';
import { WebsiteSelectMenuComponent, WebsiteSelectOption } from '../website-select-menu/website-select-menu.component';

const MARKETS: readonly { value: WebsiteMarket; key: string }[] = [
  { value: 'intl', key: 'Intl' },
  { value: 'aed', key: 'Aed' },
  { value: 'pk', key: 'Pk' },
];

/** Header currency dropdown (display currency for prices). */
@Component({
  selector: 'app-website-currency-switcher',
  standalone: true,
  imports: [WebsiteSelectMenuComponent],
  template: `
    <app-website-select-menu
      icon="payments"
      [options]="options()"
      [value]="market.market()"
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
export class WebsiteCurrencySwitcherComponent {
  readonly i18n = inject(WebsiteI18nService);
  readonly market = inject(WebsiteMarketService);

  /** Recomputed when the page language changes, so the full names follow it. */
  readonly options = computed<readonly WebsiteSelectOption[]>(() => {
    this.i18n.lang();
    return MARKETS.map(m => ({
      value: m.value,
      short: this.i18n.t(`pages.pricing.market${m.key}Short`),
      label: this.i18n.t(`pages.pricing.market${m.key}`),
    }));
  });

  readonly label = computed(() => {
    this.i18n.lang();
    return this.i18n.t('pages.pricing.marketLabel');
  });

  pick(value: string): void {
    this.market.setMarket(value as WebsiteMarket);
  }
}
