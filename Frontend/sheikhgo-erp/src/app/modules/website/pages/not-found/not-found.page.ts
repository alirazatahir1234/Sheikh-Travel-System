import { Component, OnInit, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';

/**
 * Branded page for URLs that match no route (guests only; signed-in users keep the
 * redirect to the dashboard). Vercel answers 200 for every path, so the page marks
 * itself noindex to keep unknown URLs out of search results.
 */
@Component({
  selector: 'app-not-found-page',
  standalone: true,
  imports: [RouterLink, WebsiteTranslatePipe],
  templateUrl: './not-found.page.html',
  styleUrl: './not-found.page.scss',
})
export class NotFoundPage implements OnInit {
  private readonly seo = inject(WebsiteSeoService);
  private readonly i18n = inject(WebsiteI18nService);

  readonly links = [
    { path: '/features', labelKey: 'nav.platform' },
    { path: '/pricing', labelKey: 'nav.pricing' },
    { path: '/contact', labelKey: 'nav.contact' },
  ] as const;

  ngOnInit(): void {
    this.seo.setPage({
      title: this.i18n.t('notFound.metaTitle'),
      description: this.i18n.t('notFound.metaDescription'),
      noindex: true,
    });
  }
}
