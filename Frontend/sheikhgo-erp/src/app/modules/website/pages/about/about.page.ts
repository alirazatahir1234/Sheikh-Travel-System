import { Component, OnInit, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../../shared/cta-band.component';
import { SoftwareConsultancyComponent } from '../../shared/software-consultancy/software-consultancy.component';
import { WebsiteSeoService } from '../../core/seo.service';
import { WEBSITE_BRAND } from '../../core/brand';
import { WebsitePublicContentService } from '../../core/website-public-content.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';

@Component({
  selector: 'app-about-page',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, SoftwareConsultancyComponent, WebsiteTranslatePipe],
  template: `
    <section class="page-hero">
      <div class="container">
        <span class="section-kicker" style="color:#99f6e4">{{ 'pages.about.kicker' | wsTranslate: 'Company' }}</span>
        <h1>{{ displayTitle }}</h1>
        <p>{{ displayLead }}</p>
      </div>
    </section>
    <section class="section section-band-white">
      <div class="container prose premium-card" style="padding:2rem 2.25rem">
        @if (bodyHtml) {
          <div [innerHTML]="bodyHtml"></div>
        } @else {
          <h2>{{ 'pages.about.aboutTitle' | wsTranslate: 'About SheikhGo' }}</h2>
          <p>{{ aboutBody }}</p>
          <h2>{{ 'pages.about.missionTitle' | wsTranslate: 'Mission' }}</h2>
          <p>
            {{
              'pages.about.missionBody'
                | wsTranslate
                  : 'To simplify transportation and fleet operations through intelligent technology, real-time data and automation.'
            }}
          </p>
          <h2>{{ 'pages.about.visionTitle' | wsTranslate: 'Vision' }}</h2>
          <p>
            {{
              'pages.about.visionBody'
                | wsTranslate
                  : 'A single platform where fleet operators, travel businesses and enterprise teams run day-to-day operations with clarity, control and trustworthy location intelligence.'
            }}
          </p>
          <h2>{{ 'pages.about.techTitle' | wsTranslate: 'Technology' }}</h2>
          <p>
            {{
              'pages.about.techBody'
                | wsTranslate
                  : 'SheikhGo connects GPS devices through Traccar into a dedicated GPS engine, then surfaces live tracking, history, alerts and operational workflows in SheikhGo Nexus and mobile apps — with role-based access and tenant isolation.'
            }}
          </p>
        }
        <a routerLink="/contact" class="btn btn-primary" style="margin-top:1.5rem">{{ 'common.contactUs' | wsTranslate: 'Contact us' }}</a>
      </div>
    </section>
    <app-software-consultancy />
    <app-cta-band />
  `,
  styles: `
    .prose { max-width: 720px; }
    h2 { font-size: 1.25rem; margin: 1.75rem 0 .6rem; }
    p { color: var(--sg-muted); }
  `,
})
export class AboutPage implements OnInit {
  readonly brand = WEBSITE_BRAND;
  private readonly seo = inject(WebsiteSeoService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly i18n = inject(WebsiteI18nService);

  pageTitle = `About ${WEBSITE_BRAND.companyName}`;
  pageLead = 'Building intelligent technology for transportation and fleet operations.';
  bodyHtml: string | null = null;
  /** True once the CMS supplied its own hero copy, which outranks the i18n catalogue. */
  private cmsTitle = false;
  private cmsLead = false;

  /** The CMS is English-only, so its copy wins only when it actually supplied some. */
  get displayTitle(): string {
    return this.cmsTitle ? this.pageTitle : this.i18n.t('pages.about.title', this.pageTitle);
  }

  get displayLead(): string {
    return this.cmsLead ? this.pageLead : this.i18n.t('pages.about.lead', this.pageLead);
  }

  /** Interpolates the company name, so it cannot live in the template as a plain key. */
  get aboutBody(): string {
    return this.i18n
      .t(
        'pages.about.aboutBody',
        'SheikhGo is an intelligent fleet and travel management platform from {company}. It brings vehicles, drivers, trips, GPS tracking, maintenance, fuel and operations together so teams can move smarter and travel further.',
      )
      .replace('{company}', this.brand.companyName);
  }

  ngOnInit(): void {
    this.seo.set(
      'About',
      `About ${WEBSITE_BRAND.companyName} — fleet software and software consultancy for websites, web apps, ERP, e-commerce, and mobile.`,
      '/about',
    );

    this.content.getPage('about').subscribe(page => {
      if (!page?.page) return;
      if (page.page.title) {
        this.pageTitle = page.page.title;
        this.cmsTitle = true;
      }
      if (page.page.description) {
        this.pageLead = page.page.description;
        this.cmsLead = true;
      }
      if (page.page.metaTitle || page.page.metaDescription) {
        this.seo.set(page.page.metaTitle || this.pageTitle, page.page.metaDescription || this.pageLead);
      }
      const hero = this.content.sectionByType(page.sections, 'Hero');
      if (hero?.content) this.bodyHtml = hero.content;
      if (hero?.title) {
        this.pageTitle = hero.title;
        this.cmsTitle = true;
      }
      if (hero?.subtitle) {
        this.pageLead = hero.subtitle;
        this.cmsLead = true;
      }
    });
  }
}
