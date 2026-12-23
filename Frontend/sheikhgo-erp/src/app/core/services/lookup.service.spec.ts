import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { LookupService } from './lookup.service';

describe('LookupService country currencies', () => {
  let service: LookupService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [HttpClientTestingModule] });
    service = TestBed.inject(LookupService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('maps each country name to its default currency with one request for names and currencies', () => {
    let names: string[] = [];
    let currencies = new Map<string, string>();
    service.getCountryNames().subscribe(v => (names = v));
    service.getCountryCurrencies().subscribe(v => (currencies = v));

    http.expectOne(`${environment.apiUrl}/lookup/countries`).flush([
      { name: 'Pakistan', code: 'PK', currencyCode: 'PKR' },
      { name: 'United Arab Emirates', code: 'AE', currencyCode: 'AED' }
    ]);

    expect(names).toEqual(['Pakistan', 'United Arab Emirates']);
    expect(currencies.get('Pakistan')).toBe('PKR');
    expect(currencies.get('United Arab Emirates')).toBe('AED');
  });

  it('leaves out countries an older API sends without a currency', () => {
    let currencies = new Map<string, string>([['stale', 'X']]);
    service.getCountryCurrencies().subscribe(v => (currencies = v));

    http.expectOne(`${environment.apiUrl}/lookup/countries`).flush([{ name: 'Pakistan', code: 'PK' }]);

    expect(currencies.size).toBe(0);
  });

  it('maps each country name to its default time zone from the same request', () => {
    let currencies = new Map<string, string>();
    let timeZones = new Map<string, string>();
    service.getCountryCurrencies().subscribe(v => (currencies = v));
    service.getCountryTimeZones().subscribe(v => (timeZones = v));

    http.expectOne(`${environment.apiUrl}/lookup/countries`).flush([
      { name: 'Pakistan', code: 'PK', currencyCode: 'PKR', timeZone: 'Asia/Karachi' },
      { name: 'United Arab Emirates', code: 'AE', currencyCode: 'AED', timeZone: 'Asia/Dubai' }
    ]);

    expect(timeZones.get('Pakistan')).toBe('Asia/Karachi');
    expect(timeZones.get('United Arab Emirates')).toBe('Asia/Dubai');
    expect(currencies.get('United Arab Emirates')).toBe('AED');
  });

  it('leaves out countries an older API sends without a time zone', () => {
    let timeZones = new Map<string, string>([['stale', 'X']]);
    service.getCountryTimeZones().subscribe(v => (timeZones = v));

    http.expectOne(`${environment.apiUrl}/lookup/countries`).flush([{ name: 'Pakistan', code: 'PK', currencyCode: 'PKR' }]);

    expect(timeZones.size).toBe(0);
  });
});
