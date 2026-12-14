import { Injectable, OnDestroy, Optional } from '@angular/core';
import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { BehaviorSubject, Observable, interval, switchMap, tap, catchError, of, Subscription, Subject, map, throwError } from 'rxjs';
import * as signalR from '@microsoft/signalr';
import { environment } from '../../../environments/environment';
import { signalRLogging } from '../utils/signalr-logging';
import { TenantContextService } from './tenant-context.service';
import { PagedResult } from '../models/common.model';
import type {
  Notification as AppNotification,
  NotificationDeliveryLog,
  NotificationFilter,
  NotificationPreferences,
  NotificationRetentionEstimate,
  NotificationRetentionPolicy,
  NotificationStats,
  NotificationTemplate,
  SmsAlertStatus,
  SmsTestResult
} from '../models/notification.model';
import { AuthService } from './auth.service';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';

@Injectable({ providedIn: 'root' })
export class NotificationService implements OnDestroy {
  private readonly base = `${environment.apiUrl}/notifications`;

  private unreadCount$ = new BehaviorSubject<number>(0);
  private notifications$ = new BehaviorSubject<AppNotification[]>([]);
  private readonly realtime$ = new Subject<AppNotification>();
  private readonly smartAlertEvents$ = new Subject<{
    kind?: string;
    ruleType?: string;
    message?: string;
    severity?: string;
    id?: number;
  }>();

  private pollSub: Subscription | null = null;
  private hub?: signalR.HubConnection;
  /** title|message → time shown. One alert reaches us once per channel (InApp, Browser, Push). */
  private readonly recentPopups = new Map<string, number>();
  private static readonly POPUP_DEDUP_MS = 10_000;
  private static readonly SIBLING_DEDUP_MS = 60_000;

  readonly unreadCount = this.unreadCount$.asObservable();
  readonly notifications = this.notifications$.asObservable();
  readonly realtimeNotifications = this.realtime$.asObservable();
  /** Deterministic Smart Ops alerts pushed via the same NotificationHub. */
  readonly smartAlertEvents = this.smartAlertEvents$.asObservable();
  private readonly entitlementsChanged$ = new Subject<void>();
  /** The company's subscription entitlement changed on the server (status, plan, override). */
  readonly entitlementsChanged = this.entitlementsChanged$.asObservable();

  constructor(
    private http: HttpClient,
    private auth: AuthService,
    private toast: UiToastService,
    @Optional() tenantContext?: TenantContextService
  ) {
    // The inbox and badge are read for the selected company: reload them on a switch
    // instead of showing the previous company's notifications until the next poll.
    tenantContext?.companyChanged$.subscribe(() => {
      if (!this.pollSub) return;
      this.notifications$.next([]);
      this.unreadCount$.next(0);
      this.refresh();
      void this.switchHubGroups(tenantContext!);
    });
  }

  private emptyPaged(page = 1, pageSize = 50): PagedResult<AppNotification> {
    return { items: [], totalCount: 0, page, pageSize, totalPages: 0 };
  }

  private onUnauthorized(err: unknown): void {
    if (err instanceof HttpErrorResponse && err.status === 401) {
      this.stopPolling();
      void this.disconnectHub();
      this.notifications$.next([]);
      this.unreadCount$.next(0);
      // Safety net: if a 401 still reaches here after refresh failed, force login redirect.
      if (this.auth.isLoggedIn()) {
        this.auth.logout();
      }
    }
  }

