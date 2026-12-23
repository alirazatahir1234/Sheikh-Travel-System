import { TestBed } from '@angular/core/testing';
import { HTTP_INTERCEPTORS, provideHttpClient, withInterceptorsFromDi } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { BehaviorSubject, Subject, combineLatest } from 'rxjs';
import { distinctUntilChanged, map, skip } from 'rxjs/operators';
import { GpsScopeFilterService } from './gps-scope-filter.service';
import { AuthInterceptor } from '../../core/interceptors/auth.interceptor';
import { AuthService } from '../../core/services/auth.service';
import { AppConfigService } from '../../core/services/app-config.service';
import { TenantContextService } from '../../core/services/tenant-context.service';
import { VehicleService } from '../../core/services/vehicle.service';
import { PagedResult } from '../../core/models/common.model';
import { VehicleListItem } from '../../core/models/vehicle.model';

describe('GpsScopeFilterService', () => {
  const STORAGE_KEY = 'stb-gps-scope-filters';
  let tenantId$: BehaviorSubject<number | null>;
  let isAllCompanies$: BehaviorSubject<boolean>;
  let responses: Subject<PagedResult<VehicleListItem>>[];
  let getAll: jasmine.Spy;

  const page = (ids: number[]) =>
    ({ items: ids.map(id => ({ id, name: `V${id}`, status: 'Active' })) } as unknown as PagedResult<VehicleListItem>);

  function create(): GpsScopeFilterService {
    TestBed.configureTestingModule({
      providers: [
        {
          provide: TenantContextService,
          useValue: (() => {
            const contextKey$ = combineLatest([tenantId$, isAllCompanies$]).pipe(
              map(([id, all]) => (all ? 'all' : String(id ?? ''))),
              distinctUntilChanged()
            );
            return {
              canUseSwitcher: true,
              hasConcreteTenant: true,
              get currentTenantId() { return tenantId$.value; },
              tenantId$,
              isAllCompanies$,
              contextKey$,
              // Like the real context: fires once per real switch, never on subscribe.
              companyChanged$: contextKey$.pipe(skip(1))
            };
          })()
        },
        { provide: VehicleService, useValue: { getAll } }
      ]
    });
    return TestBed.inject(GpsScopeFilterService);
  }

  beforeEach(() => {
    localStorage.removeItem(STORAGE_KEY);
    tenantId$ = new BehaviorSubject<number | null>(2);
    isAllCompanies$ = new BehaviorSubject(false);
    responses = [];
    getAll = jasmine.createSpy('getAll').and.callFake(() => {
      const s = new Subject<PagedResult<VehicleListItem>>();
      responses.push(s);
      return s;
    });
  });

  afterEach(() => localStorage.removeItem(STORAGE_KEY));

  it('loads vehicles exactly once on start', () => {
    create();

    expect(getAll).toHaveBeenCalledTimes(1);
  });

  it('keeps the restored vehicle filter instead of wiping it on start', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ vehicleFilterId: 50 }));

    const service = create();
    responses[0].next(page([50, 51]));

    expect(service.vehicleFilterId).toBe(50);
  });

  it('reloads once per company change and clears the vehicle filter', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ vehicleFilterId: 50 }));
    const service = create();
    responses[0].next(page([50]));

    tenantId$.next(3);

    expect(getAll).toHaveBeenCalledTimes(2);
    expect(service.vehicleFilterId).toBeNull();
  });

  it('ignores a repeat of the same company', () => {
    create();

    tenantId$.next(2);
    isAllCompanies$.next(false);

    expect(getAll).toHaveBeenCalledTimes(1);
  });

  it('drops a stale response when the company changes mid-request', () => {
    const service = create();

    tenantId$.next(3);
    responses[0].next(page([1, 2, 3])); // late answer for the previous company
    expect(service.vehicles).toEqual([]);

    responses[1].next(page([9]));
    expect(service.vehicles.map(v => v.id)).toEqual([9]);
  });
});

/**
 * SG-06: a company switch in the header must leave the GPS pages with the new company's vehicles.
 * Runs the real tenant context and the real interceptor, whose switch cancel used to kill the
 * vehicles request this service had just sent for the new company.
 */
