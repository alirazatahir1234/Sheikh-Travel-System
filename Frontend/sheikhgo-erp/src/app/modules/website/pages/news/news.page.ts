import { Component, OnInit, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { CtaBandComponent } from '../../shared/cta-band.component';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { NEWS_ANNOUNCEMENTS, NewsAnnouncement } from '../../core/news-items';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';

@Component({
  selector: 'app-news-page',
  standalone: true,
  imports: [RouterLink, MatIconModule, CtaBandComponent, WebsiteTranslatePipe],
  templateUrl: './news.page.html',
  styleUrl: './news.page.scss',
})
export class NewsPage implements OnInit {
  private readonly seo = inject(WebsiteSeoService);
  private readonly i18n = inject(WebsiteI18nService);
  readonly items = NEWS_ANNOUNCEMENTS;

  /** News copy is placeholder data keyed off each announcement's stable id. */
  newsField(item: NewsAnnouncement, field: 'category' | 'date' | 'title' | 'excerpt'): string {
    return this.i18n.t(`news.item.${item.id}.${field}`, item[field]);
  }


  ngOnInit(): void {
    this.seo.set(
      'News & announcements',
      'Product updates, new Nexus features, and company news from SheikhGo Technologies.',
      '/news',
    );
  }
}
