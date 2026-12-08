import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MobileAppApk, MobileAppDownloads } from '../../core/mobile-app';
import { DownloadPage } from './download.page';

const APK: MobileAppApk = {
  url: 'https://sheikhgo-media.sheikhgo.workers.dev/app-releases/android/SheikhGo-Tracking-1.0.6-31.apk',
  version: '1.0.6',
  build: 31,
  sizeBytes: 90_177_536,
  sha256: 'b'.repeat(64),
  releasedOn: '2026-12-08',
};

const NOTHING: MobileAppDownloads = {
  android: { apk: null, playUrl: null, minOs: 'Android 7.0' },
  ios: { testFlightUrl: null, appStoreUrl: null, minOs: 'iOS 15.5' },
};

describe('DownloadPage', () => {
  let fixture: ComponentFixture<DownloadPage>;
  let page: DownloadPage;

  const el = (testId: string) =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>(`[data-testid="${testId}"]`);

  /** Applies a state after ngOnInit so the test, not the test browser's user agent, decides the device. */
  const render = (
    downloads: MobileAppDownloads,
    device: 'android' | 'ios' | 'other' = 'other',
    inAppBrowser = false,
  ) => {
    page.downloads.set(downloads);
    page.device.set(device);
    page.inAppBrowser.set(inAppBrowser);
    fixture.detectChanges();
  };

  beforeEach(async () => {
    localStorage.removeItem('sheikhgo.website.lang');
    await TestBed.configureTestingModule({
      imports: [DownloadPage],
      providers: [provideRouter([])],
    }).compileComponents();
    fixture = TestBed.createComponent(DownloadPage);
    page = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('shows "Coming soon" with no link at all while nothing is published', () => {
    render(NOTHING);

    expect(el('download-android-soon')?.textContent).toContain('Coming soon');
    expect(el('download-ios-soon')?.textContent).toContain('Coming soon');
    expect(el('download-android-soon')?.tagName).toBe('SPAN');
    expect(el('download-ios-soon')?.getAttribute('aria-disabled')).toBe('true');
    expect(el('download-apk')).toBeNull();
    expect(el('download-play')).toBeNull();
    expect(el('download-testflight')).toBeNull();
    expect(el('download-appstore')).toBeNull();
  });

  it('links the Android button straight to the published file with its version, size and checksum', () => {
    render({ ...NOTHING, android: { ...NOTHING.android, apk: APK } });

    const link = el('download-apk') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe(APK.url);
    expect(el('download-apk-meta')?.textContent).toContain('1.0.6');
    expect(el('download-apk-meta')?.textContent).toContain('86 MB');
    expect(el('download-apk-meta')?.textContent).toContain('2026');
    expect(el('download-apk-sha')?.textContent).toBe(APK.sha256);
    expect(el('download-android-soon')).toBeNull();
    // iPhone is still not available and must still say so.
    expect(el('download-ios-soon')).not.toBeNull();
  });

  it('adds the Google Play button next to the file when the listing is live', () => {
    const playUrl = 'https://play.google.com/store/apps/details?id=com.sheikhgo.fleet';
    render({ ...NOTHING, android: { ...NOTHING.android, apk: APK, playUrl } });

    const play = el('download-play') as HTMLAnchorElement;
    expect(play.getAttribute('href')).toBe(playUrl);
    expect(play.getAttribute('target')).toBe('_blank');
    expect(play.getAttribute('rel')).toContain('noopener');
    expect(el('download-apk')).not.toBeNull();
  });

  it('shows the TestFlight link and its steps before the App Store listing exists', () => {
    const testFlightUrl = 'https://testflight.apple.com/join/AbCd1234';
    render({ ...NOTHING, ios: { ...NOTHING.ios, testFlightUrl } });

    expect((el('download-testflight') as HTMLAnchorElement).getAttribute('href')).toBe(testFlightUrl);
    expect(el('download-ios')?.querySelectorAll('ol li').length).toBe(3);
    expect(el('download-appstore')).toBeNull();
    expect(el('download-ios-soon')).toBeNull();
  });

  it('switches the iPhone button to the App Store once that link is set', () => {
    const appStoreUrl = 'https://apps.apple.com/app/sheikhgo-tracking/id1234567890';
    render({
      ...NOTHING,
      ios: { ...NOTHING.ios, testFlightUrl: 'https://testflight.apple.com/join/AbCd1234', appStoreUrl },
    });

    expect((el('download-appstore') as HTMLAnchorElement).getAttribute('href')).toBe(appStoreUrl);
    expect(el('download-testflight')).toBeNull();
  });

  it('puts the card for the visitor\'s own phone first', () => {
    const order = () =>
      Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.download-card')).map(card => card.id);

    render(NOTHING, 'ios');
    expect(order()).toEqual(['ios', 'android']);

    render(NOTHING, 'android');
    expect(order()).toEqual(['android', 'ios']);
  });

  it('shows the QR code only on a computer', () => {
    render(NOTHING, 'other');
    expect(el('download-qr')).not.toBeNull();

    render(NOTHING, 'android');
    expect(el('download-qr')).toBeNull();
  });

  it('warns Android visitors inside an in-app browser, and nobody else', () => {
    const withApk = { ...NOTHING, android: { ...NOTHING.android, apk: APK } };

    render(withApk, 'android', true);
    expect(el('download-inapp-hint')).not.toBeNull();

    render(withApk, 'android', false);
    expect(el('download-inapp-hint')).toBeNull();

    render(withApk, 'ios', true);
    expect(el('download-inapp-hint')).toBeNull();
  });
});
