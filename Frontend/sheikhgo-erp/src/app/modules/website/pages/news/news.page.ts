import { Component, OnInit, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { CtaBandComponent } from '../../shared/cta-band.component';
import { WebsiteSeoService } from '../../core/seo.service';
import { INSIGHT_ARTICLES } from '../../core/news-items';

@Component({
  selector: 'app-news-page',
  standalone: true,
  imports: [RouterLink, MatIconModule, CtaBandComponent],
  templateUrl: './news.page.html',
  styleUrl: './news.page.scss',
})
export class NewsPage implements OnInit {
  private readonly seo = inject(WebsiteSeoService);
  readonly items = INSIGHT_ARTICLES;

  ngOnInit(): void {
    this.seo.set(
      'Insights & Engineering Notes',
      'Practical guidance from SheikhGo Technologies on software delivery, API integrations and responsible AI.',
      '/insights',
    );
  }
}
