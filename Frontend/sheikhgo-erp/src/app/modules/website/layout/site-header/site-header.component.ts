import { ElementRef, Component, HostListener, NgZone, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { DOCUMENT, NgClass } from '@angular/common';
import { MatIconModule } from '@angular/material/icon';
import { filter } from 'rxjs/operators';
import { WEBSITE_BRAND } from '../../core/brand';
import { DivisionLink, FLEET_SOLUTIONS, INDUSTRY_ITEMS, SOFTWARE_SOLUTIONS } from '../../core/site-catalog';

type HeaderMenuId = 'software' | 'fleet' | 'industries';

interface DivisionMenu {
  id: HeaderMenuId;
  labelKey: string;
  items: readonly DivisionLink[];
  allLink: string;
  allKey: string;
  secondary: readonly { link: string; labelKey: string }[];
  ctaLink: string;
  ctaKey: string;
}
import { WebsitePublicContentService } from '../../core/website-public-content.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { WebsiteMarketService } from '../../core/website-market.service';
import { WebsiteLanguageSwitcherComponent } from '../../shared/website-language-switcher/website-language-switcher.component';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';
import { SgLogoComponent } from '../../../../shared/components/logo/sg-logo.component';

@Component({
  selector: 'app-site-header',
  standalone: true,
  imports: [
    RouterLink,
    RouterLinkActive,
    NgClass,
    MatIconModule,
    SgLogoComponent,
    WebsiteLanguageSwitcherComponent,
    WebsiteTranslatePipe,
  ],
  templateUrl: './site-header.component.html',
  styleUrl: './site-header.component.scss',
})
export class SiteHeaderComponent implements OnInit, OnDestroy {
  readonly brand = WEBSITE_BRAND;
  readonly i18n = inject(WebsiteI18nService);
  readonly market = inject(WebsiteMarketService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly router = inject(Router);
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly ngZone = inject(NgZone);
  private readonly doc = inject(DOCUMENT);

  /** Chrome wordmark — prefer short mark so nav never shades logo text */
  siteName: string = WEBSITE_BRAND.productName;

  /** Header lockup text — compact when CMS/product name is long */
  get chromeWordmark(): string {
    const name = (this.siteName || WEBSITE_BRAND.productName).trim();
    if (name.length > 14) return WEBSITE_BRAND.shortMark;
    return name || WEBSITE_BRAND.shortMark;
  }

  readonly menuOpen = signal(false);
  /** Which mega menu is open — at most one. */
  readonly openMenu = signal<HeaderMenuId | null>(null);
  scrolled = false;
  /** Always light/white sticky header on marketing pages. */
  readonly light = true;

  readonly industryLinks = INDUSTRY_ITEMS;

  /** Two divisions with equal weight: Software Solutions and Fleet Intelligence. */
  readonly divisionMenus: readonly DivisionMenu[] = [
    {
      id: 'software',
      labelKey: 'nav.software',
      items: SOFTWARE_SOLUTIONS,
      allLink: '/services',
      allKey: 'nav.allSoftware',
      secondary: [],
      ctaLink: '/contact',
      ctaKey: 'cta.freeConsultation',
    },
    {
      id: 'fleet',
      labelKey: 'nav.fleet',
      items: FLEET_SOLUTIONS,
      allLink: '/features',
      allKey: 'nav.allFleet',
      secondary: [
        { link: '/ai-solutions', labelKey: 'nav.aiSolutions' },
        { link: '/pricing', labelKey: 'nav.pricing' },
        { link: '/news', labelKey: 'nav.news' },
      ],
      ctaLink: '/request-demo',
      ctaKey: 'cta.fleetDemo',
    },
  ];

  private scrollHandler?: () => void;

  ngOnInit(): void {
    this.router.events
      .pipe(filter((e): e is NavigationEnd => e instanceof NavigationEnd))
      .subscribe(() => this.closeMenu());

    this.content.getSettings().subscribe(s => {
      if (!s) return;
      if (s.siteName) this.siteName = s.siteName;
    });

    // Scroll must stay outside NgZone — HostListener('window:scroll') re-ran CD
    // every frame (impure wsTranslate pipe on the whole marketing shell → flicker).
    this.ngZone.runOutsideAngular(() => {
      this.scrollHandler = () => {
        const y =
          window.scrollY ||
          this.doc.documentElement.scrollTop ||
          this.doc.body.scrollTop ||
          0;
        const next = y > 12;
        if (this.scrolled === next) return;
        this.ngZone.run(() => {
          this.scrolled = next;
        });
      };
      window.addEventListener('scroll', this.scrollHandler, { passive: true });
    });
  }

  ngOnDestroy(): void {
    if (this.scrollHandler) {
      window.removeEventListener('scroll', this.scrollHandler);
      this.scrollHandler = undefined;
    }
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.closeMenu();
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (!this.openMenu()) return;
    if (this.host.nativeElement.contains(event.target as Node)) return;
    this.openMenu.set(null);
  }

  toggleMenu(): void {
    this.menuOpen.update(v => !v);
  }

  closeMenu(): void {
    this.menuOpen.set(false);
    this.openMenu.set(null);
  }

  toggle(id: HeaderMenuId, event: MouseEvent): void {
    event.stopPropagation();
    this.openMenu.update(current => (current === id ? null : id));
  }
}
