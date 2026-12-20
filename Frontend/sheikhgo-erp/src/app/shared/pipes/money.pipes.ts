import { Pipe, PipeTransform } from '@angular/core';
import { formatMoney, formatReportingMoney } from '../../core/subscription/subscription.util';
import { currencyLabel } from '../../core/utils/currency-label';
import { DEFAULT_CURRENCY } from '../../core/models/platform.model';

/**
 * `{{ 12500 | money }}` → "Rs. 12,500" (uses DEFAULT_CURRENCY when no code is given).
 * `{{ 285.5 | money:null:2 }}` → "Rs. 285.50".
 * `{{ 1200 | money:'AED' }}` → "AED 1,200.00".
 */
@Pipe({ name: 'money', standalone: true, pure: true })
export class MoneyPipe implements PipeTransform {
  transform(
    amount: number | null | undefined,
    currencyCode?: string | null,
    fractionDigits?: number
  ): string {
    return formatMoney(amount, currencyCode || DEFAULT_CURRENCY, fractionDigits);
  }
}

/**
 * Keeps paise when they exist, whole amounts stay whole.
 * `{{ 999.5 | moneyExact }}` → "Rs. 999.50"; `{{ 1000 | moneyExact }}` → "Rs. 1,000".
 */
@Pipe({ name: 'moneyExact', standalone: true, pure: true })
export class MoneyExactPipe implements PipeTransform {
  transform(amount: number | null | undefined, currencyCode?: string | null): string {
    return formatReportingMoney(amount, currencyCode || DEFAULT_CURRENCY);
  }
}

/**
 * Replaces `{c}` with the currency's display label.
 * `{{ 'Amount ({c})' | currencyText }}` → "Amount (Rs.)".
 * `{{ '{c}/km' | currencyText }}` → "Rs./km".
 * `{{ '({c})' | currencyText:'AED' }}` → "(AED)".
 */
@Pipe({ name: 'currencyText', standalone: true, pure: true })
export class CurrencyTextPipe implements PipeTransform {
  transform(template: string | null | undefined, currencyCode?: string | null): string {
    if (!template) return '';
    const label = currencyLabel((currencyCode || DEFAULT_CURRENCY).trim().toUpperCase());
    return template.replace(/\{c\}/g, label);
  }
}
