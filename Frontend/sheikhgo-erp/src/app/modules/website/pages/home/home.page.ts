import { AfterViewInit, Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { MatIconModule } from '@angular/material/icon';
import { WebsiteSeoService } from '../../core/seo.service';
import { WEBSITE_BRAND, WEBSITE_WHATSAPP_DIGITS } from '../../core/brand';
import { WebsitePublicContentService } from '../../core/website-public-content.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import {
  FLEET_SOLUTIONS,
  INDUSTRY_ITEMS,
  NEXUS_DASHBOARD_IMAGE,
  NEXUS_MODULE_SHOTS,
  PRODUCT_SHOWCASE_TABS,
  SOFTWARE_SOLUTIONS,
} from '../../core/site-catalog';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';
import { NexusDemoModalComponent } from '../../shared/nexus-demo-modal/nexus-demo-modal.component';
import { MobileAppPromoComponent } from '../../shared/mobile-app-promo/mobile-app-promo.component';
import { NEXUS_MOBILE_PROMO_POSTER, NexusDemoModalMode } from '../../core/demo-media';

/**
 * Home — two equal divisions: Software Consulting & Development, and Fleet Intelligence (SheikhGo Nexus).
 * Fleet claims must match docs/website/feature-truth-matrix.md.
 */
@Component({
  selector: 'app-home-page',
  standalone: true,
  imports: [RouterLink, MatIconModule, NexusDemoModalComponent, MobileAppPromoComponent, WebsiteTranslatePipe],
  templateUrl: './home.page.html',
  styleUrl: './home.page.scss',
})
export class HomePage implements OnInit, AfterViewInit, OnDestroy {
  readonly brand = WEBSITE_BRAND;
  readonly i18n = inject(WebsiteI18nService);
  private readonly seo = inject(WebsiteSeoService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private fragmentSub?: Subscription;

  nexusImageError = false;
  readonly nexusDashboardSrc = NEXUS_DASHBOARD_IMAGE.src;
  readonly nexusDashboardAlt = NEXUS_DASHBOARD_IMAGE.alt;
  readonly mobilePromoPosterSrc = NEXUS_MOBILE_PROMO_POSTER;
  readonly whatsappUrl = `https://wa.me/${WEBSITE_WHATSAPP_DIGITS}`;
  readonly demoModalOpen = signal(false);
  readonly demoModalMode = signal<NexusDemoModalMode>('erp');

  readonly heroPerks = computed(() => {
    this.i18n.lang();
    return [
      { icon: 'code', text: this.i18n.t('home2.hero.perkSoftware') },
      { icon: 'gps_fixed', text: this.i18n.t('home2.hero.perkFleet') },
      { icon: 'support_agent', text: this.i18n.t('home2.hero.perkConsult') },
    ] as const;
  });

  readonly divisions = [
    {
      id: 'software',
      icon: 'integration_instructions',
      labelKey: 'home2.divisions.software.label',
      titleKey: 'home2.divisions.software.title',
      textKey: 'home2.divisions.software.text',
      bulletKeys: ['home2.divisions.software.b1', 'home2.divisions.software.b2', 'home2.divisions.software.b3', 'home2.divisions.software.b4'],
      link: '/services',
      ctaKey: 'cta.exploreSoftware',
    },
    {
      id: 'fleet',
      icon: 'satellite_alt',
      labelKey: 'home2.divisions.fleet.label',
      titleKey: 'home2.divisions.fleet.title',
      textKey: 'home2.divisions.fleet.text',
      bulletKeys: ['home2.divisions.fleet.b1', 'home2.divisions.fleet.b2', 'home2.divisions.fleet.b3', 'home2.divisions.fleet.b4'],
      link: '/features',
      ctaKey: 'cta.exploreFleet',
    },
  ] as const;

  readonly serviceGroups = [
    { id: 'software', titleKey: 'nav.software', items: SOFTWARE_SOLUTIONS },
    { id: 'fleet', titleKey: 'nav.fleet', items: FLEET_SOLUTIONS },
  ] as const;

  readonly productShowcaseTabs = PRODUCT_SHOWCASE_TABS;
  readonly showcaseTabIndex = signal(0);

  readonly whyItems = [
    { id: 'endToEnd', icon: 'all_inclusive' },
    { id: 'direct', icon: 'forum' },
    { id: 'custom', icon: 'construction' },
    { id: 'iot', icon: 'sensors' },
    { id: 'scalable', icon: 'stacked_line_chart' },
    { id: 'support', icon: 'support_agent' },
  ] as const;

  readonly industries = INDUSTRY_ITEMS;

  /** Technologies SheikhGo delivers — confirmed by Ali; IoT row limited to what runs in production (Traccar path). */
  readonly techStack = [
    { id: 'backend', icon: 'dns', items: ['.NET', 'ASP.NET Core', 'C#', 'REST APIs', 'SignalR'] },
    { id: 'frontend', icon: 'web', items: ['Angular', 'React', 'TypeScript', 'HTML', 'CSS'] },
    { id: 'mobile', icon: 'smartphone', items: ['Flutter', 'React Native'] },
    { id: 'database', icon: 'storage', items: ['Microsoft SQL Server', 'Oracle'] },
    { id: 'cloud', icon: 'cloud', items: ['Microsoft Azure', 'AWS'] },
    { id: 'iot', icon: 'sensors', items: ['Traccar', 'Teltonika', 'Queclink', 'Jimi IoT', 'Concox'] },
    { id: 'ai', icon: 'auto_awesome', items: ['OpenAI API', 'LLM integration'] },
  ] as const;

  /** Own products only — client projects need Ali's written permission before they are named. */
  readonly portfolio = [
    {
      id: 'nexus',
      image: NEXUS_DASHBOARD_IMAGE.src,
      alt: NEXUS_DASHBOARD_IMAGE.alt,
      phone: false,
      tech: ['ASP.NET Core', 'Angular', 'SQL Server', 'SignalR'],
      link: '/features',
    },
    {
      id: 'driverApp',
      image: NEXUS_MOBILE_PROMO_POSTER,
      alt: 'SheikhGo driver mobile app',
      phone: true,
      tech: ['Flutter', 'REST APIs', 'Offline sync'],
      link: '/live-tracking',
    },
    {
      id: 'gps',
      image: NEXUS_MODULE_SHOTS[1].src,
      alt: NEXUS_MODULE_SHOTS[1].alt,
      phone: false,
      tech: ['Traccar', 'Teltonika', 'Jimi IoT', 'SignalR'],
      link: '/gps-tracking',
    },
  ] as const;

  readonly processSteps = [
    'discovery',
    'consultation',
    'planning',
    'design',
    'development',
    'testing',
    'deployment',
    'maintenance',
  ] as const;

  readonly faqIds = ['software', 'timeline', 'pricing', 'gpsInstall', 'hardware', 'api', 'support'] as const;

  readonly activeShowcaseTab = computed(() => {
    const tabs = this.productShowcaseTabs;
    const i = this.showcaseTabIndex();
    return tabs[Math.min(Math.max(i, 0), tabs.length - 1)]!;
  });

  selectShowcaseTab(index: number): void {
    const max = this.productShowcaseTabs.length - 1;
    this.showcaseTabIndex.set(Math.min(Math.max(index, 0), max));
  }

  onShowcaseTabKeydown(event: KeyboardEvent, index: number): void {
    const count = this.productShowcaseTabs.length;
    let next = index;
    switch (event.key) {
      case 'ArrowRight':
      case 'ArrowDown':
        next = (index + 1) % count;
        break;
      case 'ArrowLeft':
      case 'ArrowUp':
        next = (index - 1 + count) % count;
        break;
      case 'Home':
        next = 0;
        break;
      case 'End':
        next = count - 1;
        break;
      default:
        return;
    }
    event.preventDefault();
    this.selectShowcaseTab(next);
    requestAnimationFrame(() => {
      (
        document.getElementById(`showcase-tab-${this.productShowcaseTabs[next]!.id}`) as HTMLButtonElement | null
      )?.focus();
    });
  }

  private static readonly HOME_SEO_TITLE =
    'SheikhGo | Software Development & GPS Fleet Management Solutions';
  private static readonly HOME_SEO_DESCRIPTION =
    'SheikhGo builds custom software, web and mobile applications, and runs SheikhGo Nexus — GPS vehicle tracking and fleet management for growing businesses.';

  ngOnInit(): void {
    this.seo.set(HomePage.HOME_SEO_TITLE, HomePage.HOME_SEO_DESCRIPTION, '/');

    this.content.getHome().subscribe(home => {
      if (!home?.settings) return;
      if (home.settings.defaultMetaTitle || home.settings.defaultMetaDescription) {
        this.seo.set(
          home.settings.defaultMetaTitle || HomePage.HOME_SEO_TITLE,
          home.settings.defaultMetaDescription || HomePage.HOME_SEO_DESCRIPTION,
        );
      }
    });
  }

  openDemoModal(): void {
    this.demoModalMode.set('erp');
    this.demoModalOpen.set(true);
  }

  closeDemoModal(): void {
    this.demoModalOpen.set(false);
    const fragment = this.route.snapshot.fragment;
    if (fragment === 'watch-demo' || fragment === 'watch-promo' || fragment === 'watch-mobile') {
      void this.router.navigate([], { fragment: undefined, replaceUrl: true });
    }
  }

  private scrollToFragmentId(fragment: string): void {
    requestAnimationFrame(() => {
      document.getElementById(fragment)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
    });
  }

  ngAfterViewInit(): void {
    this.fragmentSub = this.route.fragment.subscribe(fragment => {
      if (!fragment) return;
      if (fragment === 'ai-solutions' || fragment === 'home-ai') {
        void this.router.navigate(['/ai-solutions'], { replaceUrl: true });
        return;
      }
      if (fragment === 'watch-demo') {
        this.demoModalMode.set('erp');
        this.demoModalOpen.set(true);
        return;
      }
      if (fragment === 'watch-promo') {
        this.demoModalMode.set('promo');
        this.demoModalOpen.set(true);
        return;
      }
      if (fragment === 'watch-mobile') {
        this.demoModalMode.set('mobile');
        this.demoModalOpen.set(true);
        return;
      }
      setTimeout(() => this.scrollToFragmentId(fragment), 0);
    });
  }

  ngOnDestroy(): void {
    this.fragmentSub?.unsubscribe();
  }
}
