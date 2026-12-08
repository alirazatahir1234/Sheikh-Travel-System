import { Component, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import {
  NEXUS_MOBILE_PROMO_POSTER,
  NEXUS_MOBILE_PROMO_TITLE,
} from '../../core/demo-media';
import {
  MOBILE_APP_BENEFIT,
  MOBILE_APP_DOWNLOAD_PATH,
  MOBILE_APP_NAME,
  MOBILE_APP_STORE_LINKS,
  MobileAppStoreId,
  MobileAppStoreLink,
  isMobileAppAvailable,
} from '../../core/mobile-app';
import { WebsiteGoogleAnalyticsService } from '../../core/website-google-analytics.service';
import { WebsiteTranslatePipe } from '../website-translate.pipe';
import { NexusDemoModalComponent } from '../nexus-demo-modal/nexus-demo-modal.component';

/** Cohesive mobile-app promo: portrait thumbnail → modal, per-phone links to the download page, Book a Demo. */
@Component({
  selector: 'app-mobile-app-promo',
  standalone: true,
  imports: [RouterLink, MatIconModule, WebsiteTranslatePipe, NexusDemoModalComponent],
  templateUrl: './mobile-app-promo.component.html',
  styleUrl: './mobile-app-promo.component.scss',
})
export class MobileAppPromoComponent {
  /** Full homepage section vs compact tracking-page banner. */
  readonly variant = input<'section' | 'banner'>('section');

  /** Analytics `source` param (home | live-tracking | gps-tracking). */
  readonly analyticsSource = input<string>('home');

  readonly appName = MOBILE_APP_NAME;
  readonly appBenefit = MOBILE_APP_BENEFIT;
  readonly storeLinks = MOBILE_APP_STORE_LINKS;
  /** Both phone buttons open the download page, which lists every real install option. */
  readonly downloadPath = MOBILE_APP_DOWNLOAD_PATH;
  readonly posterSrc = NEXUS_MOBILE_PROMO_POSTER;
  readonly videoTitle = NEXUS_MOBILE_PROMO_TITLE;

  readonly modalOpen = signal(false);

  private readonly analytics = inject(WebsiteGoogleAnalyticsService);

  openVideo(): void {
    this.analytics.trackEvent('mobile_promo_video_open', {
      source: this.analyticsSource(),
      video: 'sheikhgo-nexus-mobile-promo',
    });
    this.modalOpen.set(true);
  }

  closeModal(): void {
    this.modalOpen.set(false);
  }

  onStoreActivate(link: MobileAppStoreLink): void {
    this.analytics.trackEvent('mobile_app_store_click', {
      store: link.id,
      status: this.isAvailable(link) ? 'live' : 'placeholder',
      source: this.analyticsSource(),
    });
  }

  /** True when the phone type has a real install option (file, test link or store listing). */
  isAvailable(link: MobileAppStoreLink): boolean {
    return isMobileAppAvailable(link.id);
  }

  storeLabelKey(id: MobileAppStoreId): string {
    return id === 'ios' ? 'mobileApp.platform.ios' : 'mobileApp.platform.android';
  }

  storeStatusKey(link: MobileAppStoreLink): string {
    return this.isAvailable(link) ? 'mobileApp.store.get' : 'mobileApp.store.comingSoon';
  }
}
