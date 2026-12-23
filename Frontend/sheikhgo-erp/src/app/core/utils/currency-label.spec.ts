import { formatMoney, formatReportingAmounts, formatReportingMoney } from '../subscription/subscription.util';
import { formatCurrency } from '../models/platform.model';
import { currencyLabel, relabelCurrency } from './currency-label';

describe('currency labels (SG-47: PKR reads "Rs.")', () => {
  it('writes PKR as Rs. and every other currency as its ISO code', () => {
    expect(currencyLabel('PKR')).toBe('Rs.');
    expect(currencyLabel(' pkr ')).toBe('Rs.');
    expect(currencyLabel('AED')).toBe('AED');
    expect(currencyLabel(null)).toBe('');
  });

  it('relabels Intl output for PKR only', () => {
    expect(relabelCurrency('PKR 1,000', 'PKR')).toBe('Rs. 1,000');
    expect(relabelCurrency('-PKR 1,000', 'PKR')).toBe('-Rs. 1,000');
    expect(relabelCurrency('USD 5', 'USD')).toBe('USD 5');
  });

  it('shows the yearly price as Rs. 17,000 in every formatter', () => {
    expect(formatMoney(17_000, 'PKR')).toBe('Rs. 17,000');
    expect(formatCurrency(17_000, 'PKR')).toBe('Rs. 17k');
    expect(formatCurrency(500, 'PKR')).toBe('Rs. 500');
  });

  it('keeps the paise of a reporting figure and drops them on a whole amount', () => {
    expect(formatReportingMoney(1_416.67, 'PKR')).toBe('Rs. 1,416.67');
    expect(formatReportingMoney(14_166.67, 'PKR')).toBe('Rs. 14,166.67');
    expect(formatReportingMoney(170_000, 'PKR')).toBe('Rs. 170,000');
    expect(formatReportingAmounts([{ currencyCode: 'PKR', amount: 1_416.67 }, { currencyCode: 'AED', amount: 100 }]))
      .toBe('Rs. 1,416.67 · AED 100.00');
  });
});
