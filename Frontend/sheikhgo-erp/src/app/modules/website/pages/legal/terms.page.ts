import { Component, OnInit, SecurityContext, inject } from '@angular/core';
import { NgIf } from '@angular/common';
import { DomSanitizer } from '@angular/platform-browser';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WEBSITE_BRAND } from '../../core/brand';
import { WebsitePublicContentService } from '../../core/website-public-content.service';

@Component({
  selector: 'app-terms-page',
  standalone: true,
  imports: [NgIf, WebsiteTranslatePipe],
  templateUrl: './terms.page.html',
  styleUrl: './terms.page.scss',
})
export class TermsPage implements OnInit {
  readonly brand = WEBSITE_BRAND;
  private readonly seo = inject(WebsiteSeoService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly sanitizer = inject(DomSanitizer);

  private readonly i18n = inject(WebsiteI18nService);

  /** Both paragraphs interpolate the company name, so they cannot be bare keys. */
  get ipBody(): string {
    return this.i18n
      .t(
        'legal.terms.ipBody',
        'SheikhGo software, branding, and related materials remain the property of {company} / SheikhGo or its licensors. You receive a limited, non-exclusive right to use the services as provided.',
      )
      .replace('{company}', this.brand.companyName);
  }

  /** Interpolates the company name, so it cannot sit in the template as a bare key. */
  get introBody(): string {
    return this.i18n
      .t(
        'legal.terms.intro',
        'These Terms & Conditions govern your access to and use of SheikhGo, including the SheikhGo Fleet application, website, and related services operated by {company} / SheikhGo.',
      )
      .replace('{company}', this.brand.companyName);
  }

  readonly version = '1.0';
  readonly lastUpdated = '10 September 2026';
  readonly websiteUrl = 'https://www.sheikhgo.com';

  cmsTitle: string | null = null;
  cmsHtml: string | null = null;
  cmsVersion: string | null = null;

  ngOnInit(): void {
    this.seo.set(
      'Terms & Conditions',
      'Terms of use for SheikhGo Fleet and related services.',
      '/terms-and-conditions',
    );

    this.content.getLegal('Terms').subscribe(doc => {
      if (!doc?.content?.trim()) return;
      this.cmsTitle = doc.title || 'Terms & Conditions';
      this.cmsVersion = doc.version || null;
      this.cmsHtml = this.sanitizer.sanitize(SecurityContext.HTML, doc.content) ?? '';
      this.seo.set(this.cmsTitle, 'Terms of use for SheikhGo Fleet and related services.', '/terms-and-conditions');
    });
  }
}
