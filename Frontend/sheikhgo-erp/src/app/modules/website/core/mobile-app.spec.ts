import { MESSAGES_AR } from './i18n/messages.ar';
import { MESSAGES_DE } from './i18n/messages.de';
import { MESSAGES_EN } from './i18n/messages.en';
import {
  MOBILE_APP_DOWNLOADS,
  MOBILE_APP_PACKAGE_ID,
  MobileAppApk,
  MobileAppDownloads,
  detectVisitorDevice,
  formatFileSize,
  isInAppBrowser,
  isMobileAppAvailable,
  mobileAppApkProblems,
} from './mobile-app';

const UA = {
  androidChrome:
    'Mozilla/5.0 (Linux; Android 14; SM-A546E) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36',
  androidFacebook:
    'Mozilla/5.0 (Linux; Android 13; SM-A135F Build/TP1A; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/131.0.0.0 Mobile Safari/537.36 [FB_IAB/FB4A;FBAV/489.0.0.66.81;]',
  iphoneSafari:
    'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1',
  iphoneInstagram:
    'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/22B83 Instagram 360.0.0.30.109',
  macSafari:
    'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Safari/605.1.15',
  windowsChrome:
    'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36',
};

const GOOD_APK: MobileAppApk = {
  url: 'https://sheikhgo-media.sheikhgo.workers.dev/app-releases/android/SheikhGo-Tracking-1.0.6-31.apk',
  version: '1.0.6',
  build: 31,
  sizeBytes: 90_000_000,
  sha256: 'a'.repeat(64),
  releasedOn: '2026-12-08',
};

