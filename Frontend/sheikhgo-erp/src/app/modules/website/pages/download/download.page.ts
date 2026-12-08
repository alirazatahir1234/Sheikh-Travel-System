import { DOCUMENT, NgTemplateOutlet } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import {
  MOBILE_APP_DOWNLOADS,
  MOBILE_APP_DOWNLOAD_PATH,
  MOBILE_APP_NAME,
  MobileAppDownloads,
  VisitorDevice,
  detectVisitorDevice,
  formatFileSize,
  isInAppBrowser,
} from '../../core/mobile-app';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteGoogleAnalyticsService } from '../../core/website-google-analytics.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';

export type MobileAppDownloadChannel = 'apk' | 'play' | 'testflight' | 'appstore';

/** Public page listing every real way to install the mobile app, per phone type. */
@Component({
  selector: 'app-download-page',
  standalone: true,
  imports: [RouterLink, MatIconModule, NgTemplateOutlet, WebsiteTranslatePipe],
  templateUrl: './download.page.html',
  styleUrl: './download.page.scss',
})
export class DownloadPage implements OnInit {
  private readonly seo = inject(WebsiteSeoService);
  private readonly i18n = inject(WebsiteI18nService);
  private readonly analytics = inject(WebsiteGoogleAnalyticsService);
  private readonly document = inject(DOCUMENT);

  readonly appName = MOBILE_APP_NAME;

  /** Signals so the unit test can exercise every availability state. */
  readonly downloads = signal<MobileAppDownloads>(MOBILE_APP_DOWNLOADS);
  readonly device = signal<VisitorDevice>('other');
  readonly inAppBrowser = signal(false);

  readonly apk = computed(() => this.downloads().android.apk);
  readonly apkSize = computed(() => formatFileSize(this.apk()?.sizeBytes ?? 0));

  /** Release date in the visitor's chosen website language. */
  readonly apkReleased = computed(() => {
    const iso = this.apk()?.releasedOn;
    if (!iso) return '';
    const date = new Date(`${iso}T00:00:00Z`);
    if (Number.isNaN(date.getTime())) return '';
    return new Intl.DateTimeFormat(this.i18n.lang(), {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
      timeZone: 'UTC',
    }).format(date);
  });

  ngOnInit(): void {
    this.seo.set(
      this.i18n.t('download.seoTitle'),
      this.i18n.t('download.seoDescription'),
      MOBILE_APP_DOWNLOAD_PATH,
    );

    const nav = this.document.defaultView?.navigator;
    if (nav) {
      this.device.set(detectVisitorDevice(nav.userAgent, nav.maxTouchPoints));
      this.inAppBrowser.set(isInAppBrowser(nav.userAgent));
    }
  }

  track(channel: MobileAppDownloadChannel): void {
    this.analytics.trackEvent('mobile_app_store_click', {
      store: channel === 'apk' || channel === 'play' ? 'android' : 'ios',
      channel,
      status: 'live',
      source: 'download',
      version: channel === 'apk' ? this.apk()?.version : undefined,
    });
  }
}