describe('GpsScopeFilterService company switch (SG-06)', () => {
  let httpMock: HttpTestingController;
  let tenantContext: TenantContextService;
  let service: GpsScopeFilterService;

  const vehiclesReq = (): TestRequest =>
    httpMock.expectOne(r => r.method === 'GET' && /\/vehicles$/.test(r.url));

  const page = (...rows: Array<{ id: number; name: string }>) => ({
    items: rows.map(r => ({ ...r, registrationNumber: `REG-${r.id}`, status: 1 })),
    totalCount: rows.length,
    page: 1,
    pageSize: 500
  });

  beforeEach(() => {
    localStorage.removeItem('selectedTenantId');
    localStorage.removeItem('stb-gps-scope-filters');
    const auth = jasmine.createSpyObj<AuthService>('AuthService', ['getToken', 'hasPermission', 'logout', 'refreshToken']);
    auth.getToken.and.returnValue('tok');
    auth.hasPermission.and.callFake((p: string) => p === 'Platform.Tenants.View');

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptorsFromDi()),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: auth },
        { provide: AppConfigService, useValue: { authMode: 'bearer' } },
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }
      ]
    });

    httpMock = TestBed.inject(HttpTestingController);
    tenantContext = TestBed.inject(TenantContextService);
    tenantContext.selectTenantById(1);
    service = TestBed.inject(GpsScopeFilterService);
    vehiclesReq().flush(page({ id: 11, name: 'Chand Unit 1' }));
  });

  afterEach(() => {
    httpMock.verify();
    localStorage.removeItem('selectedTenantId');
    localStorage.removeItem('stb-gps-scope-filters');
  });

  it('loads the new company\'s vehicles after a switch (the request is not cancelled)', () => {
    expect(service.vehicles.map(v => v.id)).toEqual([11]);

    tenantContext.selectTenantById(2);

    const req = vehiclesReq();
    expect(req.cancelled).toBeFalse();
    expect(req.request.headers.get('X-Tenant-Id')).toBe('2');
    req.flush(page({ id: 21, name: 'Hannan Car' }));

    expect(service.vehicles.map(v => v.id)).toEqual([21]);
    expect(service.vehiclesLoading).toBeFalse();
  });

  it('never shows the previous company\'s vehicles while the new list loads', () => {
    tenantContext.selectTenantById(2);

    expect(service.vehicles).toEqual([]);
    expect(service.vehiclesLoading).toBeTrue();
    vehiclesReq().flush(page());
  });

  it('reports loading as finished before it emits the loaded list', () => {
    const seen: Array<{ ids: number[]; loading: boolean }> = [];
    service.vehicles$.subscribe(list =>
      seen.push({ ids: list.map(v => v.id), loading: service.vehiclesLoading }));

    tenantContext.selectTenantById(2);
    vehiclesReq().flush(page({ id: 21, name: 'Hannan Car' }));

    expect(seen[seen.length - 1]).toEqual({ ids: [21], loading: false });
    expect(seen.some(s => s.ids.includes(11) && s.loading)).toBeFalse();
  });

  it('a second switch drops the first company\'s list still in flight', () => {
    tenantContext.selectTenantById(2);
    const first = vehiclesReq();
    tenantContext.selectTenantById(3);

    expect(first.cancelled).toBeTrue();
    vehiclesReq().flush(page({ id: 31, name: 'Third' }));
    expect(service.vehicles.map(v => v.id)).toEqual([31]);
  });

  it('emits scope$ and companyScope$ on company switch even when vehicleId stays null', () => {
    const scopes: Array<{ companyId: number | null; vehicleId: number | null }> = [];
    const companies: Array<number | null> = [];
    service.scope$.subscribe(s => scopes.push(s));
    service.companyScope$.subscribe(c => companies.push(c));

    tenantContext.selectTenantById(2);
    vehiclesReq().flush(page({ id: 21, name: 'Hannan Car' }));

    expect(scopes).toEqual([
      { companyId: 1, vehicleId: null },
      { companyId: 2, vehicleId: null }
    ]);
    expect(companies).toEqual([1, 2]);
  });
});
