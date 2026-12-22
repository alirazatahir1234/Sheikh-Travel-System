import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { fromZonedDateTimeLocal } from '../../../core/utils/zoned-time.util';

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

/** One channel over the window; a notification counts once however often it was retried. */
export interface NotificationChannelSummary {
  channel: string;
  sent: number;
  failed: number;
  notSent: number;
  waiting: number;
  /** Percent of finished attempts that went out; null when nothing finished. */
  successRate: number | null;
}

/** A cause (DeliveryFailureReasons in C#) and how many notifications it explains. */
export interface NotificationReasonSummary {
  code: string;
  label: string;
  failed: number;
  notSent: number;
}

export interface NotificationDeliverySummary {
  channels: NotificationChannelSummary[];
  reasons: NotificationReasonSummary[];
}

/** From and To are picker values ('YYYY-MM-DDTHH:mm') in the company's time zone. */
export interface HistoryFilters {
  fromDate?: string | null;
  toDate?: string | null;
  channel?: string | null;
  status?: string | null;
  reason?: string | null;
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

  summary(f: HistoryFilters): Observable<NotificationDeliverySummary> {
    return this.http.get<NotificationDeliverySummary>(`${this.base}/summary`, {
      params: toParams({ fromDate: f.fromDate, toDate: f.toDate })
    });
  }

  dailyFailureEmail(): Observable<boolean> {
    return this.http.get<boolean>(`${environment.apiUrl}/notifications/daily-failure-email`);
  }

  setDailyFailureEmail(enabled: boolean): Observable<boolean> {
    return this.http.put<boolean>(`${environment.apiUrl}/notifications/daily-failure-email`, { enabled });
  }

  suppressions(f: HistoryFilters): Observable<NotificationSuppressionPage> {
    return this.http.get<NotificationSuppressionPage>(`${this.base}/suppressions`, { params: toParams(f) });
  }
}

export function toParams(f: HistoryFilters): HttpParams {
  let p = new HttpParams();
  // The API stores and compares UTC; the pickers show company time.
  const from = fromZonedDateTimeLocal(f.fromDate);
  const to = fromZonedDateTimeLocal(f.toDate);
  if (from) p = p.set('fromDate', from.toISOString());
  if (to) p = p.set('toDate', to.toISOString());
  if (f.channel) p = p.set('channel', f.channel);
  if (f.status) p = p.set('status', f.status);
  if (f.reason) p = p.set('reason', f.reason);
  if (f.decision) p = p.set('decision', f.decision);
  if (f.search) p = p.set('search', f.search);
  if (f.page) p = p.set('page', String(f.page));
  if (f.pageSize) p = p.set('pageSize', String(f.pageSize));
  return p;
}
