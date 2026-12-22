import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { AuthService } from '../../../core/services/auth.service';
import { toZonedDateTimeLocal } from '../../../core/utils/zoned-time.util';
import {
  HistoryFilters,
  NotificationDeliverySummary,
  NotificationHistoryRow,
  NotificationHistoryService,
  NotificationSuppressionRow,
} from './notification-history.service';

type Tab = 'deliveries' | 'suppressions';

/** Quick windows, in days. */
const PERIODS = [
  { days: 1, label: 'Last 24 hours' },
  { days: 7, label: 'Last 7 days' },
  { days: 30, label: 'Last 30 days' },
] as const;

@Component({
  standalone: false,
  selector: 'sg-notification-history',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="hist-page">
      <header class="hist-head">
        <h1>Notification Delivery History</h1>
        <p>
          Every SMS, Push, Web and WhatsApp attempt for this company — the Status column shows what the
          gateway returned, not just what we queued, and Reason what the last attempt answered. Switch to <strong>Suppressions</strong> to see which
          events the decision engine blocked (cooldown, preference, correlation).
        </p>
      </header>

      <div class="hist-tabs" role="tablist">
        <button type="button" class="hist-tab" role="tab"
                [class.active]="tab() === 'deliveries'" (click)="select('deliveries')">Deliveries</button>
        <button type="button" class="hist-tab" role="tab"
                [class.active]="tab() === 'suppressions'" (click)="select('suppressions')">Suppressions</button>
      </div>

      <ng-container *ngIf="tab() === 'deliveries'">
        <div class="hist-bar">
          <div class="hist-periods" role="group" aria-label="Period">
            <button type="button" class="hist-period" *ngFor="let p of periods"
                    [attr.aria-pressed]="periodDays() === p.days" (click)="setPeriod(p.days)">{{ p.label }}</button>
          </div>
          <label class="hist-email" *ngIf="dailyEmail() !== null">
            <input type="checkbox" [checked]="dailyEmail()" [disabled]="!canManage || savingEmail()"
                   (change)="setDailyEmail($any($event.target))" />
            <span>Daily failure email to company admins
              <small>{{ canManage ? 'Sent at 8 AM when something failed the day before.' : 'Only someone who manages notifications can change this.' }}</small>
            </span>
          </label>
        </div>
        <div class="hist-error" *ngIf="emailError() as e" role="alert">{{ e }}</div>

        <ng-container *ngIf="summary() as s">
          <div class="hist-cards" *ngIf="s.channels.length">
            <button type="button" class="hist-card" *ngFor="let c of s.channels"
                    [attr.aria-pressed]="filters().channel === c.channel" (click)="toggleChannel(c.channel)">
              <span class="hist-card__name">{{ channelLabel(c.channel) }}</span>
              <span class="hist-card__rate" [class.low]="c.successRate !== null && c.successRate < 90">
                {{ c.successRate === null ? '—' : c.successRate + '%' }} <small>went out</small>
              </span>
              <span class="hist-card__counts">
                {{ c.sent }} sent · <b [class.bad]="c.failed">{{ c.failed }} failed</b> · {{ c.notSent }} not sent
                <ng-container *ngIf="c.waiting"> · {{ c.waiting }} waiting</ng-container>
              </span>
            </button>
          </div>
          <div class="hist-reasons" *ngIf="s.reasons.length">
            <h2>Why notifications did not arrive</h2>
            <button type="button" class="hist-reason" *ngFor="let r of s.reasons"
                    [attr.aria-pressed]="filters().reason === r.code" (click)="toggleReason(r.code)">
              <span>{{ r.label }}</span>
              <span class="hist-reason__n"><b [class.bad]="r.failed">{{ r.failed }} failed</b> · {{ r.notSent }} not sent</span>
            </button>
          </div>
        </ng-container>
        <div class="hist-error" *ngIf="summaryError()" role="alert">Could not load the delivery summary.</div>
      </ng-container>

      <form class="hist-filters" (submit)="$event.preventDefault(); reload()">
        <label>From
          <input type="datetime-local" [value]="filters().fromDate ?? ''"
                 (change)="setFilter('fromDate', $any($event.target).value || null)" />
        </label>
        <label>To
          <input type="datetime-local" [value]="filters().toDate ?? ''"
                 (change)="setFilter('toDate', $any($event.target).value || null)" />
        </label>

        <ng-container *ngIf="tab() === 'deliveries'">
          <label>Channel
            <select [value]="filters().channel ?? ''" aria-label="Channel"
                    (change)="setFilter('channel', $any($event.target).value || null)">
              <option value="">Any</option>
              <option value="InApp">InApp</option>
              <option value="Browser">Browser</option>
              <option value="Push">Push</option>
              <option value="Sms">SMS</option>
              <option value="Email">Email</option>
              <option value="WhatsApp">WhatsApp</option>
            </select>
          </label>
          <label>Status
            <select [value]="filters().status ?? ''"
                    (change)="setFilter('status', $any($event.target).value || null)">
              <option value="">Any</option>
              <option value="Pending">Pending</option>
              <option value="Processing">Processing</option>
              <option value="Sent">Sent</option>
              <option value="Delivered">Delivered</option>
              <option value="Failed">Failed</option>
              <option value="RetryScheduled">Waiting to retry</option>
              <option value="Skipped">Skipped</option>
              <option value="Unconfigured">Not set up</option>
              <option value="Acknowledged">Acknowledged</option>
            </select>
          </label>
        </ng-container>

        <ng-container *ngIf="tab() === 'suppressions'">
          <label>Decision
            <select [value]="filters().decision ?? ''"
                    (change)="setFilter('decision', $any($event.target).value || null)">
              <option value="">Any</option>
              <option value="Suppress">Suppress</option>
              <option value="Correlate">Correlate</option>
              <option value="Skip">Skip</option>
            </select>
          </label>
        </ng-container>

        <label class="grow">Search
          <input type="search" [value]="filters().search ?? ''"
                 placeholder="event, title, recipient…"
                 (change)="setFilter('search', $any($event.target).value || null)" />
        </label>

        <button type="submit" class="btn-reload" [disabled]="loading()">
          {{ loading() ? 'Loading…' : 'Apply' }}
        </button>
      </form>

      <div class="hist-error" *ngIf="error() as e">{{ e }}</div>

      <!-- Deliveries -->
      <ng-container *ngIf="tab() === 'deliveries'">
        <div class="hist-count">Showing {{ deliveries().length }} of {{ deliveriesTotal() }} deliveries</div>
        <div class="hist-scroll"><table class="hist-table">
          <thead>
            <tr>
              <th>Time</th><th>Pipeline</th><th>Event</th><th>Channel</th><th>Status</th>
              <th>Recipient</th><th>Attempts</th><th>Last attempt</th><th>Next retry</th><th>Reason</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let r of deliveries(); trackBy: trackByRowId"
                [class.failed]="r.status === 'Failed'"
                [class.sent]="r.status === 'Sent' || r.status === 'Delivered'">
              <td>{{ r.createdAt | tenantDate:'yyyy-MM-dd HH:mm:ss' }}</td>
              <td><span class="chip" [class.chip-guardian]="r.pipeline === 'Guardian'">{{ r.pipeline }}</span></td>
              <td>
                <div class="event-title">{{ r.title ?? r.eventType ?? '—' }}</div>
                <div class="event-code" *ngIf="r.eventType && r.title">{{ r.eventType }}</div>
              </td>
              <td>{{ r.channel }}</td>
              <td><span class="status-pill status-{{ r.status.toLowerCase() }}">{{ r.status }}</span></td>
              <td class="muted">{{ r.recipient ?? '—' }}</td>
              <td class="num">{{ r.attemptCount ?? '—' }}</td>
              <td class="muted">{{ (r.lastAttemptAt | tenantDate:'HH:mm:ss') || '—' }}</td>
              <td class="muted">{{ (r.nextRetryAt | tenantDate:'HH:mm:ss') || '—' }}</td>
              <td class="reason">{{ r.failureReason ?? '' }}</td>
            </tr>
            <tr *ngIf="!loading() && deliveries().length === 0">
              <td colspan="10" class="empty">No delivery rows match these filters.</td>
            </tr>
          </tbody>
        </table></div>
      </ng-container>

      <!-- Suppressions -->
      <ng-container *ngIf="tab() === 'suppressions'">
        <div class="hist-count">Showing {{ suppressions().length }} of {{ suppressionsTotal() }} suppressions</div>
        <div class="hist-scroll"><table class="hist-table">
          <thead>
            <tr>
              <th>Time</th><th>Event</th><th>Decision</th><th>Reason</th>
              <th>Priority</th><th>Channels (before suppress)</th><th>Ref</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let r of suppressions(); trackBy: trackByRowId">
              <td>{{ r.createdAt | tenantDate:'yyyy-MM-dd HH:mm:ss' }}</td>
              <td>{{ r.eventType }}</td>
              <td><span class="status-pill status-suppress">{{ r.decision }}</span></td>
              <td class="reason">{{ r.reason ?? '' }}</td>
              <td class="num">{{ r.priority }}</td>
              <td class="muted">{{ r.channelsJson ?? '—' }}</td>
              <td class="muted">{{ r.referenceType }} {{ r.referenceId ? '#' + r.referenceId : '' }}</td>
            </tr>
            <tr *ngIf="!loading() && suppressions().length === 0">
              <td colspan="7" class="empty">No suppression rows match these filters.</td>
            </tr>
          </tbody>
        </table></div>
      </ng-container>

      <nav class="pager">
        <button type="button" [disabled]="page() <= 1" (click)="goto(page() - 1)">‹ Prev</button>
        <span>Page {{ page() }}</span>
        <button type="button" [disabled]="!hasMore()" (click)="goto(page() + 1)">Next ›</button>
      </nav>
    </section>
  `,
  styles: [`
    .hist-page { padding: 16px 24px; }
    .hist-head h1 { font-size: 20px; font-weight: 600; margin: 0 0 4px; }
    .hist-head p { color: #64748b; font-size: 13px; max-width: 760px; margin: 0 0 14px; }
    .hist-tabs { display: flex; gap: 2px; border-bottom: 1px solid #e2e8f0; margin-bottom: 14px; }
    .hist-tab { background: #fff; border: 1px solid #e2e8f0; border-bottom: 0; color: #475569; padding: 8px 16px; font-size: 13px; font-weight: 600; cursor: pointer; border-radius: 6px 6px 0 0; }
    .hist-tab.active { color: #0f172a; border-color: #cbd5e1; border-bottom: 1px solid #fff; margin-bottom: -1px; background: #fff; }
    .hist-bar { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; justify-content: space-between; margin-bottom: 12px; }
    .hist-periods { display: flex; flex-wrap: wrap; gap: 6px; }
    .hist-period { background: #fff; border: 1px solid #cbd5e1; color: #334155; min-height: 36px; padding: 0 12px; border-radius: 8px; font-size: 13px; font-weight: 600; cursor: pointer; }
    .hist-period[aria-pressed='true'] { background: #0f766e; border-color: #0f766e; color: #fff; }
    .hist-email { display: flex; gap: 8px; align-items: flex-start; font-size: 13px; font-weight: 600; color: #0f172a; }
    .hist-email input { width: 18px; height: 18px; accent-color: #0f766e; }
    .hist-email small { display: block; font-weight: 400; font-size: 12px; color: #475569; }
    .hist-cards { display: grid; grid-template-columns: repeat(auto-fill, minmax(210px, 1fr)); gap: 10px; margin-bottom: 14px; }
    .hist-card { display: flex; flex-direction: column; gap: 4px; text-align: left; background: #fff; border: 1px solid #e2e8f0; border-radius: 10px; padding: 12px; cursor: pointer; color: #334155; }
    .hist-card[aria-pressed='true'], .hist-reason[aria-pressed='true'] { border-color: #0f766e; background: #f0fdfa; }
    .hist-card__name { font-size: 13px; font-weight: 600; }
    .hist-card__rate { font-size: 22px; font-weight: 700; color: #065f46; }
    .hist-card__rate.low { color: #b91c1c; }
    .hist-card__rate small { font-size: 12px; font-weight: 500; color: #475569; }
    .hist-card__counts { font-size: 12px; }
    .bad { color: #b91c1c; }
    .hist-reasons { margin-bottom: 16px; max-width: 760px; }
    .hist-reasons h2 { font-size: 14px; font-weight: 600; margin: 0 0 6px; }
    .hist-reason { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 4px 12px; width: 100%; text-align: left; background: #fff; border: 1px solid #e2e8f0; border-radius: 8px; padding: 9px 12px; margin-bottom: 4px; font-size: 13px; color: #0f172a; cursor: pointer; }
    .hist-reason__n { font-size: 12px; color: #475569; }
    .hist-period:focus-visible, .hist-card:focus-visible, .hist-reason:focus-visible { outline: 2px solid #0f766e; outline-offset: 2px; }
    .hist-scroll { overflow-x: auto; }
    .hist-filters { display: flex; gap: 12px; flex-wrap: wrap; align-items: end; margin-bottom: 10px; }
    .hist-filters label { font-size: 11px; color: #64748b; display: flex; flex-direction: column; gap: 3px; }
    .hist-filters label.grow { flex: 1; min-width: 200px; }
    .hist-filters input, .hist-filters select { padding: 5px 8px; border: 1px solid #cbd5e1; border-radius: 4px; font-size: 13px; color: #0f172a; }
    .btn-reload { background: #0f766e; color: #fff; border: 0; padding: 7px 16px; font-size: 13px; font-weight: 600; border-radius: 4px; cursor: pointer; }
    .btn-reload:disabled { opacity: 0.6; cursor: not-allowed; }
    .hist-error { background: #fef2f2; border: 1px solid #fecaca; color: #b91c1c; padding: 8px 12px; border-radius: 6px; margin: 8px 0; font-size: 13px; }
    .hist-count { color: #64748b; font-size: 12px; margin: 8px 0; }
    .hist-table { width: 100%; border-collapse: collapse; background: #fff; border: 1px solid #e2e8f0; border-radius: 6px; overflow: hidden; }
    .hist-table th, .hist-table td { padding: 8px 10px; border-bottom: 1px solid #f1f5f9; font-size: 12px; text-align: left; vertical-align: top; }
    .hist-table th { background: #f8fafc; color: #334155; font-weight: 600; }
    .hist-table td.num { text-align: right; }
    .hist-table td.muted { color: #64748b; }
    .hist-table td.reason { color: #b91c1c; max-width: 320px; word-break: break-word; }
    .hist-table tr.failed { background: #fef2f2; }
    .hist-table tr.sent { background: #f0fdf4; }
    .hist-table .empty { text-align: center; color: #94a3b8; padding: 20px; }
    .event-title { font-weight: 600; color: #0f172a; }
    .event-code { color: #94a3b8; font-size: 10px; margin-top: 2px; }
    .chip { display: inline-block; font-size: 10px; padding: 2px 6px; border-radius: 999px; background: #e0f2fe; color: #0369a1; font-weight: 600; }
    .chip-guardian { background: #fef3c7; color: #92400e; }
    .status-pill { display: inline-block; font-size: 11px; font-weight: 600; padding: 2px 8px; border-radius: 999px; background: #e2e8f0; color: #334155; }
    .status-pill.status-sent, .status-pill.status-delivered { background: #d1fae5; color: #065f46; }
    .status-pill.status-failed { background: #fee2e2; color: #991b1b; }
    .status-pill.status-pending, .status-pill.status-processing, .status-pill.status-retryscheduled { background: #fef3c7; color: #92400e; }
    .status-pill.status-acknowledged { background: #e0e7ff; color: #3730a3; }
    .status-pill.status-suppress, .status-pill.status-correlate, .status-pill.status-skip { background: #f1f5f9; color: #475569; }
    .pager { display: flex; justify-content: center; gap: 12px; margin-top: 12px; align-items: center; font-size: 12px; color: #475569; }
    .pager button { background: #fff; border: 1px solid #cbd5e1; color: #334155; padding: 4px 12px; border-radius: 4px; cursor: pointer; font-size: 12px; }
    .pager button:disabled { opacity: 0.5; cursor: not-allowed; }
  `],
})
export class NotificationHistoryComponent implements OnInit {
  private readonly api = inject(NotificationHistoryService);

  readonly tab = signal<Tab>('deliveries');
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly filters = signal<HistoryFilters>({ page: 1, pageSize: 50, fromDate: daysAgo(7) });

  readonly periods = PERIODS;
  /** The quick window in use; null once From or To was typed. */
  readonly periodDays = signal<number | null>(7);
  readonly summary = signal<NotificationDeliverySummary | null>(null);
  readonly summaryError = signal(false);
  /** null until known (or when it could not be read): the switch is hidden rather than shown wrong. */
  readonly dailyEmail = signal<boolean | null>(null);
  readonly savingEmail = signal(false);
  readonly emailError = signal<string | null>(null);
  readonly canManage = inject(AuthService).hasPermission('Notification.Manage');

  readonly deliveries = signal<NotificationHistoryRow[]>([]);
  readonly deliveriesTotal = signal(0);
  readonly suppressions = signal<NotificationSuppressionRow[]>([]);
  readonly suppressionsTotal = signal(0);

  readonly page = computed(() => this.filters().page ?? 1);
  readonly pageSize = computed(() => this.filters().pageSize ?? 50);
  readonly hasMore = computed(() => {
    const total = this.tab() === 'deliveries' ? this.deliveriesTotal() : this.suppressionsTotal();
    return this.page() * this.pageSize() < total;
  });

  ngOnInit(): void {
    this.reload();
    this.api.dailyFailureEmail().subscribe({ next: on => this.dailyEmail.set(on === true), error: () => undefined });
  }

  setPeriod(days: number): void {
    this.filters.update(f => ({ ...f, fromDate: daysAgo(days), toDate: null, page: 1 }));
    this.periodDays.set(days);
    this.reload();
  }

  toggleChannel(channel: string): void {
    this.setFilter('channel', this.filters().channel === channel ? null : channel);
    this.reload();
  }

  toggleReason(code: string): void {
    this.setFilter('reason', this.filters().reason === code ? null : code);
    this.reload();
  }

  channelLabel(channel: string): string {
    return channel === 'InApp' ? 'In-app' : channel === 'Sms' ? 'SMS' : channel;
  }

  setDailyEmail(box: HTMLInputElement): void {
    const enabled = box.checked;
    this.savingEmail.set(true);
    this.emailError.set(null);
    this.api.setDailyFailureEmail(enabled).subscribe({
      next: () => { this.dailyEmail.set(enabled); this.savingEmail.set(false); },
      error: () => {
        box.checked = !enabled;
        this.emailError.set('The daily email setting could not be saved.');
        this.savingEmail.set(false);
      },
    });
  }

  trackByRowId = (_: number, r: { id: number }) => r.id;

  select(tab: Tab): void {
    this.tab.set(tab);
    this.setFilter('page', 1);
    this.reload();
  }

  setFilter<K extends keyof HistoryFilters>(key: K, value: HistoryFilters[K]): void {
    if (key === 'fromDate' || key === 'toDate') this.periodDays.set(null);
    this.filters.update(cur => ({ ...cur, [key]: value, ...(key !== 'page' ? { page: 1 } : {}) }));
  }

  goto(page: number): void {
    this.setFilter('page', Math.max(1, page));
    this.reload();
  }

  reload(): void {
    this.loading.set(true);
    this.error.set(null);
    const f = this.filters();
    if (this.tab() === 'deliveries') {
      this.loadSummary(f);
      this.api.deliveries(f).subscribe({
        next: (res) => {
          this.deliveries.set(res.items);
          this.deliveriesTotal.set(res.total);
          this.loading.set(false);
        },
        error: () => { this.error.set('Could not load delivery history.'); this.loading.set(false); },
      });
    } else {
      this.api.suppressions(f).subscribe({
        next: (res) => {
          this.suppressions.set(res.items);
          this.suppressionsTotal.set(res.total);
          this.loading.set(false);
        },
        error: () => { this.error.set('Could not load suppression audit.'); this.loading.set(false); },
      });
    }
  }

  private summaryKey = '';

  /** The cards follow From and To only, so paging and other filters do not ask again. */
  private loadSummary(f: HistoryFilters): void {
    const key = `${f.fromDate ?? ''}|${f.toDate ?? ''}`;
    if (key === this.summaryKey) return;
    this.summaryKey = key;
    this.summaryError.set(false);
    this.api.summary(f).subscribe({
      next: s => { if (key === this.summaryKey) this.summary.set(s); },
      error: () => {
        if (key !== this.summaryKey) return;
        this.summaryKey = '';
        this.summary.set(null);
        this.summaryError.set(true);
      },
    });
  }
}

function daysAgo(days: number): string {
  return toZonedDateTimeLocal(new Date(Date.now() - days * 86_400_000));
}
