import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { WEBSITE_BRAND, WEBSITE_CONTACT_PHONES, WebsiteContactPhone } from '../../core/brand';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteTranslatePipe } from '../website-translate.pipe';

const KEY_PREFIX = 'pages.pricing.pk';

/** The packages are a fixed Pakistan price list, so the currency is not a tenant setting. */
export const PK_PACKAGE_CURRENCY = 'PKR';

export interface PkPackageDefinition {
  id: 'basic' | 'premium' | 'pro';
  /** Package price as printed on the flyer. */
  price: string;
  yearlyFee: string;
  featured: boolean;
  /** Shows the "Everything in <lower package>, plus:" line above the features. */
  inherits: boolean;
  featureCount: number;
}

/**
 * Pakistan GPS tracking & fleet packages, exactly as printed on the sales flyer.
 * Marketing copy only: these are not the plans the platform bills.
 */
export const PK_PACKAGES: readonly PkPackageDefinition[] = [
  { id: 'basic', price: '15,000', yearlyFee: '10,000', featured: false, inherits: false, featureCount: 5 },
  { id: 'premium', price: '40,000', yearlyFee: '20,000', featured: true, inherits: true, featureCount: 5 },
  { id: 'pro', price: '50,000', yearlyFee: '25,000', featured: false, inherits: true, featureCount: 5 },
];

/** Every dictionary key this section reads, so a test can check each language has them all. */
export const PK_PACKAGE_MESSAGE_KEYS: readonly string[] = [
  ...['kicker', 'title', 'lead', 'yearlyFee', 'x3.badge', 'x3.title', 'x3.text', 'audience', 'contact'].map(
    key => `${KEY_PREFIX}.${key}`,
  ),
  ...PK_PACKAGES.flatMap(pkg => [
    `${KEY_PREFIX}.${pkg.id}.name`,
    `${KEY_PREFIX}.${pkg.id}.hardware`,
    ...(pkg.featured ? [`${KEY_PREFIX}.${pkg.id}.badge`] : []),
    ...(pkg.inherits ? [`${KEY_PREFIX}.${pkg.id}.inherits`] : []),
    ...Array.from({ length: pkg.featureCount }, (_, i) => `${KEY_PREFIX}.${pkg.id}.feature${i + 1}`),
  ]),
];

/** Self-contained pricing section: Basic / Premium / Pro packages for Pakistan. */
@Component({
  selector: 'app-pk-packages',
  standalone: true,
  imports: [RouterLink, MatIconModule, WebsiteTranslatePipe],
  templateUrl: './pk-packages.component.html',
  styleUrl: './pk-packages.component.scss',
})
export class PkPackagesComponent {
  private readonly i18n = inject(WebsiteI18nService);

  readonly currency = PK_PACKAGE_CURRENCY;
  readonly contactPhones: readonly WebsiteContactPhone[] = WEBSITE_CONTACT_PHONES;
  readonly contactEmail = WEBSITE_BRAND.salesEmail;

  readonly packages = computed(() => {
    this.i18n.lang();
    const t = (key: string) => this.i18n.t(`${KEY_PREFIX}.${key}`);
    return PK_PACKAGES.map(pkg => ({
      id: pkg.id,
      price: pkg.price,
      yearlyFee: pkg.yearlyFee,
      featured: pkg.featured,
      name: t(`${pkg.id}.name`),
      badge: pkg.featured ? t(`${pkg.id}.badge`) : null,
      hardware: t(`${pkg.id}.hardware`),
      inherits: pkg.inherits ? t(`${pkg.id}.inherits`) : null,
      features: Array.from({ length: pkg.featureCount }, (_, i) => t(`${pkg.id}.feature${i + 1}`)),
    }));
  });
}
