import { Component, OnInit, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Meta } from '@angular/platform-browser';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';

@Component({
  selector: 'app-not-found-page',
  standalone: true,
  imports: [RouterLink, WebsiteTranslatePipe],
  template: `
    <section class="nf-page">
      <div class="nf-shell">
        <p class="nf-code">404</p>
        <h1 class="nf-title">{{ 'pages.notFound.title' | wsTranslate }}</h1>
        <p class="nf-lead">{{ 'pages.notFound.lead' | wsTranslate }}</p>
        <div class="nf-actions">
          <a routerLink="/" class="btn btn-primary">{{ 'pages.notFound.home' | wsTranslate }}</a>
          <a routerLink="/features" class="btn btn-ghost">{{ 'pages.notFound.features' | wsTranslate }}</a>
          <a routerLink="/contact" class="btn btn-ghost">{{ 'pages.notFound.contact' | wsTranslate }}</a>
        </div>
      </div>
    </section>
  `,
  styles: `
    .nf-page {
      min-height: 60vh;
      display: flex;
      align-items: center;
      justify-content: center;
      padding: 4rem 1.5rem;
      background: linear-gradient(180deg, #ffffff 0%, #f1f5f9 100%);
    }
    .nf-shell {
      max-width: 36rem;
      text-align: center;
    }
    .nf-code {
      font-size: 4rem;
      font-weight: 700;
      color: var(--sg-teal, #0f766e);
      margin: 0 0 0.5rem;
      letter-spacing: 0.04em;
    }
    .nf-title {
      font-size: 1.6rem;
      margin: 0 0 0.75rem;
      color: var(--sg-ink, #041f24);
    }
    .nf-lead {
      font-size: 1.05rem;
      color: var(--sg-muted, #475569);
      margin: 0 0 2rem;
    }
    .nf-actions {
      display: flex;
      gap: 0.75rem;
      justify-content: center;
      flex-wrap: wrap;
    }
    /* NEW-005: the global ghost button becomes white-on-white on this page's light background;
       scope a WCAG-AA outline style here so See features / Contact us stay readable. */
    .nf-actions .btn-ghost {
      background: #ffffff;
      color: var(--sg-teal, #0f766e);
      border: 1px solid var(--sg-teal, #0f766e);
    }
    .nf-actions .btn-ghost:hover {
      background: rgba(15, 118, 110, 0.08);
    }
    .nf-actions .btn-ghost:focus-visible {
      outline: 2px solid var(--sg-teal, #0f766e);
      outline-offset: 2px;
    }
  `
})
export class NotFoundPage implements OnInit {
  private readonly seo = inject(WebsiteSeoService);
  private readonly meta = inject(Meta);

  ngOnInit(): void {
    this.seo.set(
      'Page not found — SheikhGo',
      'The page you were looking for does not exist. Browse SheikhGo features or get in touch.',
      '/404'
    );
    this.meta.updateTag({ name: 'robots', content: 'noindex, follow' });
  }
}
