import { Component, OnInit, SecurityContext, inject } from '@angular/core';
import { NgIf } from '@angular/common';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { DomSanitizer } from '@angular/platform-browser';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';
import { WEBSITE_BRAND } from '../../core/brand';
import { CookieConsentService } from '../../core/cookie-consent.service';
import { WebsitePublicContentService } from '../../core/website-public-content.service';

@Component({
  selector: 'app-cookie-page',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, NgIf, WebsiteTranslatePipe],
  templateUrl: './cookie.page.html',
  styleUrl: './cookie.page.scss',
})
export class CookiePage implements OnInit {
  private readonly i18n = inject(WebsiteI18nService);
  readonly brand = WEBSITE_BRAND;
  private readonly seo = inject(WebsiteSeoService);
  private readonly cookies = inject(CookieConsentService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly sanitizer = inject(DomSanitizer);

  readonly lastUpdated = '10 September 2026';

  cmsTitle: string | null = null;
  cmsHtml: string | null = null;
  cmsVersion: string | null = null;

  /** The legal side-nav labels are keyed off each route. */
  legalLinkLabel(link: { path: string; label: string }): string {
    return this.i18n.t(`legal.nav.${link.path.replace(/^\//, '')}`, link.label);
  }

  readonly legalLinks = [
    { path: '/privacy-policy', label: 'Privacy Policy' },
    { path: '/cookie-policy', label: 'Cookie Policy' },
    { path: '/terms-and-conditions', label: 'Terms & Conditions' },
    { path: '/delete-account', label: 'Delete Account' },
  ] as const;

  ngOnInit(): void {
    this.seo.set(
      'Cookie Policy',
      'How SheikhGo uses cookies and how you can manage your preferences.',
      '/cookie-policy',
    );

    this.content.getLegal('Cookie').subscribe(doc => {
      if (!doc?.content?.trim()) return;
      this.cmsTitle = doc.title || 'Cookie Policy';
      this.cmsVersion = doc.version || null;
      this.cmsHtml = this.sanitizer.sanitize(SecurityContext.HTML, doc.content) ?? '';
      this.seo.set(this.cmsTitle, 'How SheikhGo uses cookies and how you can manage your preferences.', '/cookie-policy');
    });
  }

  openCookieSettings(): void {
    this.cookies.openCookieSettings();
  }
}
