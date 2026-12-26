import { rememberReturn, takeReturn } from './return-after-sign-in.util';

describe('return after sign-in', () => {
  beforeEach(() => sessionStorage.clear());

  it('gives a scanned cargo code back once', () => {
    rememberReturn('/cargo/q/Ab12_x-9?p=3');
    expect(takeReturn()).toBe('/cargo/q/Ab12_x-9?p=3');
    expect(takeReturn()).toBeNull();
  });

  it('remembers nothing else', () => {
    for (const url of ['https://example.com', '//example.com', '/platform/tenants', '/cargo/q/../../x', '/cargo/q/a?next=https://example.com', '']) {
      rememberReturn(url);
      expect(takeReturn()).withContext(url).toBeNull();
    }
  });
});
