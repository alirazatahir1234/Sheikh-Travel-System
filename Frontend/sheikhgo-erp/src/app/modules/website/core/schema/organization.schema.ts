import { WEBSITE_BRAND } from '../brand';
import { WEBSITE_PUBLIC_ORIGIN } from '../seo.service';
import { websiteAssetUrl } from '../website-media';

/**
 * JSON-LD `Organization` + `WebSite` graph for the public site's home page.
 * Keep the graph minimal and verifiable — Google rejects fabricated identifiers
 * (sameAs profiles that don't exist, invalid phone numbers, etc.).
 */
export function homeOrganizationGraph() {
  return [
    {
      '@context': 'https://schema.org',
      '@type': 'Organization',
      name: WEBSITE_BRAND.companyName,
      url: WEBSITE_PUBLIC_ORIGIN,
      logo: websiteAssetUrl('/website/brand/sheikhgo-logo.png'),
    },
    {
      '@context': 'https://schema.org',
      '@type': 'WebSite',
      name: WEBSITE_BRAND.companyName,
      url: WEBSITE_PUBLIC_ORIGIN,
      inLanguage: ['en', 'ar', 'de'],
    },
  ] as const;
}

/**
 * JSON-LD `Service` graph for one marketing service page (GPS tracking, fleet
 * management, etc.). The provider is the organization; `areaServed` is a loose
 * hint — expand when a page is country-specific.
 */
export function serviceGraph(opts: { name: string; description: string; path: string }) {
  return {
    '@context': 'https://schema.org',
    '@type': 'Service',
    name: opts.name,
    description: opts.description,
    url: `${WEBSITE_PUBLIC_ORIGIN}${opts.path.startsWith('/') ? opts.path : '/' + opts.path}`,
    provider: {
      '@type': 'Organization',
      name: WEBSITE_BRAND.companyName,
      url: WEBSITE_PUBLIC_ORIGIN,
    },
    areaServed: ['Pakistan', 'United Arab Emirates', 'Saudi Arabia'],
  } as const;
}
