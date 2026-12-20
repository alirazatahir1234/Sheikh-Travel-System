import { MoneyPipe, MoneyExactPipe, CurrencyTextPipe } from './money.pipes';

describe('MoneyPipe', () => {
  const pipe = new MoneyPipe();

  it('formats PKR amounts with Rs. and no decimals', () => {
    expect(pipe.transform(12500)).toBe('Rs. 12,500');
  });

  it('formats with explicit fraction digits', () => {
    expect(pipe.transform(285.5, null, 2)).toBe('Rs. 285.50');
  });

  it('formats negative amounts with a minus sign', () => {
    expect(pipe.transform(-500)).toBe('− Rs. 500');
  });

  it('shows a dash for null', () => {
    expect(pipe.transform(null)).toBe('—');
  });

  it('uses the given currency code', () => {
    expect(pipe.transform(1200, 'AED')).toBe('AED 1,200.00');
  });

  it('uses DEFAULT_CURRENCY when code is null', () => {
    expect(pipe.transform(1000, null)).toBe('Rs. 1,000');
  });
});

describe('MoneyExactPipe', () => {
  const pipe = new MoneyExactPipe();

  it('keeps paise when present', () => {
    expect(pipe.transform(999.5)).toBe('Rs. 999.50');
  });

  it('shows whole amounts without decimals', () => {
    expect(pipe.transform(1000)).toBe('Rs. 1,000');
  });

  it('shows a dash for null', () => {
    expect(pipe.transform(null)).toBe('—');
  });
});

describe('CurrencyTextPipe', () => {
  const pipe = new CurrencyTextPipe();

  it('replaces {c} with Rs. for PKR', () => {
    expect(pipe.transform('Amount ({c})')).toBe('Amount (Rs.)');
  });

  it('replaces {c}/km', () => {
    expect(pipe.transform('{c}/km')).toBe('Rs./km');
  });

  it('uses the given currency code', () => {
    expect(pipe.transform('({c})', 'AED')).toBe('(AED)');
  });

  it('returns empty string for null input', () => {
    expect(pipe.transform(null)).toBe('');
  });
});
