import { Injectable } from '@angular/core';
import { HttpClient, HttpContext } from '@angular/common/http';
import { Observable, of, shareReplay } from 'rxjs';
import { map } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { COMPANY_INDEPENDENT } from './tenant-context.service';

/** Reference lists are the same for every company — never cancelled on a company switch. */
const SHARED = { context: new HttpContext().set(COMPANY_INDEPENDENT, true) };

export interface CountryOption { name: string; code: string; currencyCode?: string; timeZone?: string; }
export interface CurrencyOption { code: string; name: string; }
export interface TimezoneOption { id: string; displayName: string; offset: number; }

@Injectable({ providedIn: 'root' })
export class LookupService {
  private readonly base = `${environment.apiUrl}/lookup`;

  private countries$?: Observable<CountryOption[]>;
  private currencies$?: Observable<CurrencyOption[]>;
  private timezones$?: Observable<TimezoneOption[]>;

  constructor(private http: HttpClient) {}

  getCountries(): Observable<CountryOption[]> {
    this.countries$ ??= this.http.get<CountryOption[]>(`${this.base}/countries`, SHARED).pipe(shareReplay(1));
    return this.countries$;
  }

  getCurrencies(): Observable<CurrencyOption[]> {
    this.currencies$ ??= this.http.get<CurrencyOption[]>(`${this.base}/currencies`, SHARED).pipe(shareReplay(1));
    return this.currencies$;
  }

  getTimezones(): Observable<TimezoneOption[]> {
    this.timezones$ ??= this.http.get<TimezoneOption[]>(`${this.base}/timezones`, SHARED).pipe(shareReplay(1));
    return this.timezones$;
  }

  getCountryNames(): Observable<string[]> {
    return this.getCountries().pipe(map(c => c.map(x => x.name)));
  }

  /** Country name → that country's default currency code. */
  getCountryCurrencies(): Observable<Map<string, string>> {
    return this.getCountries().pipe(
      map(list => new Map(
        list.filter(c => !!c.currencyCode).map(c => [c.name, c.currencyCode as string] as [string, string])
      ))
    );
  }

  /** Country name → that country's default time zone (IANA id). */
  getCountryTimeZones(): Observable<Map<string, string>> {
    return this.getCountries().pipe(
      map(list => new Map(
        list.filter(c => !!c.timeZone).map(c => [c.name, c.timeZone as string] as [string, string])
      ))
    );
  }

  getCurrencyCodes(): Observable<string[]> {
    return this.getCurrencies().pipe(map(c => c.map(x => x.code)));
  }

  getTimezoneIds(): Observable<string[]> {
    return this.getTimezones().pipe(map(t => t.map(x => x.id)));
  }
}
