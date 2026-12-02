import { MESSAGES_EN } from './messages.en';
import { WebsiteLanguage, WebsiteMessageDictionary } from './website-language';

/**
 * English ships in the bundle because it is the default and the fallback for
 * every key. Arabic and German are each ~60-230 kB of copy, so they are fetched
 * on demand instead of being paid for by every visitor — without this the
 * marketing site pushed the initial bundle past its 2.7 MB budget.
 */
export const MESSAGES_EAGER: Record<'en', WebsiteMessageDictionary> = {
  en: MESSAGES_EN,
};

type DictionaryLoader = () => Promise<WebsiteMessageDictionary>;

export const WEBSITE_MESSAGE_LOADERS: Record<WebsiteLanguage, DictionaryLoader> = {
  en: async () => MESSAGES_EN,
  ar: () => import('./messages.ar').then(m => m.MESSAGES_AR),
  de: () => import('./messages.de').then(m => m.MESSAGES_DE),
};
