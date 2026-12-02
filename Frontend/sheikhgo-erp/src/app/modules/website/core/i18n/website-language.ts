export type WebsiteLanguage = 'en' | 'ar' | 'de';

export const WEBSITE_LANGUAGE_STORAGE_KEY = 'sheikhgo.website.lang';

export const WEBSITE_LANGUAGES: readonly {
  code: WebsiteLanguage;
  /** English name, for code and aria copy. */
  label: string;
  /** Two-letter code shown on the dropdown trigger. */
  nativeLabel: string;
  /** The language's own name, which is what a reader scanning the menu looks for. */
  endonym: string;
}[] = [
  { code: 'en', label: 'English', nativeLabel: 'EN', endonym: 'English' },
  { code: 'ar', label: 'Arabic', nativeLabel: 'AR', endonym: 'العربية' },
  { code: 'de', label: 'German', nativeLabel: 'DE', endonym: 'Deutsch' },
] as const;

export const DEFAULT_WEBSITE_LANGUAGE: WebsiteLanguage = 'en';

export type WebsiteMessageDictionary = Record<string, string>;
