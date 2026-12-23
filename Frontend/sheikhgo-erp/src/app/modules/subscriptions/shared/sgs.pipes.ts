import { Pipe, PipeTransform } from '@angular/core';
import { CurrencyAmount } from '../../../core/subscription/subscription.models';
import {
  formatAmounts, formatDay, formatMoney, formatNumber, formatReportingAmounts, formatReportingMoney
} from '../../../core/subscription/subscription.util';

/** `{{ 165000 | sgsMoney:'PKR' }}` → "Rs. 165,000". The currency always comes from the data. */
@Pipe({ name: 'sgsMoney', standalone: true })
export class SgsMoneyPipe implements PipeTransform {
  transform(amount: number | null | undefined, currencyCode: string | null | undefined): string {
    return formatMoney(amount, currencyCode);
  }
}

/** A reporting figure (MRR) with its paise: `{{ 1416.67 | sgsReportingMoney:'PKR' }}` → "Rs. 1,416.67". */
@Pipe({ name: 'sgsReportingMoney', standalone: true })
export class SgsReportingMoneyPipe implements PipeTransform {
  transform(amount: number | null | undefined, currencyCode: string | null | undefined): string {
    return formatReportingMoney(amount, currencyCode);
  }
}

/** Per-currency reporting totals (MRR, ARR) on one line, with paise. */
@Pipe({ name: 'sgsReportingAmounts', standalone: true })
export class SgsReportingAmountsPipe implements PipeTransform {
  transform(amounts: readonly CurrencyAmount[] | null | undefined): string {
    return formatReportingAmounts(amounts);
  }
}

/** Per-currency totals on one line. */
@Pipe({ name: 'sgsAmounts', standalone: true })
export class SgsAmountsPipe implements PipeTransform {
  transform(amounts: readonly CurrencyAmount[] | null | undefined): string {
    return formatAmounts(amounts);
  }
}

/** A calendar date from the API ("2026-12-02") as "2 Dec" or, with `true`, "2 Dec 2026". */
@Pipe({ name: 'sgsDay', standalone: true })
export class SgsDayPipe implements PipeTransform {
  transform(iso: string | null | undefined, withYear = false): string {
    return formatDay(iso, withYear);
  }
}

/** A plain amount without currency, for table columns whose header names the currency. */
@Pipe({ name: 'sgsNumber', standalone: true })
export class SgsNumberPipe implements PipeTransform {
  transform(value: number | null | undefined, fractionDigits = 0): string {
    return value === null || value === undefined ? '—' : formatNumber(value, fractionDigits);
  }
}

/** A limit value: a number, or ∞ when there is none. */
@Pipe({ name: 'sgsLimit', standalone: true })
export class SgsLimitPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return value === null || value === undefined ? '∞' : formatNumber(value);
  }
}
