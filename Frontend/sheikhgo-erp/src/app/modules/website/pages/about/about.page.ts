import { Component, OnInit, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CtaBandComponent } from '../../shared/cta-band.component';
import { SoftwareConsultancyComponent } from '../../shared/software-consultancy/software-consultancy.component';
import { WebsiteSeoService } from '../../core/seo.service';
import { WEBSITE_BRAND } from '../../core/brand';
import { WebsitePublicContentService } from '../../core/website-public-content.service';

@Component({
  selector: 'app-about-page',
  standalone: true,
  imports: [RouterLink, CtaBandComponent, SoftwareConsultancyComponent],
  template: `
    <section class="page-hero">
      <div class="container">
        <span class="section-kicker" style="color:#99f6e4">Company</span>
        <h1>{{ pageTitle }}</h1>
        <p>{{ pageLead }}</p>
      </div>
    </section>
    <section class="section section-band-white">
      <div class="container prose premium-card" style="padding:2rem 2.25rem">
        @if (bodyHtml) {
          <div [innerHTML]="bodyHtml"></div>
        } @else {
          <h2>About SheikhGo Technologies</h2>
          <p>
            {{ brand.companyName }} is a software engineering and IT consultancy company focused on custom software,
            web and mobile applications, enterprise platforms, AI innovation and digital transformation.
            SheikhGo Nexus is our independent GPS tracking and fleet management product division.
          </p>
          <h2>Mission</h2>
          <p>
            To help organizations solve practical business problems with thoughtful software, reliable engineering and
            responsible use of emerging technology.
          </p>
          <h2>Vision</h2>
          <p>
            Build digital products and business systems that make complex work clearer, more connected and easier to improve.
          </p>
          <h2>Technology</h2>
          <p>
            Our current product engineering includes .NET services, Angular web applications and Flutter mobile apps.
            We confirm project-specific architecture, integrations and hosting requirements during discovery.
          </p>
        }
        <a routerLink="/contact" class="btn btn-primary" style="margin-top:1.5rem">Contact us</a>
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

  pageTitle = `About ${WEBSITE_BRAND.companyName}`;
  pageLead = 'Software engineering, AI innovation and digital transformation for growing businesses.';
  bodyHtml: string | null = null;

  ngOnInit(): void {
    this.seo.set(
      `About ${WEBSITE_BRAND.companyName}`,
      `Meet ${WEBSITE_BRAND.companyName}, a software engineering and IT consultancy company building custom software, enterprise platforms and AI-enabled solutions.`,
      '/about',
    );

    this.content.getPage('about').subscribe(page => {
      if (!page?.page) return;
      this.pageTitle = page.page.title || this.pageTitle;
      this.pageLead = page.page.description || this.pageLead;
      if (page.page.metaTitle || page.page.metaDescription) {
        this.seo.set(page.page.metaTitle || this.pageTitle, page.page.metaDescription || this.pageLead);
      }
      const hero = this.content.sectionByType(page.sections, 'Hero');
      if (hero?.content) this.bodyHtml = hero.content;
      if (hero?.title) this.pageTitle = hero.title;
      if (hero?.subtitle) this.pageLead = hero.subtitle;
    });
  }
}
