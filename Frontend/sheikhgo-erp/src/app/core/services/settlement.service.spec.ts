import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { SettlementService } from './settlement.service';

describe('SettlementService', () => {
  let service: SettlementService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [HttpClientTestingModule] });
    service = TestBed.inject(SettlementService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('posts a draft to the route the API exposes (POST /settlements/generate)', () => {
    let id = 0;
    service.generateDraft({ driverId: 3, periodStart: '2026-12-01', periodEnd: '2026-12-07', adjustments: 0 })
      .subscribe(v => (id = v));

    const req = http.expectOne(`${environment.apiUrl}/settlements/generate`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ driverId: 3, periodStart: '2026-12-01', periodEnd: '2026-12-07', adjustments: 0 });
    req.flush(41);

    expect(id).toBe(41);
  });
});
