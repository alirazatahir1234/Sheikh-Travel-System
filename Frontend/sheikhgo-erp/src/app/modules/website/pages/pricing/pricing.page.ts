import { Component, OnInit, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { CtaBandComponent } from '../../shared/cta-band.component';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';

@Component({
  selector: 'app-pricing-page',
  standalone: true,
  imports: [RouterLink, MatIconModule, CtaBandComponent, WebsiteTranslatePipe],
  templateUrl: './pricing.page.html',
  styleUrl: './pricing.page.scss',
})
export class PricingPage implements OnInit {
  private readonly seo = inject(WebsiteSeoService);
  readonly i18n = inject(WebsiteI18nService);

  /** GPS tracking & fleet plans (Pakistan): one-time price incl. tracker + yearly fee. */
  readonly trackerAnnualTiers = computed(() => {
    this.i18n.lang();
    const t = (key: string) => this.i18n.t(`pages.pricing.gpsPlan.${key}`);
    const plan = (
      id: 'basic' | 'premium' | 'pro',
      price: string,
      yearlyFee: string,
      featured: boolean,
      featuresLabel: string | undefined,
    ) => ({
      id,
      name: t(`${id}.name`),
      hardware: t(`${id}.hardware`),
      price,
      yearlyFee,
      featured,
      badge: featured ? t('badge') : undefined,
      featuresLabel,
      features: [1, 2, 3, 4, 5].map(n => t(`${id}.feature${n}`)),
    });
    return [
      plan('basic', '15,000', '10,000', false, undefined),
      plan('premium', '40,000', '20,000', true, t('includesBasicPlus')),
      plan('pro', '50,000', '25,000', false, t('includesPremiumPlus')),
    ] as const;
  });

  readonly tiers = computed(() => {
    this.i18n.lang();
    return [
      {
        id: 'starter',
        name: this.i18n.t('pages.pricing.starter.name'),
        fleet: this.i18n.t('pages.pricing.starter.fleet'),
        price: '20,000',
        priceNote: this.i18n.t('pages.pricing.starter.priceNote') as string | null,
        featured: false,
        badge: undefined as string | undefined,
        features: [
          this.i18n.t('pages.pricing.starter.feature1'),
          this.i18n.t('pages.pricing.starter.feature2'),
          this.i18n.t('pages.pricing.starter.feature3'),
          this.i18n.t('pages.pricing.starter.feature4'),
        ],
      },
      {
        id: 'pro',
        name: this.i18n.t('pages.pricing.pro.name'),
        fleet: this.i18n.t('pages.pricing.pro.fleet'),
        price: '45,000',
        priceNote: this.i18n.t('pages.pricing.pro.priceNote') as string | null,
        featured: true,
        badge: this.i18n.t('pages.pricing.pro.badge'),
        features: [
          this.i18n.t('pages.pricing.pro.feature1'),
          this.i18n.t('pages.pricing.pro.feature2'),
          this.i18n.t('pages.pricing.pro.feature3'),
          this.i18n.t('pages.pricing.pro.feature4'),
        ],
      },
      {
        id: 'enterprise',
        name: this.i18n.t('pages.pricing.enterprise.name'),
        fleet: this.i18n.t('pages.pricing.enterprise.fleet'),
        price: '70,000',
        priceNote: this.i18n.t('pages.pricing.enterprise.priceNote'),
        featured: false,
        badge: undefined as string | undefined,
        features: [
          this.i18n.t('pages.pricing.enterprise.feature1'),
          this.i18n.t('pages.pricing.enterprise.feature2'),
          this.i18n.t('pages.pricing.enterprise.feature3'),
          this.i18n.t('pages.pricing.enterprise.feature4'),
        ],
      },
    ] as const;
  });

  ngOnInit(): void {
    this.seo.set(
      this.i18n.t('pages.pricing.title'),
      this.i18n.t('pages.pricing.metaDescription'),
      '/pricing',
    );
  }
}