describe('mobile app download facts', () => {
  describe('detectVisitorDevice', () => {
    it('recognises Android and iPhone browsers', () => {
      expect(detectVisitorDevice(UA.androidChrome)).toBe('android');
      expect(detectVisitorDevice(UA.androidFacebook)).toBe('android');
      expect(detectVisitorDevice(UA.iphoneSafari)).toBe('ios');
    });

    it('treats a touch-screen "Macintosh" as an iPad and a normal Mac as a computer', () => {
      expect(detectVisitorDevice(UA.macSafari, 5)).toBe('ios');
      expect(detectVisitorDevice(UA.macSafari, 0)).toBe('other');
    });

    it('treats computers and an empty user agent as "other"', () => {
      expect(detectVisitorDevice(UA.windowsChrome)).toBe('other');
      expect(detectVisitorDevice('')).toBe('other');
    });
  });

  describe('isInAppBrowser', () => {
    it('flags Facebook, Instagram and Android WebView browsers', () => {
      expect(isInAppBrowser(UA.androidFacebook)).toBe(true);
      expect(isInAppBrowser(UA.iphoneInstagram)).toBe(true);
    });

    it('does not flag normal browsers', () => {
      expect(isInAppBrowser(UA.androidChrome)).toBe(false);
      expect(isInAppBrowser(UA.iphoneSafari)).toBe(false);
      expect(isInAppBrowser(UA.windowsChrome)).toBe(false);
    });
  });

  describe('formatFileSize', () => {
    it('shows whole megabytes', () => {
      expect(formatFileSize(90_177_536)).toBe('86 MB');
      expect(formatFileSize(105_906_176)).toBe('101 MB');
    });

    it('returns an empty string for a missing size', () => {
      expect(formatFileSize(0)).toBe('');
      expect(formatFileSize(Number.NaN)).toBe('');
    });
  });

  describe('isMobileAppAvailable', () => {
    const none: MobileAppDownloads = {
      android: { apk: null, playUrl: null, minOs: 'Android 7.0' },
      ios: { testFlightUrl: null, appStoreUrl: null, minOs: 'iOS 15.5' },
    };

    it('is false while every link is null', () => {
      expect(isMobileAppAvailable('android', none)).toBe(false);
      expect(isMobileAppAvailable('ios', none)).toBe(false);
    });

    it('is true as soon as one real channel exists for that phone only', () => {
      const apkOnly = { ...none, android: { ...none.android, apk: GOOD_APK } };
      expect(isMobileAppAvailable('android', apkOnly)).toBe(true);
      expect(isMobileAppAvailable('ios', apkOnly)).toBe(false);

      const testFlightOnly = { ...none, ios: { ...none.ios, testFlightUrl: 'https://testflight.apple.com/join/AbCd1234' } };
      expect(isMobileAppAvailable('ios', testFlightOnly)).toBe(true);
      expect(isMobileAppAvailable('android', testFlightOnly)).toBe(false);
    });
  });

  describe('mobileAppApkProblems', () => {
    it('accepts a complete, versioned HTTPS entry', () => {
      expect(mobileAppApkProblems(GOOD_APK)).toEqual([]);
    });

    it('rejects a plain-HTTP link', () => {
      expect(mobileAppApkProblems({ ...GOOD_APK, url: GOOD_APK.url.replace('https://', 'http://') })).toContain(
        'url must be https',
      );
    });

    it('rejects a file name that does not carry this version and build', () => {
      expect(mobileAppApkProblems({ ...GOOD_APK, build: 32 })).toContain('file name must end with -<version>-<build>.apk');
      expect(mobileAppApkProblems({ ...GOOD_APK, url: 'https://example.com/app-releases/android/latest.apk' })).toContain(
        'file name must end with -<version>-<build>.apk',
      );
    });

    it('rejects a malformed checksum, size or date', () => {
      expect(mobileAppApkProblems({ ...GOOD_APK, sha256: 'ABC' })).toContain('sha256 must be 64 lower-case hex characters');
      expect(mobileAppApkProblems({ ...GOOD_APK, sizeBytes: 0 })).toContain('sizeBytes is missing or too small');
      expect(mobileAppApkProblems({ ...GOOD_APK, releasedOn: '08/12/2026' })).toContain(
        'releasedOn must be a real YYYY-MM-DD date',
      );
    });
  });

  /** Guards the real values: a bad paste into MOBILE_APP_DOWNLOADS must fail here, not on the live site. */
  describe('published MOBILE_APP_DOWNLOADS', () => {
    it('has a valid Android file entry, or none', () => {
      const apk = MOBILE_APP_DOWNLOADS.android.apk;
      if (apk) {
        expect(mobileAppApkProblems(apk)).toEqual([]);
      } else {
        expect(apk).toBeNull();
      }
    });

    it('only links to the real store and TestFlight hosts for this app', () => {
      const { android, ios } = MOBILE_APP_DOWNLOADS;
      if (android.playUrl) {
        expect(android.playUrl).toBe(`https://play.google.com/store/apps/details?id=${MOBILE_APP_PACKAGE_ID}`);
      }
      if (ios.testFlightUrl) {
        expect(ios.testFlightUrl).toMatch(/^https:\/\/testflight\.apple\.com\/join\/[A-Za-z0-9]+$/);
      }
      if (ios.appStoreUrl) {
        expect(ios.appStoreUrl).toMatch(/^https:\/\/apps\.apple\.com\/([a-z]{2}\/)?app\/[^?#]*id\d+$/);
      }
      expect(android.playUrl === null || typeof android.playUrl === 'string').toBe(true);
    });
  });

  describe('translations', () => {
    const isNewKey = (key: string) =>
      key.startsWith('download.') ||
      key.startsWith('mobileApp.') ||
      key === 'footer.downloadApp' ||
      key === 'home.v2.app.download';

    it('has every download and mobile-app key in Arabic and German too', () => {
      const keys = Object.keys(MESSAGES_EN).filter(isNewKey);
      expect(keys.length).toBeGreaterThan(40);
      for (const key of keys) {
        expect(MESSAGES_AR[key]).withContext(`ar ${key}`).toBeTruthy();
        expect(MESSAGES_DE[key]).withContext(`de ${key}`).toBeTruthy();
      }
    });
  });
});
