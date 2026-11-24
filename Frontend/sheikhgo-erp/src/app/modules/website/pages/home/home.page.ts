import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { WebsiteSeoService } from '../../core/seo.service';
import { NEXUS_DASHBOARD_IMAGE } from '../../core/site-catalog';
import {
  CORPORATE_INDUSTRIES,
  CORPORATE_PORTFOLIO,
  CORPORATE_PRODUCTS,
  CORPORATE_SERVICES,
  DELIVERY_PROCESS,
  TECHNOLOGY_STACK,
  WHY_SHEIKHGO,
} from '../../core/corporate-content';
import { WebsitePublicContentService } from '../../core/website-public-content.service';
import { NexusDemoModalComponent } from '../../shared/nexus-demo-modal/nexus-demo-modal.component';
import { MobileAppPromoComponent } from '../../shared/mobile-app-promo/mobile-app-promo.component';
import { NexusDemoModalMode } from '../../core/demo-media';
import { WebsiteGoogleAnalyticsService } from '../../core/website-google-analytics.service';

@Component({
  selector: 'app-home-page',
  standalone: true,
  imports: [RouterLink, MatIconModule, NexusDemoModalComponent, MobileAppPromoComponent],
  templateUrl: './corporate-home.page.html',
  styleUrl: './corporate-home.page.scss',
})
export class HomePage implements OnInit {
  private static readonly HOME_SEO_TITLE =
    'SheikhGo Technologies | Software Engineering, AI & Digital Transformation';
  private static readonly HOME_SEO_DESCRIPTION =
    'SheikhGo Technologies engineers custom software, web and mobile applications, enterprise ERP, AI automation and fleet solutions for growing businesses.';

  private readonly seo = inject(WebsiteSeoService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly analytics = inject(WebsiteGoogleAnalyticsService);

  readonly nexusDashboardSrc = NEXUS_DASHBOARD_IMAGE.src;
  readonly nexusDashboardAlt = NEXUS_DASHBOARD_IMAGE.alt;
  readonly demoModalOpen = signal(false);
  readonly demoModalMode = signal<NexusDemoModalMode>('erp');
  readonly corporateServices = CORPORATE_SERVICES;
  readonly corporateProducts = CORPORATE_PRODUCTS;
  readonly industries = CORPORATE_INDUSTRIES;
  readonly portfolio = CORPORATE_PORTFOLIO;
  readonly technologyStack = TECHNOLOGY_STACK;
  readonly deliveryProcess = DELIVERY_PROCESS;
  readonly whySheikhGo = WHY_SHEIKHGO;

  ngOnInit(): void {
    this.seo.set(HomePage.HOME_SEO_TITLE, HomePage.HOME_SEO_DESCRIPTION, '/');

    this.content.getHome().subscribe(home => {
      if (!home?.settings) return;
      if (home.settings.defaultMetaTitle || home.settings.defaultMetaDescription) {
        const cmsTitle = home.settings.defaultMetaTitle?.trim();
        const cmsDescription = home.settings.defaultMetaDescription?.trim();
        const legacyFleetMetadata =
          /fleet|gps|vehicle|travel|mobility/i.test(cmsTitle ?? '') ||
          /manage\s+(?:fleet operations|vehicles,\s*drivers)|gps tracking|vehicle rentals?/i.test(cmsDescription ?? '');
        this.seo.set(
          legacyFleetMetadata ? HomePage.HOME_SEO_TITLE : cmsTitle || HomePage.HOME_SEO_TITLE,
          legacyFleetMetadata ? HomePage.HOME_SEO_DESCRIPTION : cmsDescription || HomePage.HOME_SEO_DESCRIPTION,
          '/',
        );
      }
    });
  }

  openDemoModal(): void {
    this.demoModalMode.set('erp');
    this.demoModalOpen.set(true);
  }

  openPromoModal(): void {
    this.demoModalMode.set('promo');
    this.demoModalOpen.set(true);
  }

  openMobilePromoModal(): void {
    this.analytics.trackEvent('mobile_promo_video_open', {
      source: 'home',
      video: 'sheikhgo-nexus-mobile-promo',
    });
    this.demoModalMode.set('mobile');
    this.demoModalOpen.set(true);
  }

  closeDemoModal(): void {
    this.demoModalOpen.set(false);
  }
}
