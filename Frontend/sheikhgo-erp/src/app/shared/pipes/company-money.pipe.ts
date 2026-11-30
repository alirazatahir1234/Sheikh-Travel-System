import { CurrencyPipe } from '@angular/common';
import { LOCALE_ID, Pipe, PipeTransform, inject } from '@angular/core';
import { CompanyCurrencyService } from '../../core/services/company-currency.service';

/**
 * Amount in the company's currency: `{{ wo.totalCost | companyMoney }}`, or with the record's own code
 * `{{ wo.totalCost | companyMoney: wo.currencyCode }}`. Never the browser's or a hard-coded "$".
 */
@Pipe({ name: 'companyMoney', standalone: true, pure: false })
export class CompanyMoneyPipe implements PipeTransform {
  private readonly company = inject(CompanyCurrencyService);
  private readonly inner = new CurrencyPipe(inject(LOCALE_ID));

  transform(value: number | string | null | undefined, currencyCode?: string | null, digits = '1.0-2'): string | null {
    if (value == null || value === '') return null;
    const code = currencyCode?.trim() || this.company.currency();
    return this.inner.transform(value, code, 'code', digits);
  }
}
