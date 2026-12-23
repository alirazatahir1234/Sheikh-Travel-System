import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Invoice, InvoiceBillingSummary, InvoiceDetail, InvoiceFilter } from '../models/invoice.model';
import { PagedResult } from '../models/common.model';

@Injectable({ providedIn: 'root' })
export class InvoiceService {
  private readonly base = `${environment.apiUrl}/invoices`;

  constructor(private http: HttpClient) {}

  getAll(page = 1, pageSize = 20, filter?: InvoiceFilter): Observable<PagedResult<Invoice>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (filter?.status) params = params.set('status', filter.status);
    if (filter?.paymentStatus) params = params.set('paymentStatus', filter.paymentStatus);
    if (filter?.bookingId) params = params.set('bookingId', filter.bookingId);
    if (filter?.tripId) params = params.set('tripId', filter.tripId);
    if (filter?.customerId) params = params.set('customerId', filter.customerId);
    if (filter?.issuedFrom) params = params.set('issuedFrom', filter.issuedFrom);
    if (filter?.issuedTo) params = params.set('issuedTo', filter.issuedTo);
    return this.http.get<PagedResult<Invoice>>(this.base, { params });
  }

  /** Every invoice of the current filter in one page, for the client-side CSV (as PaymentService.exportCsv). */
  exportCsv(filter?: InvoiceFilter): Observable<PagedResult<Invoice>> {
    return this.getAll(1, 10000, filter);
  }

  getBillingSummary(): Observable<InvoiceBillingSummary> {
    return this.http.get<InvoiceBillingSummary>(`${this.base}/billing-summary`);
  }

  getById(id: number): Observable<InvoiceDetail> {
    return this.http.get<InvoiceDetail>(`${this.base}/${id}`);
  }

  issueFromBooking(bookingId: number): Observable<number> {
    return this.http.post<number>(`${this.base}/from-booking/${bookingId}`, {});
  }

  issueFromTrip(tripId: number): Observable<number> {
    return this.http.post<number>(`${this.base}/from-trip/${tripId}`, {});
  }

  emailToCustomer(id: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/${id}/email`, {});
  }

  void(id: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/${id}/void`, {});
  }

  markPaid(id: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/${id}/mark-paid`, {});
  }
}
