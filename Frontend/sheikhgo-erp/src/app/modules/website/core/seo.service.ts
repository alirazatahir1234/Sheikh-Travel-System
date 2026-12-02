import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { WEBSITE_BRAND } from './brand';
import { websiteAssetUrl } from './website-media';

/** Canonical marketing origin for Open Graph URLs (production site). */
export const WEBSITE_PUBLIC_ORIGIN = 'https://www.sheikhgo.com';

/** Marks the JSON-LD <script> tags this service owns. */
const JSON_LD_ATTR = 'data-ws-json-ld';

@Injectable({ providedIn: 'root' })
export class WebsiteSeoService {
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly document = inject(DOCUMENT);
  /** Path the current JSON-LD belongs to; pages call set() again when CMS meta arrives. */
  private jsonLdPath: string | null = null;

  /** Object form used by newer marketing pages (accident-risk, etc.). */
  setPage(opts: { title: string; description: string; path?: string; noindex?: boolean }): void {
    this.set(opts.title, opts.description, opts.path, { noindex: opts.noindex });
  }

  /** `noindex` keeps the page out of search results (404, tokenised links); links on it are still followed. */
  set(pageTitle: string, description: string, path?: string, opts?: { noindex?: boolean }): void {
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
    this.upsertMeta({ name: 'robots' }, { name: 'robots', content: opts?.noindex ? 'noindex,follow' : 'index,follow' });
    this.upsertMeta({ name: 'twitter:card' }, { name: 'twitter:card', content: 'summary_large_image' });
    this.upsertMeta({ name: 'twitter:title' }, { name: 'twitter:title', content: full });
    this.upsertMeta({ name: 'twitter:description' }, { name: 'twitter:description', content: description });
    const ogImage = websiteAssetUrl('/website/brand/sheikhgo-logo.png');
    this.upsertMeta({ property: 'og:image' }, { property: 'og:image', content: ogImage });
    this.setCanonical(pageUrl);

    // Structured data belongs to one page: drop the previous page's, keep this page's on a repeat call.
    if (pagePath !== this.jsonLdPath) {
      this.document.head.querySelectorAll(`script[${JSON_LD_ATTR}]`).forEach(el => el.remove());
      this.jsonLdPath = pagePath;
    }
    const crumb = pageTitle.split('|')[0].trim();
    this.setJsonLd(
      'breadcrumb',
      pagePath === '/' || opts?.noindex
        ? null
        : {
            '@context': 'https://schema.org',
            '@type': 'BreadcrumbList',
            itemListElement: [
              { '@type': 'ListItem', position: 1, name: 'Home', item: `${WEBSITE_PUBLIC_ORIGIN}/` },
              { '@type': 'ListItem', position: 2, name: crumb, item: pageUrl },
            ],
          },
    );
  }

  /** Adds or replaces one JSON-LD block for the current page; `null` removes it. Call after set(). */
  setJsonLd(id: string, data: Record<string, unknown> | null): void {
    const existing = this.document.head.querySelector(`script[${JSON_LD_ATTR}="${id}"]`);
    if (!data) {
      existing?.remove();
      return;
    }
    const script = existing ?? this.document.createElement('script');
    script.setAttribute('type', 'application/ld+json');
    script.setAttribute(JSON_LD_ATTR, id);
    // Escape "<" so CMS text can never close the script element if the HTML is ever serialized.
    script.textContent = JSON.stringify(data).replace(/</g, '\\u003c');
    if (!existing) this.document.head.appendChild(script);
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
