import { csvEscape } from './client-tracking-links-page.component';

/**
 * QA R4-SEC-01 follow-up: the "Client" column of this export is the customer's name. A name such
 * as =HYPERLINK(...) was written as-is and ran as a formula when the CSV was opened.
 */
describe('client tracking links CSV export', () => {
  it('writes ordinary values unchanged', () => {
    expect(csvEscape('Ahmed Khan')).toBe('Ahmed Khan');
    expect(csvEscape('TRP-2026-0001')).toBe('TRP-2026-0001');
    expect(csvEscape('2026-12-22T09:00:00Z')).toBe('2026-12-22T09:00:00Z');
    expect(csvEscape('https://app.example.com/t/abc')).toBe('https://app.example.com/t/abc');
    expect(csvEscape(null)).toBe('');
    expect(csvEscape(undefined)).toBe('');
  });

  it('still quotes commas, quotes and line breaks', () => {
    expect(csvEscape('Khan, Ahmed')).toBe('"Khan, Ahmed"');
    expect(csvEscape('Ahmed "AK" Khan')).toBe('"Ahmed ""AK"" Khan"');
    expect(csvEscape('line one\nline two')).toBe('"line one\nline two"');
  });

  it('turns a value that would run as a formula into text', () => {
    expect(csvEscape('=1+1')).toBe("'=1+1");
    expect(csvEscape('+923001234567')).toBe("'+923001234567");
    expect(csvEscape('-2+3')).toBe("'-2+3");
    expect(csvEscape('@SUM(A1:A9)')).toBe("'@SUM(A1:A9)");
    expect(csvEscape('\t=1+1')).toBe("'\t=1+1");
  });

  it('neutralises a formula that also needs quoting', () => {
    expect(csvEscape('=HYPERLINK("http://evil.example","Open")')).toBe(
      '"\'=HYPERLINK(""http://evil.example"",""Open"")"'
    );
    expect(csvEscape('\r=1+1')).toBe('"\'\r=1+1"');
  });
});
