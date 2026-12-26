/**
 * Public mobile app marketing facts for the website.
 * Every link stays null until the real thing exists — do not invent fake listings or files.
 * A null link is shown as a clearly labeled "Coming soon" state, never as a dead button.
 */

export type MobileAppStoreId = 'ios' | 'android';

export type MobileAppStoreLink = {
  id: MobileAppStoreId;
  /** Short badge label (e.g. App Store). */
  storeLabel: string;
  /**
   * Live store URL when published.
   * Null = clearly labeled coming-soon placeholder (no invented listing).
   */
  url: string | null;
};

/** A published Android install file. Values come from `sheikh-driver/scripts/publish_web_apk.sh`. */
export type MobileAppApk = {
  /** Public HTTPS URL of the versioned file. A published file is never replaced in place. */
  url: string;
  /** Marketing version, e.g. `1.0.6`. */
  version: string;
  /** Build number (Android versionCode), e.g. `31`. */
  build: number;
  sizeBytes: number;
  /** Lower-case hex SHA-256 of the file, shown so a download can be verified. */
  sha256: string;
  /** ISO date (`YYYY-MM-DD`) the file was published. */
  releasedOn: string;
};

export type MobileAppDownloads = {
  android: {
    /** Direct install file. Must carry the same signing certificate as the Google Play build. */
    apk: MobileAppApk | null;
    playUrl: string | null;
    minOs: string;
  };
  ios: {
    /** Public TestFlight invitation link (https://testflight.apple.com/join/…). */
    testFlightUrl: string | null;
    appStoreUrl: string | null;
    minOs: string;
  };
};

/** Display name from store listing drafts (`Frontend/sheikh-driver/store/STORE_LISTING.md`). */
export const MOBILE_APP_NAME = 'SheikhGo Tracking';

/** One-line benefit from store short description / App Store subtitle. */
export const MOBILE_APP_BENEFIT = 'Fleet driver app for trips, GPS, attendance, fuel, and safety.';

export const MOBILE_APP_PACKAGE_ID = 'com.sheikhgo.fleet';

/** Website page that lists every way to get the app. */
export const MOBILE_APP_DOWNLOAD_PATH = '/download';

/**
 * Single source of truth for the download page and the promo blocks.
 * minOs mirrors the app build: Android minSdk 24, iOS deployment target 15.5.
 */
export const MOBILE_APP_DOWNLOADS: MobileAppDownloads = {
  android: {
    apk: null, // PLACEHOLDER — set from publish_web_apk.sh output once a file is published
    playUrl: null, // PLACEHOLDER — no live Play listing URL yet
    minOs: 'Android 7.0',
  },
  ios: {
    testFlightUrl: null, // PLACEHOLDER — no public TestFlight link yet
    appStoreUrl: null, // PLACEHOLDER — no live App Store listing URL yet
    minOs: 'iOS 15.5',
  },
};

export const MOBILE_APP_STORE_LINKS: readonly MobileAppStoreLink[] = [
  {
    id: 'ios',
    storeLabel: 'App Store',
    url: MOBILE_APP_DOWNLOADS.ios.appStoreUrl,
  },
  {
    id: 'android',
    storeLabel: 'Google Play',
    url: MOBILE_APP_DOWNLOADS.android.playUrl,
  },
] as const;

/** True when the platform has at least one real way to install the app. */
export function isMobileAppAvailable(id: MobileAppStoreId, downloads: MobileAppDownloads = MOBILE_APP_DOWNLOADS): boolean {
  return id === 'android'
    ? !!(downloads.android.apk || downloads.android.playUrl)
    : !!(downloads.ios.appStoreUrl || downloads.ios.testFlightUrl);
}

export type VisitorDevice = 'android' | 'ios' | 'other';

/**
 * Which phone the visitor is on, from the browser's user agent.
 * iPadOS reports itself as a Mac, so a touch-capable "Macintosh" counts as iOS.
 */
export function detectVisitorDevice(userAgent: string, maxTouchPoints = 0): VisitorDevice {
  const ua = userAgent || '';
  if (/android/i.test(ua)) return 'android';
  if (/iphone|ipad|ipod/i.test(ua)) return 'ios';
  if (/macintosh/i.test(ua) && maxTouchPoints > 1) return 'ios';
  return 'other';
}

/**
 * True inside an app's built-in browser (Facebook, Instagram, TikTok, LinkedIn, Snapchat,
 * Line, or any Android WebView). File downloads often fail there, so the page asks the
 * visitor to open it in their normal browser.
 */
export function isInAppBrowser(userAgent: string): boolean {
  const ua = userAgent || '';
  return /FBAN|FBAV|FB_IAB|Instagram|LinkedInApp|Snapchat|musical_ly|BytedanceWebview|TikTok|\bLine\/|; wv\)/i.test(ua);
}

/** Whole megabytes for files of 1 MB and up (e.g. `86 MB`), one decimal below that. */
export function formatFileSize(sizeBytes: number): string {
  if (!Number.isFinite(sizeBytes) || sizeBytes <= 0) return '';
  const mb = sizeBytes / (1024 * 1024);
  return mb >= 1 ? `${Math.round(mb)} MB` : `${mb.toFixed(1)} MB`;
}

/**
 * Rejects an APK entry that could mislead a visitor: non-HTTPS link, a file name that does
 * not carry its own version and build, or a malformed checksum. Used by the unit test so a
 * bad paste into MOBILE_APP_DOWNLOADS fails the build instead of reaching the site.
 */
export function mobileAppApkProblems(apk: MobileAppApk): string[] {
  const problems: string[] = [];
  let pathname = '';
  try {
    const parsed = new URL(apk.url);
    if (parsed.protocol !== 'https:') problems.push('url must be https');
    pathname = parsed.pathname;
  } catch {
    problems.push('url is not a valid URL');
  }
  if (!/^\d+\.\d+\.\d+$/.test(apk.version)) problems.push('version must look like 1.2.3');
  if (!Number.isInteger(apk.build) || apk.build <= 0) problems.push('build must be a positive whole number');
  if (pathname && !pathname.endsWith(`-${apk.version}-${apk.build}.apk`)) {
    problems.push('file name must end with -<version>-<build>.apk');
  }
  if (!/^[0-9a-f]{64}$/.test(apk.sha256)) problems.push('sha256 must be 64 lower-case hex characters');
  if (!Number.isInteger(apk.sizeBytes) || apk.sizeBytes < 1024 * 1024) problems.push('sizeBytes is missing or too small');
  if (!/^\d{4}-\d{2}-\d{2}$/.test(apk.releasedOn) || Number.isNaN(Date.parse(apk.releasedOn))) {
    problems.push('releasedOn must be a real YYYY-MM-DD date');
  }
  return problems;
}