  getAll(filter: NotificationFilter = {}): Observable<PagedResult<AppNotification>> {
    if (!this.auth.isLoggedIn()) {
      return of(this.emptyPaged(filter.page ?? 1, filter.pageSize ?? 20));
    }

    let params = new HttpParams()
      .set('page', filter.page ?? 1)
      .set('pageSize', filter.pageSize ?? 20);

    if (filter.unreadOnly != null) params = params.set('unreadOnly', String(filter.unreadOnly));
    if (filter.isSent != null) params = params.set('isSent', String(filter.isSent));
    if (filter.channel) params = params.set('channel', filter.channel);
    if (filter.priority != null) params = params.set('priority', filter.priority);
    if (filter.search) params = params.set('search', filter.search);
    if (filter.fromDate) params = params.set('fromDate', filter.fromDate);
    if (filter.toDate) params = params.set('toDate', filter.toDate);
    if (filter.module) params = params.set('module', filter.module);
    if (filter.archived) params = params.set('archived', true);
    if (filter.trash) params = params.set('trash', true);
    if (filter.datePreset) params = params.set('datePreset', filter.datePreset);
    if (filter.failedOnly) params = params.set('failedOnly', true);

    const dedupeInbox = !filter.channel && !filter.failedOnly;

    return this.http.get<PagedResult<AppNotification>>(this.base, { params }).pipe(
      map(res => {
        const normalized = (res.items ?? []).map(item => this.normalizeNotification(item));
        if (!dedupeInbox) {
          return { ...res, items: normalized };
        }
        const deduped = this.dedupeChannelSiblings(normalized);
        const removed = normalized.length - deduped.length;
        return {
          ...res,
          items: deduped,
          totalCount: Math.max(deduped.length, (res.totalCount ?? 0) - removed)
        };
      }),
      catchError(err => {
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.onUnauthorized(err);
          return of(this.emptyPaged(filter.page ?? 1, filter.pageSize ?? 20));
        }
        // Let callers (e.g. Notification Center) show an error; polling catches locally.
        return throwError(() => err);
      })
    );
  }

  getUnreadCount(): Observable<number> {
    if (!this.auth.isLoggedIn()) return of(0);
    return this.http.get<number>(`${this.base}/unread-count`).pipe(
      catchError(err => {
        if (err instanceof HttpErrorResponse && err.status === 401) this.onUnauthorized(err);
        return of(0);
      })
    );
  }

  getStats(): Observable<NotificationStats> {
    return this.http.get<NotificationStats>(`${this.base}/stats`).pipe(
      catchError(() => of({
        unread: 0, total: 0, email: 0, sms: 0, push: 0, browser: 0, whatsApp: 0, failed: 0
      }))
    );
  }

  /** Lightweight user list for compose (no UsersView permission required). */
  getRecipients(search?: string): Observable<{ id: number; fullName: string; email: string }[]> {
    let params = new HttpParams();
    if (search) params = params.set('search', search);
    return this.http.get<{ id: number; fullName: string; email: string }[] | { data?: unknown }>(
      `${this.base}/recipients`,
      { params }
    ).pipe(
      // Envelope interceptor usually unwraps; keep a safe fallback.
      map(res => {
        if (Array.isArray(res)) return res;
        const data = (res as { data?: unknown })?.data;
        return Array.isArray(data) ? data as { id: number; fullName: string; email: string }[] : [];
      })
    );
  }

  getPreferences(): Observable<NotificationPreferences> {
    return this.http.get<NotificationPreferences>(`${this.base}/preferences`).pipe(
      catchError(() => of({
        emailEnabled: true,
        smsEnabled: true,
        pushEnabled: true,
        browserEnabled: true,
        whatsAppEnabled: false
      }))
    );
  }

  savePreferences(prefs: NotificationPreferences): Observable<NotificationPreferences> {
    return this.http.put<NotificationPreferences>(`${this.base}/preferences`, prefs);
  }

  /** Can alert SMS reach my own number, and if not, why. Null when it cannot be read (no permission, offline). */
  getSmsAlertStatus(): Observable<SmsAlertStatus | null> {
    return this.http.get<SmsAlertStatus>(`${this.base}/sms/status`).pipe(catchError(() => of(null)));
  }

  /** Sends one test SMS to my own profile number (three an hour). */
  sendTestSms(): Observable<SmsTestResult> {
    return this.http.post<SmsTestResult>(`${this.base}/sms/test`, {});
  }

  getTemplates(channel?: string): Observable<NotificationTemplate[]> {
    let params = new HttpParams();
    if (channel) params = params.set('channel', channel);
    return this.http.get<NotificationTemplate[]>(`${this.base}/templates`, { params }).pipe(
      catchError(() => of([]))
    );
  }

  upsertTemplate(payload: Partial<NotificationTemplate> & {
    templateKey: string;
    templateName: string;
    subject: string;
    body: string;
    channel: string;
  }, id?: number): Observable<number> {
    if (id != null) {
      return this.http.put<number>(`${this.base}/templates/${id}`, payload);
    }
    return this.http.post<number>(`${this.base}/templates`, payload);
  }

  getHistory(id: number): Observable<NotificationDeliveryLog[]> {
    return this.http.get<NotificationDeliveryLog[]>(`${this.base}/${id}/history`).pipe(
      catchError(() => of([]))
    );
  }

  create(payload: Record<string, unknown>): Observable<number> {
    return this.http.post<number>(this.base, payload);
  }

  bulk(payload: Record<string, unknown>): Observable<number> {
    return this.http.post<number>(`${this.base}/bulk`, payload);
  }

  /** Admin compose — Email / Push / SMS / Browser; stored in Notification Center. */
  sendManualMessage(payload: {
    subject: string;
    body: string;
    priority?: number;
    recipientUserIds?: number[];
    emailAddresses?: string[];
    role?: string | null;
    channels?: string[];
    templateKey?: string | null;
    sendNow?: boolean;
  }): Observable<number> {
    return this.http.post<number>(`${this.base}/send-email`, payload).pipe(
      tap(() => this.refresh())
    );
  }

  send(id: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/${id}/send`, {});
  }

  delete(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/${id}`).pipe(
      tap(() => this.refresh())
    );
  }

  archive(ids: number[]): Observable<number> {
    return this.http.post<number>(`${this.base}/archive`, { ids }).pipe(tap(() => this.refresh()));
  }

  restore(ids: number[]): Observable<number> {
    return this.http.post<number>(`${this.base}/restore`, { ids }).pipe(tap(() => this.refresh()));
  }

  bulkDelete(ids: number[]): Observable<number> {
    return this.http.post<number>(`${this.base}/bulk-delete`, { ids }).pipe(tap(() => this.refresh()));
  }

  /** Soft-delete all inbox/archived, or permanently empty trash. scope: inbox | archived | trash */
  deleteAll(scope: 'inbox' | 'archived' | 'trash' = 'inbox'): Observable<number> {
    return this.http.post<number>(`${this.base}/delete-all`, null, {
      params: new HttpParams().set('scope', scope)
    }).pipe(tap(() => this.refresh()));
  }

  getRetention(): Observable<NotificationRetentionPolicy> {
    return this.http.get<NotificationRetentionPolicy>(`${this.base}/retention`);
  }

  saveRetention(policy: NotificationRetentionPolicy): Observable<NotificationRetentionPolicy> {
    return this.http.put<NotificationRetentionPolicy>(`${this.base}/retention`, policy);
  }

  getRetentionEstimate(): Observable<NotificationRetentionEstimate> {
    return this.http.get<NotificationRetentionEstimate>(`${this.base}/retention/estimate`);
  }

  runRetentionCleanup(): Observable<NotificationRetentionEstimate> {
    return this.http.post<NotificationRetentionEstimate>(`${this.base}/retention/run`, {});
  }

  markAsRead(ids?: number[]): Observable<boolean> {
    if (!this.auth.isLoggedIn()) return of(false);
    return this.http.put<boolean>(`${this.base}/read`, ids ?? null).pipe(
      tap(() => this.refresh())
    );
  }

  markAllAsRead(): Observable<boolean> {
    return this.markAsRead();
  }

  refresh(): void {
    if (!this.auth.isLoggedIn()) {
      this.notifications$.next([]);
      this.unreadCount$.next(0);
      return;
    }
    this.getAll({ page: 1, pageSize: 50 }).subscribe({
      next: res => this.notifications$.next(res.items),
      error: () => { /* keep last known list; badge still refreshes */ }
    });
    this.refreshUnreadCount();
  }

  refreshUnreadCount(): void {
    this.getUnreadCount().subscribe(count => this.unreadCount$.next(count));
  }

  reset(): void {
    this.stopPolling();
    void this.disconnectHub();
    this.notifications$.next([]);
    this.unreadCount$.next(0);
  }

  startPolling(intervalMs = 120000): void {
    this.stopPolling();
    if (!this.auth.isLoggedIn()) {
      this.notifications$.next([]);
      this.unreadCount$.next(0);
      return;
    }

    this.refresh();
    void this.connectHub();

    this.pollSub = interval(intervalMs).pipe(
      switchMap(() => {
        if (!this.auth.isLoggedIn()) return of(this.emptyPaged(1, 50));
        return this.getAll({ page: 1, pageSize: 50 }).pipe(
          catchError(() => of(this.emptyPaged(1, 50)))
        );
      })
    ).subscribe(res => {
      this.notifications$.next(res.items);
      this.refreshUnreadCount();
    });
  }

  stopPolling(): void {
    this.pollSub?.unsubscribe();
    this.pollSub = null;
  }

  async requestBrowserPermission(): Promise<NotificationPermission | 'unsupported'> {
    if (!('Notification' in window)) return 'unsupported';
    if (Notification.permission === 'granted') return 'granted';
    if (Notification.permission === 'denied') return 'denied';
    return Notification.requestPermission();
  }

  private async connectHub(): Promise<void> {
    if (this.hub?.state === signalR.HubConnectionState.Connected) return;

    const hubUrl = environment.apiUrl.replace('/api', '/hubs/notifications');
    this.hub = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, { accessTokenFactory: () => this.auth.getToken() ?? '' })
      .configureLogging(signalRLogging())
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .build();

    this.hub.on('EntitlementsChanged', () => this.entitlementsChanged$.next());

    this.hub.on('ReceiveNotification', (payload: AppNotification & { kind?: string; ruleType?: string; severity?: string }) => {
      if (payload?.kind === 'smart_alert') {
        this.smartAlertEvents$.next(payload);
        return;
      }

      if (payload?.kind === 'browser') {
        this.popup(NotificationService.collapseDuplicateTitlePrefix(payload.title), payload.message);
        return;
      }

      if (!payload?.id) {
        this.refresh();
        return;
      }

      const normalized = this.normalizeNotification(payload);
      const current = this.notifications$.value;
      if (!current.some(n => n.id === normalized.id)) {
        const merged = this.dedupeChannelSiblings([normalized, ...current]).slice(0, 50);
        this.notifications$.next(merged);
      }
      this.refreshUnreadCount();
      this.realtime$.next(normalized);
      this.popup(normalized.title, normalized.message);
    });

    try {
      await this.hub.start();
    } catch {
      // REST polling remains the fallback
    }
  }

  private lastHubTenantId: number | null = null;

  private async switchHubGroups(ctx: TenantContextService): Promise<void> {
    const newTenant = ctx.currentTenantId;
    const oldTenant = this.lastHubTenantId;
    this.lastHubTenantId = newTenant;
    if (!this.hub || this.hub.state !== signalR.HubConnectionState.Connected) return;
    if (newTenant == null) return;
    try {
      await this.hub.invoke('SwitchCompanyGroups', newTenant, oldTenant ?? null);
    } catch {
      // hub rejoin is best-effort; polling still works
    }
  }

  private async disconnectHub(): Promise<void> {
    if (!this.hub) return;
    try { await this.hub.stop(); } catch { /* ignore */ }
    this.hub = undefined;
  }

  /**
   * One popup per alert: an in-page toast while the tab is visible, an OS notification when it
   * is in the background. Copies of the same alert arriving on other channels are dropped.
   */
  popup(title?: string, message?: string, now = Date.now()): void {
    const cleanTitle = NotificationService.collapseDuplicateTitlePrefix(title);
    const key = `${cleanTitle}|${message ?? ''}`;
    for (const [k, at] of this.recentPopups) {
      if (now - at > NotificationService.POPUP_DEDUP_MS) this.recentPopups.delete(k);
    }
    if (this.recentPopups.has(key)) return;
    this.recentPopups.set(key, now);

    if (document.visibilityState === 'visible') {
      this.toast.info(message || '', cleanTitle || 'Notification');
    } else {
      void this.showBrowserToast(cleanTitle, message);
    }
  }

  static collapseDuplicateTitlePrefix(title?: string | null): string {
    if (!title) return '';
    const trimmed = title.trim();
    const colon = trimmed.indexOf(':');
    if (colon <= 0 || colon >= trimmed.length - 1) return trimmed;
    const prefix = trimmed.slice(0, colon).trim();
    const rest = trimmed.slice(colon + 1).trimStart();
    if (prefix.length > 0 && rest.toLowerCase().startsWith(prefix.toLowerCase())) {
      const after = rest.slice(prefix.length);
      if (after.length === 0 || !/^[a-z0-9]/i.test(after)) {
        return rest;
      }
    }
    return trimmed;
  }

  private normalizeNotification(item: AppNotification): AppNotification {
    return {
      ...item,
      title: NotificationService.collapseDuplicateTitlePrefix(item.title)
    };
  }

  private static channelRank(channel?: string | null): number {
    switch ((channel ?? 'InApp').trim().toLowerCase()) {
      case 'inapp': return 0;
      case 'browser': return 1;
      case 'push': return 2;
      case 'email': return 3;
      case 'sms': return 4;
      case 'whatsapp': return 5;
      default: return 6;
    }
  }

  /**
   * Collapses multi-channel delivery copies (e.g. Sms, Push, Browser, InApp) of the same alert
   * into a single canonical inbox item when viewing All Channels.
   */
  dedupeChannelSiblings(items: AppNotification[]): AppNotification[] {
    const result: AppNotification[] = [];

    for (const raw of items) {
      const candidate = this.normalizeNotification(raw);
      const candidateTime = Date.parse(candidate.createdAt || '');
      const candidateKey = this.siblingKey(candidate);
      const candidateChannel = (candidate.channel ?? 'InApp').trim().toLowerCase();

      const existingIdx = result.findIndex(existing => {
        if (existing.id === candidate.id) return true;
        const existingChannel = (existing.channel ?? 'InApp').trim().toLowerCase();
        if (existingChannel === candidateChannel) return false;
        if (this.siblingKey(existing) !== candidateKey) return false;
        const existingTime = Date.parse(existing.createdAt || '');
        if (!Number.isFinite(candidateTime) || !Number.isFinite(existingTime)) return false;
        return Math.abs(existingTime - candidateTime) <= NotificationService.SIBLING_DEDUP_MS;
      });

      if (existingIdx === -1) {
        result.push(candidate);
      } else if (
        NotificationService.channelRank(candidate.channel) <
        NotificationService.channelRank(result[existingIdx].channel)
      ) {
        result[existingIdx] = candidate;
      }
    }

    return result;
  }

  private siblingKey(item: AppNotification): string {
    const templateOrTitle = (item.templateKey?.trim() || item.title.trim()).toLowerCase();
    return `${item.type}|${item.referenceId ?? 0}|${templateOrTitle}`;
  }

  private async showBrowserToast(title?: string, body?: string): Promise<void> {
    if (!('Notification' in window) || Notification.permission !== 'granted') return;
    try {
      new Notification(title || 'SheikhGo', {
        body: body || '',
        icon: '/favicon.ico'
      });
    } catch { /* ignore */ }
  }

  ngOnDestroy(): void {
    this.reset();
    this.realtime$.complete();
  }
}
