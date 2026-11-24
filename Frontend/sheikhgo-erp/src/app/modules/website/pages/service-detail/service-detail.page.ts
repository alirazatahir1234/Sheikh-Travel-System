import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatIconModule } from '@angular/material/icon';
import { CorporateService, CORPORATE_SERVICES } from '../../core/corporate-content';
import { WebsiteSeoService } from '../../core/seo.service';

@Component({
  selector: 'app-service-detail-page',
  standalone: true,
  imports: [RouterLink, MatIconModule],
  templateUrl: './service-detail.page.html',
  styleUrl: './service-detail.page.scss',
})
export class ServiceDetailPage implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly seo = inject(WebsiteSeoService);

  readonly service = signal<CorporateService | null>(null);

  ngOnInit(): void {
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      const page = CORPORATE_SERVICES.find(item => item.slug === params.get('slug')) ?? null;
      this.service.set(page);

      if (page) {
        this.seo.setService({
          name: page.title,
          description: page.introduction,
          path: `/services/${page.slug}`,
        });
      } else {
        this.seo.set('Service not found | SheikhGo Technologies', 'The requested service page could not be found.', '/services');
      }
    });
  }
}
