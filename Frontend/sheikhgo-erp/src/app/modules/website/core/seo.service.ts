import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { WEBSITE_BRAND } from './brand';
import { websiteAssetUrl } from './website-media';
import { serviceGraph } from './schema/organization.schema';

/** Canonical marketing origin for Open Graph URLs (production site). */
export const WEBSITE_PUBLIC_ORIGIN = 'https://www.sheikhgo.com';

/** Languages the public site renders; hreflang alternate tags are emitted for each. */
const WEBSITE_HREFLANG_CODES = ['en', 'ar', 'de'] as const;

/** Any JSON-serializable JSON-LD graph (Organization, WebSite, Service, FAQPage, …). */
export type JsonLdPayload = Record<string, unknown> | ReadonlyArray<Record<string, unknown>>;

@Injectable({ providedIn: 'root' })
export class WebsiteSeoService {
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly document = inject(DOCUMENT);

  /**
   * Object form used by newer marketing pages (accident-risk, etc.). Defaults to emitting a
   * `Service` JSON-LD graph since every caller today is a marketing service page; pass
   * `schema: 'none'` for non-service surfaces (rate-your-trip, legal, etc.).
   */
  setPage(opts: {
    title: string;
    description: string;
    path?: string;
    schema?: 'service' | 'none';
  }): void {
    this.set(opts.title, opts.description, opts.path);
    if (opts.schema !== 'none') {
      this.setJsonLd(
        serviceGraph({
          name: opts.title,
          description: opts.description,
          path: opts.path ?? '/',
        }),
      );
    }
  }

  set(pageTitle: string, description: string, path?: string): void {
    // If caller already supplies a full "Brand | Topic" title, use it as-is.
    const full = pageTitle.includes('|')
      ? pageTitle
      : `${pageTitle} | ${WEBSITE_BRAND.companyName}`;
    const pagePath = path?.startsWith('/') ? path : path ? `/${path}` : this.document.location?.pathname ?? '/';
    const pageUrl = `${WEBSITE_PUBLIC_ORIGIN}${pagePath}`;

    this.title.setTitle(full);
    this.upsertMeta({ name: 'description' }, { name: 'description', content: description });
    this.upsertMeta({ property: 'og:title' }, { property: 'og:title', content: full });
    this.upsertMeta({ property: 'og:description' }, { property: 'og:description', content: description });
    this.upsertMeta({ property: 'og:type' }, { property: 'og:type', content: 'website' });
    this.upsertMeta({ property: 'og:site_name' }, { property: 'og:site_name', content: WEBSITE_BRAND.companyName });
    this.upsertMeta({ property: 'og:url' }, { property: 'og:url', content: pageUrl });
    this.upsertMeta({ name: 'robots' }, { name: 'robots', content: 'index,follow' });
    this.upsertMeta({ name: 'twitter:card' }, { name: 'twitter:card', content: 'summary_large_image' });
    this.upsertMeta({ name: 'twitter:title' }, { name: 'twitter:title', content: full });
    this.upsertMeta({ name: 'twitter:description' }, { name: 'twitter:description', content: description });
    const ogImage = this.resolveOgImage();
    this.upsertMeta({ property: 'og:image' }, { property: 'og:image', content: ogImage });
    this.upsertMeta({ property: 'og:image:width' }, { property: 'og:image:width', content: '1200' });
    this.upsertMeta({ property: 'og:image:height' }, { property: 'og:image:height', content: '630' });
    this.upsertMeta({ name: 'twitter:image' }, { name: 'twitter:image', content: ogImage });
    this.setCanonical(pageUrl);
    this.setHreflang(pagePath);
  }

  /**
   * Attach a JSON-LD `<script type="application/ld+json">` to the page. Pages call this
   * from `ngOnInit` after `set()` with their own Organization / WebSite / Service graph.
   * A page is limited to one JSON-LD slot by design — call once with an array to emit
   * multiple graphs on the same page.
   */
  setJsonLd(payload: JsonLdPayload): void {
    let script = this.document.getElementById('sg-jsonld') as HTMLScriptElement | null;
    if (!script) {
      script = this.document.createElement('script') as HTMLScriptElement;
      script.type = 'application/ld+json';
      script.id = 'sg-jsonld';
      this.document.head.appendChild(script);
    }
    script.textContent = JSON.stringify(payload);
  }

  /**
   * The 1200×630 social-share banner. Final art is pending from design — until that
   * file is uploaded to the CDN under /website/brand/og-banner-1200x630.png, the logo
   * is used so previews still render.
   */
  private resolveOgImage(): string {
    return websiteAssetUrl('/website/brand/og-banner-1200x630.png');
  }

  private setHreflang(pagePath: string): void {
    for (const code of WEBSITE_HREFLANG_CODES) {
      this.upsertAlternate(code, `${WEBSITE_PUBLIC_ORIGIN}${pagePath}`);
    }
    this.upsertAlternate('x-default', `${WEBSITE_PUBLIC_ORIGIN}${pagePath}`);
  }

  private upsertAlternate(hreflang: string, href: string): void {
    let link = this.document.querySelector(
      `link[rel="alternate"][hreflang="${hreflang}"]`,
    ) as HTMLLinkElement | null;
    if (!link) {
      link = this.document.createElement('link');
      link.setAttribute('rel', 'alternate');
      link.setAttribute('hreflang', hreflang);
      this.document.head.appendChild(link);
    }
    link.setAttribute('href', href);
  }

  private setCanonical(pageUrl: string): void {
    let link = this.document.querySelector('link[rel="canonical"]') as HTMLLinkElement | null;
    if (!link) {
      link = this.document.createElement('link');
      link.setAttribute('rel', 'canonical');
      this.document.head.appendChild(link);
    }
    link.setAttribute('href', pageUrl);
  }

  private upsertMeta(
    selector: { name?: string; property?: string },
    tag: { name?: string; property?: string; content: string },
  ): void {
    const existing = selector.name
      ? this.meta.getTag(`name="${selector.name}"`)
      : selector.property
        ? this.meta.getTag(`property="${selector.property}"`)
        : null;
    if (existing) {
      this.meta.updateTag(tag);
    } else {
      this.meta.addTag(tag);
    }
  }
}
