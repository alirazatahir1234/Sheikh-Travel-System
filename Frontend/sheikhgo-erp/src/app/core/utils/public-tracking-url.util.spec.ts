import { publicTrackingUrl } from './public-tracking-url.util';

describe('publicTrackingUrl', () => {
  it('uses the API address when the ERP is hosted elsewhere', () => {
    expect(publicTrackingUrl('/t/abc', 'https://api.example.com/api', 'https://www.example.com'))
      .toBe('https://api.example.com/t/abc');
  });

  it('keeps the page address when the API is proxied on the same host', () => {
    expect(publicTrackingUrl('t/abc', '/api', 'http://localhost:4200')).toBe('http://localhost:4200/t/abc');
  });

  it('leaves an absolute link alone', () => {
    expect(publicTrackingUrl('https://x.test/t/abc', '/api', 'http://localhost:4200')).toBe('https://x.test/t/abc');
  });
});
