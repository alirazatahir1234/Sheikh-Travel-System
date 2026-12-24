import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AppConfigService } from '../../../core/services/app-config.service';
import * as M from './cargo.models';

/** The goods transport API. The auth interceptor adds the company; nothing here picks one. */
@Injectable({ providedIn: 'root' })
export class CargoApi {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);

  private get base(): string { return `${this.config.apiUrl}/cargo`; }

  company(): Observable<M.CargoCompanyDefaults> { return this.http.get<M.CargoCompanyDefaults>(`${this.base}/company`); }

  parties(search: string): Observable<M.CargoParty[]> {
    return this.http.get<M.CargoParty[]>(`${this.base}/parties`, { params: search ? new HttpParams().set('search', search) : undefined });
  }

  createParty(party: M.CargoPartyInput): Observable<M.CargoParty> { return this.http.post<M.CargoParty>(`${this.base}/parties`, party); }
  /** Places where this company took goods off before, the latest first. */
  places(): Observable<M.CargoPlace[]> { return this.http.get<M.CargoPlace[]>(`${this.base}/places`); }

  bilties(q: { status?: M.BiltyStatus | null; search?: string; page: number; pageSize: number }): Observable<M.BiltyPage> {
    let params = new HttpParams().set('page', q.page).set('pageSize', q.pageSize);
    if (q.status) params = params.set('status', q.status);
    if (q.search) params = params.set('search', q.search);
    return this.http.get<M.BiltyPage>(`${this.base}/bilties`, { params });
  }

  summary(): Observable<M.BiltySummary> { return this.http.get<M.BiltySummary>(`${this.base}/bilties/summary`); }
  bilty(id: number): Observable<M.BiltyDetail> { return this.http.get<M.BiltyDetail>(`${this.base}/bilties/${id}`); }
  biltyTrack(id: number): Observable<M.CargoTrack> { return this.http.get<M.CargoTrack>(`${this.base}/bilties/${id}/track`); }
  findByCode(code: string): Observable<{ id: number }> {
    return this.http.get<{ id: number }>(`${this.base}/bilties/by-code/${encodeURIComponent(code)}`);
  }

  /** `clientRequestId` is made once per form: sending it twice gives the same bilty back instead of a second one. */
  createBilty(clientRequestId: string, bilty: M.BiltyInput): Observable<M.SavedBilty> {
    return this.http.post<M.SavedBilty>(`${this.base}/bilties`, { clientRequestId, bilty });
  }

  cancelBilty(id: number, reason: string): Observable<void> { return this.http.post<void>(`${this.base}/bilties/${id}/cancel`, { reason }); }
  deliver(id: number, d: M.DeliverInput): Observable<void> { return this.http.post<void>(`${this.base}/bilties/${id}/deliver`, d); }

  vehicles(): Observable<M.CargoVehicle[]> { return this.http.get<M.CargoVehicle[]>(`${this.base}/loads/vehicles`); }
  createVehicle(v: M.CargoVehicleInput): Observable<{ id: number }> { return this.http.post<{ id: number }>(`${this.base}/vehicles`, v); }
  updateVehicle(id: number, v: M.CargoVehicleInput): Observable<void> { return this.http.put<void>(`${this.base}/vehicles/${id}`, v); }
  stopVehicle(id: number): Observable<void> { return this.http.post<void>(`${this.base}/vehicles/${id}/stop`, {}); }
  liveLoads(): Observable<M.CargoLoad[]> { return this.http.get<M.CargoLoad[]>(`${this.base}/loads/live`); }
  load(loadId: number): Observable<M.CargoLoad> { return this.http.get<M.CargoLoad>(`${this.base}/loads/${loadId}`); }
  loadTrack(loadId: number): Observable<M.CargoTrack> { return this.http.get<M.CargoTrack>(`${this.base}/loads/${loadId}/track`); }
  /** `payloadKg` is kept for a vehicle that has none yet; for the others the API uses the stored one. Without a `driver` it is the usual one. */
  createLoad(clientRequestId: string, vehicleId: number, biltyIds: number[], payloadKg: number | null, driver: M.CargoDriver | null): Observable<M.SavedLoad> {
    return this.http.post<M.SavedLoad>(`${this.base}/loads`, { clientRequestId, vehicleId, biltyIds, payloadKg, driver });
  }
  unload(loadId: number, u: M.UnloadInput): Observable<void> { return this.http.post<void>(`${this.base}/loads/${loadId}/unload`, u); }
}
