import { AfterViewInit, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { MatIconModule } from '@angular/material/icon';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsitePublicContentService } from '../../core/website-public-content.service';
import { WEBSITE_WHATSAPP_DIGITS } from '../../core/brand';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';
import {
  FEATURE_APPS,
  FEATURE_ENTERPRISE,
  FEATURE_FAQ,
  FEATURE_HARDWARE,
  FEATURE_INDUSTRIES,
  FEATURE_JUMPS,
  FEATURE_SUITES,
} from './features.content';

@Component({
  selector: 'app-features-page',
  standalone: true,
  imports: [RouterLink, MatIconModule, WebsiteTranslatePipe],
  templateUrl: './features.page.html',
  styleUrl: './features.page.scss',
})
export class FeaturesPage implements OnInit, AfterViewInit, OnDestroy {
  private readonly seo = inject(WebsiteSeoService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly route = inject(ActivatedRoute);
  private fragmentSub?: Subscription;

  readonly whatsappUrl = `https://wa.me/${WEBSITE_WHATSAPP_DIGITS}`;
  readonly jumps = FEATURE_JUMPS;
  readonly suites = FEATURE_SUITES;
  readonly apps = FEATURE_APPS;
  readonly hardware = FEATURE_HARDWARE;
  readonly enterprise = FEATURE_ENTERPRISE;
  readonly industries = FEATURE_INDUSTRIES;
  readonly faq = FEATURE_FAQ;

  private static readonly SEO_TITLE = 'Platform features | SheikhGo Nexus fleet management';
  private static readonly SEO_DESCRIPTION =
    'Live GPS tracking, trips and bookings, maintenance, fuel, invoicing, driver safety and SheikhGo AI in one fleet platform, on web, Android and iOS.';

  ngOnInit(): void {
    this.seo.set(FeaturesPage.SEO_TITLE, FeaturesPage.SEO_DESCRIPTION, '/features');
    // CMS can still override the page's meta title/description.
    this.content.getPage('features').subscribe(page => {
      if (page?.page?.metaTitle || page?.page?.metaDescription) {
        this.seo.set(
          page.page.metaTitle || FeaturesPage.SEO_TITLE,
          page.page.metaDescription || FeaturesPage.SEO_DESCRIPTION,
        );
      }
    });
  }

  ngAfterViewInit(): void {
    this.fragmentSub = this.route.fragment.subscribe(fragment => {
      if (!fragment) return;
      setTimeout(() => document.getElementById(fragment)?.scrollIntoView({ behavior: 'smooth', block: 'start' }), 0);
    });
  }

  ngOnDestroy(): void {
    this.fragmentSub?.unsubscribe();
  }
}
