import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';

export interface NotificationHistoryRow {
  pipeline: 'Erp' | 'Guardian' | string;
  id: number;
  tenantId: number;
  eventType: string | null;
  title: string | null;
  channel: string;
  status: string;
  recipient: string | null;
  attemptCount: number | null;
  providerReference: string | null;
  failureReason: string | null;
  createdAt: string;
  lastAttemptAt: string | null;
  nextRetryAt: string | null;
}

export interface NotificationHistoryPage {
  items: NotificationHistoryRow[];
  page: number;
  pageSize: number;
  total: number;
}

export interface NotificationSuppressionRow {
  id: number;
  tenantId: number | null;
  eventType: string;
  referenceType: string | null;
  referenceId: number | null;
  decision: string;
  reason: string | null;
  priority: number;
  channelsJson: string | null;
  cooldownKey: string | null;
  createdAt: string;
}

export interface NotificationSuppressionPage {
  items: NotificationSuppressionRow[];
  page: number;
  pageSize: number;
  total: number;
}

export interface HistoryFilters {
  fromDate?: string | null;
  toDate?: string | null;
  channel?: string | null;
  status?: string | null;
  decision?: string | null;
  search?: string | null;
  page?: number;
  pageSize?: number;
}

@Injectable({ providedIn: 'root' })
export class NotificationHistoryService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiUrl}/notifications/history`;

  deliveries(f: HistoryFilters): Observable<NotificationHistoryPage> {
    return this.http.get<NotificationHistoryPage>(`${this.base}/deliveries`, { params: toParams(f) });
  }

  suppressions(f: HistoryFilters): Observable<NotificationSuppressionPage> {
    return this.http.get<NotificationSuppressionPage>(`${this.base}/suppressions`, { params: toParams(f) });
  }
}

function toParams(f: HistoryFilters): HttpParams {
  let p = new HttpParams();
  if (f.fromDate) p = p.set('fromDate', f.fromDate);
  if (f.toDate) p = p.set('toDate', f.toDate);
  if (f.channel) p = p.set('channel', f.channel);
  if (f.status) p = p.set('status', f.status);
  if (f.decision) p = p.set('decision', f.decision);
  if (f.search) p = p.set('search', f.search);
  if (f.page) p = p.set('page', String(f.page));
  if (f.pageSize) p = p.set('pageSize', String(f.pageSize));
  return p;
}
