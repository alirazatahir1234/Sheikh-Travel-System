import { APP_LOGO_PATH } from '../../../core/constants/app-brand';
import { WEBSITE_BRAND, WEBSITE_CONTACT_PHONES, WEBSITE_OFFICE_ADDRESS } from './brand';
import { WEBSITE_PUBLIC_ORIGIN } from './seo.service';

/** schema.org Organization for the home page (search knowledge panel, logo). */
export function organizationJsonLd(): Record<string, unknown> {
  return {
    '@context': 'https://schema.org',
    '@type': 'Organization',
    name: WEBSITE_BRAND.companyName,
    url: `${WEBSITE_PUBLIC_ORIGIN}/`,
    logo: `${WEBSITE_PUBLIC_ORIGIN}${APP_LOGO_PATH}`,
    address: WEBSITE_OFFICE_ADDRESS,
    contactPoint: WEBSITE_CONTACT_PHONES.map(phone => ({
      '@type': 'ContactPoint',
      telephone: phone.tel,
      contactType: 'customer service',
    })),
  };
}

/** schema.org WebSite for the home page (site name in search results). */
export function webSiteJsonLd(): Record<string, unknown> {
  return {
    '@context': 'https://schema.org',
    '@type': 'WebSite',
    name: WEBSITE_BRAND.shortMark,
    alternateName: WEBSITE_BRAND.companyName,
    url: `${WEBSITE_PUBLIC_ORIGIN}/`,
  };
}
