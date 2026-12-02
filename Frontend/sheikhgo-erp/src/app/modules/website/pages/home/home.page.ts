import { AfterViewInit, Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { MatIconModule } from '@angular/material/icon';
import { WebsiteSeoService } from '../../core/seo.service';
import { WEBSITE_BRAND, WEBSITE_WHATSAPP_DIGITS } from '../../core/brand';
import { WebsitePublicContentService } from '../../core/website-public-content.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { PublicPricingTier, WebsiteMarketService } from '../../core/website-market.service';
import { NEWS_ANNOUNCEMENTS, NewsAnnouncement } from '../../core/news-items';
import { WebsiteTranslatePipe } from '../../shared/website-translate.pipe';
import { NexusDemoModalComponent } from '../../shared/nexus-demo-modal/nexus-demo-modal.component';
import { NexusDemoModalMode } from '../../core/demo-media';
import { WebsiteGoogleAnalyticsService } from '../../core/website-google-analytics.service';
import { HOME_FEATURES, HOME_INDUSTRIES, HOME_TABS, Copy, c } from './home.content';

@Component({
  selector: 'app-home-page',
  standalone: true,
  imports: [RouterLink, MatIconModule, NexusDemoModalComponent, WebsiteTranslatePipe],
  templateUrl: './home.page.html',
  styleUrl: './home.page.scss',
})
export class HomePage implements OnInit, AfterViewInit, OnDestroy {

  /** News copy is placeholder data keyed off each announcement's stable id. */
  newsField(item: NewsAnnouncement, field: 'category' | 'date' | 'title' | 'excerpt'): string {
    return this.i18n.t(`news.item.${item.id}.${field}`, item[field]);
  }
  readonly brand = WEBSITE_BRAND;
  readonly i18n = inject(WebsiteI18nService);
  readonly market = inject(WebsiteMarketService);
  private readonly seo = inject(WebsiteSeoService);
  private readonly content = inject(WebsitePublicContentService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly analytics = inject(WebsiteGoogleAnalyticsService);
  private fragmentSub?: Subscription;

  readonly whatsappUrl = `https://wa.me/${WEBSITE_WHATSAPP_DIGITS}`;
  readonly demoModalOpen = signal(false);
  readonly demoModalMode = signal<NexusDemoModalMode>('erp');
  readonly newsPreview = NEWS_ANNOUNCEMENTS.slice(0, 3);

  readonly tabs = HOME_TABS;
  readonly features = HOME_FEATURES;
  readonly industries = HOME_INDUSTRIES;

  readonly tabIndex = signal(0);
  readonly activeTab = computed(() => this.tabs[this.tabIndex()] ?? this.tabs[0]!);

  selectTab(index: number): void {
    this.tabIndex.set(Math.min(Math.max(index, 0), this.tabs.length - 1));
  }

  onTabKeydown(event: KeyboardEvent, index: number): void {
    const n = this.tabs.length;
    const rtl = document.documentElement.dir === 'rtl';
    const map: Record<string, number> = {
      ArrowRight: rtl ? index - 1 : index + 1,
      ArrowLeft: rtl ? index + 1 : index - 1,
      Home: 0,
      End: n - 1,
    };
    if (!(event.key in map)) return;
    event.preventDefault();
    const next = (map[event.key]! + n) % n;
    this.selectTab(next);
    requestAnimationFrame(() => document.getElementById(`home-tab-${this.tabs[next]!.id}`)?.focus());
  }

  // ── Pricing (live tiers from the market service) ──────────────────────────
  private static readonly FALLBACK_TIERS: PublicPricingTier[] = [
    { code: 'STARTER', name: 'Starter', monthlyPerVehicleUsd: 6, yearlyPerVehicleUsd: 0, platformFeeMonthlyUsd: 0 },
    { code: 'PRO', name: 'Pro', monthlyPerVehicleUsd: 12, yearlyPerVehicleUsd: 0, platformFeeMonthlyUsd: 0 },
    { code: 'ENTERPRISE', name: 'Enterprise', monthlyPerVehicleUsd: 20, yearlyPerVehicleUsd: 0, platformFeeMonthlyUsd: 0 },
  ];
  readonly selectedPlan = signal<'starter' | 'pro' | 'enterprise'>('pro');
  readonly vehiclePresets = [5, 10, 25, 50, 100] as const;

  readonly plans = computed(() => {
    this.i18n.lang();
    this.market.market();
    this.market.usdToPkrRate();
    this.market.billingPeriod();
    this.market.vehicleCount();
    const api = this.market.tiers();
    return (['starter', 'pro', 'enterprise'] as const).map(id => {
      const code = id.toUpperCase();
      const tier = api.find(t => t.code === code) ?? HomePage.FALLBACK_TIERS.find(t => t.code === code)!;
      return {
        id,
        featured: id === 'pro',
        name: this.i18n.t(`pages.pricing.${id}.name`),
        fleet: this.i18n.t(`pages.pricing.${id}.fleet`),
        perVehicle: this.market.formatMonthlyPerVehicle(tier.monthlyPerVehicleUsd),
        total: this.market.formatTierTotal(tier),
        features: [1, 2, 3, 4].map(n => this.i18n.t(`pages.pricing.${id}.feature${n}`)),
      };
    });
  });
  readonly selectedPlanView = computed(
    () => this.plans().find(p => p.id === this.selectedPlan()) ?? this.plans()[1]!,
  );

  setVehicles(count: number): void {
    this.market.setVehicleCount(Math.min(1000, Math.max(1, Math.round(count))));
  }

  // ── FAQ ────────────────────────────────────────────────────────────────────
  /** Illustrative rows inside each product tab's mock screen. */
  rowField(tab: { id: string }, index: number, field: 'a' | 'b' | 'status', fallback: string): string {
    return this.i18n.t(`home.v2.tab.${tab.id}.row${index + 1}.${field}`, fallback);
  }

  /** The pricing answer carries the live annual-discount figure. */
  faqAnswer(faq: { a: Copy }): string {
    return this.i18n
      .t(faq.a.k, faq.a.en)
      .replace('{discount}', String(this.market.annualDiscountPercent));
  }

  readonly faqs = computed((): { q: Copy; a: Copy }[] => {
    this.i18n.lang();
    return [
      { q: c('faq.what.q', 'What is SheikhGo Nexus?'), a: c('faq.what.a', 'A fleet management platform: live GPS tracking, route playback, geofences, fuel and maintenance, trips and invoicing, with a web portal and Android and iOS apps.') },
      { q: c('faq.devices.q', 'Which GPS trackers does it work with?'), a: c('faq.devices.a', 'Teltonika, Queclink, Jimi IoT and GT06-compatible devices. If you already have trackers, we can check your model.') },
      { q: c('faq.price.q', 'How does pricing work?'), a: c('faq.price.a', 'Pricing is per vehicle per month. Pay annually and save {discount}%. See the pricing page for every plan.') },
      { q: c('faq.offline.q', 'Does the driver app work without internet?'), a: c('faq.offline.a', 'Yes. Trips and updates are saved on the phone and sync safely, without duplicates, when the connection returns.') },
      { q: c('faq.export.q', 'Can I export my data?'), a: c('faq.export.a', 'Yes. Trips, stops and history export to PDF, Excel, CSV, GPX, KML and GeoJSON, or print directly.') },
      { q: c('faq.where.q', 'Which countries do you serve?'), a: c('faq.where.a', 'We work with fleets in Pakistan, the UAE and Saudi Arabia from our office in Lahore.') },
    ];
  });
  readonly openFaq = signal(0);

  toggleFaq(i: number): void {
    this.openFaq.set(this.openFaq() === i ? -1 : i);
  }

  // ── SEO, video modal, fragments ───────────────────────────────────────────
  private static readonly HOME_SEO_TITLE = 'SheikhGo Nexus | Fleet Management, GPS Tracking & Fleet AI';
  private static readonly HOME_SEO_DESCRIPTION =
    'Live GPS tracking, route playback, fuel monitoring, maintenance and trip billing in one fleet platform, on the web and on your phone.';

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

  openPromoModal(): void {
    this.analytics.trackEvent('home_video_open', { source: 'home_hero' });
    this.demoModalMode.set('promo');
    this.demoModalOpen.set(true);
  }

  closeDemoModal(): void {
    this.demoModalOpen.set(false);
    const fragment = this.route.snapshot.fragment;
    if (fragment === 'watch-demo' || fragment === 'watch-promo' || fragment === 'watch-mobile') {
      void this.router.navigate([], { fragment: undefined, replaceUrl: true });
    }
  }

  trackCta(name: string): void {
    this.analytics.trackEvent('home_cta_click', { cta: name });
  }

  ngAfterViewInit(): void {
    this.fragmentSub = this.route.fragment.subscribe(fragment => {
      if (!fragment) return;
      if (fragment === 'ai-solutions' || fragment === 'home-ai') {
        void this.router.navigate(['/ai-solutions'], { replaceUrl: true });
        return;
      }
      const modal: Record<string, NexusDemoModalMode> = { 'watch-demo': 'erp', 'watch-promo': 'promo', 'watch-mobile': 'mobile' };
      if (modal[fragment]) {
        this.demoModalMode.set(modal[fragment]!);
        this.demoModalOpen.set(true);
        return;
      }
      setTimeout(() => document.getElementById(fragment)?.scrollIntoView({ behavior: 'smooth', block: 'start' }), 0);
    });
  }

  ngOnDestroy(): void {
    this.fragmentSub?.unsubscribe();
  }
}
