import { GreetingBannerComponent, greetingForHour } from './greeting-banner.component';

/**
 * QA DASH-008: the banner said "Good Evening" at 11:44 PM (and "Good Morning" at 2 AM).
 * Every boundary hour is pinned so a bucket cannot drift again.
 */
describe('GreetingBannerComponent greeting', () => {
  const expected: Array<[number, string]> = [
    [0, 'Hello'],
    [4, 'Hello'],
    [5, 'Good Morning'],
    [11, 'Good Morning'],
    [12, 'Good Afternoon'],
    [16, 'Good Afternoon'],
    [17, 'Good Evening'],
    [21, 'Good Evening'],
    [22, 'Hello'],
    [23, 'Hello']
  ];

  for (const [hour, greeting] of expected) {
    it(`greets with "${greeting}" at ${String(hour).padStart(2, '0')}:00`, () => {
      expect(greetingForHour(hour)).toBe(greeting);
    });
  }

  it('never says "Good Evening" late at night (the reported 11:44 PM case)', () => {
    const banner = new GreetingBannerComponent();
    banner.date = new Date(2026, 11, 22, 23, 44);
    expect(banner.greeting).toBe('Hello');
  });

  it('follows the current clock when no date is supplied, instead of freezing at creation time', () => {
    const banner = new GreetingBannerComponent();
    jasmine.clock().install();
    try {
      jasmine.clock().mockDate(new Date(2026, 11, 22, 16, 59));
      expect(banner.greeting).toBe('Good Afternoon');
      jasmine.clock().mockDate(new Date(2026, 11, 22, 17, 0));
      expect(banner.greeting).toBe('Good Evening');
    } finally {
      jasmine.clock().uninstall();
    }
  });
});
