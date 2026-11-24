import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { combineLatest } from 'rxjs';
import { MatIconModule } from '@angular/material/icon';
import { CorporateDirectoryPage, CORPORATE_DIRECTORIES } from '../../core/corporate-content';
import { WebsiteSeoService } from '../../core/seo.service';

const DIRECTORY_PATHS: Record<string, string> = {
  services: '/services',
  products: '/products',
  industries: '/industries',
  portfolio: '/portfolio',
};
const LEGACY_NEXUS_FRAGMENTS = new Set([
  'nexus-overview',
  'fleet-intelligence',
  'gps-tracking-suite',
  'operations-modules',
  'vehicle-rental',
  'sheikhgo-ai',
  'platform-modules',
  'software-consultancy',
]);

@Component({
  selector: 'app-corporate-directory-page',
  standalone: true,
  imports: [RouterLink, MatIconModule],
  templateUrl: './corporate-directory.page.html',
  styleUrl: './corporate-directory.page.scss',
})
export class CorporateDirectoryPageComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly seo = inject(WebsiteSeoService);

  readonly page = signal<CorporateDirectoryPage | null>(null);

  ngOnInit(): void {
    combineLatest([this.route.data, this.route.fragment])
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(([data, fragment]) => {
        const key = String(data['directory'] ?? '');
        if (key === 'services' && fragment && LEGACY_NEXUS_FRAGMENTS.has(fragment)) {
          void this.router.navigate(['/nexus'], { fragment, replaceUrl: true });
          return;
        }
        const page = CORPORATE_DIRECTORIES[key] ?? null;
        this.page.set(page);

        if (page) {
          this.seo.set(`${page.title} | SheikhGo Technologies`, page.description, DIRECTORY_PATHS[key]);
        } else {
          this.seo.set('Page not found | SheikhGo Technologies', 'The requested page could not be found.', '/');
        }
      });
  }
}
