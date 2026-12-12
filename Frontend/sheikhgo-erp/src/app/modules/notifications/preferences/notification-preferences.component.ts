import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import {
  KNOWN_NOTIFICATION_EVENTS,
  NotificationPreference,
  NotificationPreferencesService,
  UpsertNotificationPreference,
} from './notification-preferences.service';

interface GridRow {
  code: string;
  label: string;
  category: string;
  critical: boolean;
  smsEnabled: boolean;
  pushEnabled: boolean;
  webEnabled: boolean;
  quietHoursStartHour: number | null;
  quietHoursEndHour: number | null;
  criticalOverride: boolean;
  isCustomised: boolean;
}

@Component({
  standalone: false,
  selector: 'sg-notification-preferences',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="prefs-page">
      <header class="prefs-head">
        <div>
          <h1>Notification Preferences</h1>
          <p>
            Choose which channels fire for each event. Changes apply to every user in this company.
            Quiet hours silence SMS only (push and web continue). Critical security events
            (SOS, towing, tampering) always fire regardless of the toggles when
            <strong>Critical override</strong> is on.
          </p>
        </div>
        <div class="prefs-head-meta" *ngIf="loading()">Loading…</div>
      </header>

      <div class="prefs-notice" *ngIf="notice() as n">{{ n }}</div>
      <div class="prefs-error" *ngIf="error() as e">{{ e }}</div>

      <ng-container *ngFor="let cat of categoryNames">
        <h2 class="cat-head">{{ cat }}</h2>
        <table class="prefs-grid">
          <thead>
            <tr>
              <th class="event-col">Event</th>
              <th>SMS</th>
              <th>Push</th>
              <th>Web</th>
              <th class="qh-col">Quiet SMS (start → end, 0–23)</th>
              <th>Critical override</th>
              <th class="actions-col"></th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let row of rowsByCategory()[cat]; trackBy: trackByCode"
                [class.customised]="row.isCustomised">
              <td class="event-col">
                <div class="event-name">{{ row.label }}</div>
                <div class="event-code">{{ row.code }} <span *ngIf="row.critical" class="chip chip-critical">Critical</span></div>
              </td>
              <td><input type="checkbox" [checked]="row.smsEnabled"
                         (change)="toggle(row, 'smsEnabled', $any($event.target).checked)" /></td>
              <td><input type="checkbox" [checked]="row.pushEnabled"
                         (change)="toggle(row, 'pushEnabled', $any($event.target).checked)" /></td>
              <td><input type="checkbox" [checked]="row.webEnabled"
                         (change)="toggle(row, 'webEnabled', $any($event.target).checked)" /></td>
              <td class="qh-col">
                <input type="number" min="0" max="23" class="hour" [value]="row.quietHoursStartHour ?? ''"
                       (change)="setQuietStart(row, $any($event.target).value)" />
                →
                <input type="number" min="0" max="23" class="hour" [value]="row.quietHoursEndHour ?? ''"
                       (change)="setQuietEnd(row, $any($event.target).value)" />
              </td>
              <td><input type="checkbox" [checked]="row.criticalOverride"
                         (change)="toggle(row, 'criticalOverride', $any($event.target).checked)" /></td>
              <td class="actions-col">
                <button type="button" class="btn-reset" *ngIf="row.isCustomised"
                        (click)="reset(row)">Reset to default</button>
              </td>
            </tr>
          </tbody>
        </table>
      </ng-container>
    </section>
  `,
  styles: [`
    .prefs-page { padding: 16px 24px; }
    .prefs-head { display: flex; justify-content: space-between; align-items: flex-start; margin-bottom: 8px; }
    .prefs-head h1 { font-size: 20px; font-weight: 600; margin: 0 0 4px; }
    .prefs-head p { color: #64748b; font-size: 13px; max-width: 760px; margin: 0; }
    .prefs-head-meta { font-size: 12px; color: #64748b; }
    .prefs-notice { background: #ecfeff; border: 1px solid #a5f3fc; color: #0f766e; padding: 8px 12px; border-radius: 6px; margin: 8px 0; font-size: 13px; }
    .prefs-error  { background: #fef2f2; border: 1px solid #fecaca; color: #b91c1c; padding: 8px 12px; border-radius: 6px; margin: 8px 0; font-size: 13px; }
    .cat-head { font-size: 13px; text-transform: uppercase; letter-spacing: 0.04em; color: #475569; margin: 20px 0 8px; }
    .prefs-grid { width: 100%; border-collapse: collapse; background: #fff; border: 1px solid #e2e8f0; border-radius: 6px; overflow: hidden; }
    .prefs-grid th, .prefs-grid td { padding: 10px 12px; border-bottom: 1px solid #f1f5f9; font-size: 13px; text-align: center; }
    .prefs-grid th { background: #f8fafc; color: #334155; font-weight: 600; }
    .prefs-grid .event-col { text-align: left; min-width: 240px; }
    .prefs-grid .actions-col { width: 140px; text-align: right; }
    .prefs-grid .qh-col { min-width: 180px; }
    .prefs-grid .event-name { font-weight: 600; color: #0f172a; }
    .prefs-grid .event-code { color: #94a3b8; font-size: 11px; margin-top: 2px; }
    .prefs-grid tr.customised { background: #fefce8; }
    .chip { display: inline-block; font-size: 10px; padding: 1px 6px; border-radius: 999px; margin-left: 4px; vertical-align: middle; }
    .chip-critical { background: #fee2e2; color: #b91c1c; }
    .hour { width: 54px; padding: 4px 6px; border: 1px solid #cbd5e1; border-radius: 4px; text-align: center; font-size: 12px; }
    .btn-reset { background: #fff; border: 1px solid #cbd5e1; color: #334155; border-radius: 4px; padding: 4px 8px; font-size: 11px; cursor: pointer; }
    .btn-reset:hover { background: #f1f5f9; }
  `],
})
export class NotificationPreferencesComponent implements OnInit {
  private readonly api = inject(NotificationPreferencesService);

  readonly loading = signal(false);
  readonly notice = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  readonly rows = signal<GridRow[]>([]);

  readonly categoryNames: string[] = Array.from(
    new Set(KNOWN_NOTIFICATION_EVENTS.map(e => e.category))
  );

  readonly rowsByCategory = computed(() => {
    const out: Record<string, GridRow[]> = {};
    for (const cat of this.categoryNames) out[cat] = [];
    for (const row of this.rows()) {
      (out[row.category] ??= []).push(row);
    }
    return out;
  });

  ngOnInit(): void {
    this.reload();
  }

  trackByCode = (_: number, row: GridRow) => row.code;

  reload(): void {
    this.loading.set(true);
    this.api.list().subscribe({
      next: (customised) => {
        const byCode = new Map(customised.map(p => [p.eventCode.toLowerCase(), p]));
        const rows: GridRow[] = KNOWN_NOTIFICATION_EVENTS.map(ev => {
          const p = byCode.get(ev.code.toLowerCase());
          return p
            ? this.fromServer(ev, p)
            : this.defaultRow(ev);
        });
        this.rows.set(rows);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Could not load notification preferences.');
        this.loading.set(false);
      },
    });
  }

  toggle(row: GridRow, field: 'smsEnabled' | 'pushEnabled' | 'webEnabled' | 'criticalOverride', next: boolean): void {
    this.save(row, { ...this.toUpsert(row), [field]: next });
  }

  setQuietStart(row: GridRow, raw: string): void {
    const start = this.parseHour(raw);
    this.save(row, { ...this.toUpsert(row), quietHoursStartHour: start });
  }

  setQuietEnd(row: GridRow, raw: string): void {
    const end = this.parseHour(raw);
    this.save(row, { ...this.toUpsert(row), quietHoursEndHour: end });
  }

  reset(row: GridRow): void {
    this.api.reset(row.code).subscribe({
      next: () => {
        this.notice.set(`${row.label}: reverted to default.`);
        this.reload();
      },
      error: () => this.error.set('Could not reset preference.'),
    });
  }

  private save(row: GridRow, body: UpsertNotificationPreference): void {
    // Repo requires both quiet-hour bounds set or both null — mirror that client-side so
    // the UI doesn't fire a doomed request when the admin half-fills the range.
    if ((body.quietHoursStartHour === null) !== (body.quietHoursEndHour === null)) {
      this.error.set('Quiet hours need both start and end.');
      return;
    }
    this.api.upsert(row.code, body).subscribe({
      next: (saved) => {
        this.notice.set(`${row.label}: saved.`);
        this.rows.update(cur => cur.map(r => r.code === row.code
          ? this.fromServer(this.known(row.code), saved)
          : r));
      },
      error: (err) => this.error.set(err?.error?.error ?? 'Could not save preference.'),
    });
  }

  private toUpsert(row: GridRow): UpsertNotificationPreference {
    return {
      smsEnabled: row.smsEnabled,
      pushEnabled: row.pushEnabled,
      webEnabled: row.webEnabled,
      quietHoursStartHour: row.quietHoursStartHour,
      quietHoursEndHour: row.quietHoursEndHour,
      criticalOverride: row.criticalOverride,
    };
  }

  private fromServer(ev: { code: string; label: string; category: string; critical?: boolean },
                     p: NotificationPreference): GridRow {
    return {
      code: ev.code,
      label: ev.label,
      category: ev.category,
      critical: !!ev.critical,
      smsEnabled: p.smsEnabled,
      pushEnabled: p.pushEnabled,
      webEnabled: p.webEnabled,
      quietHoursStartHour: p.quietHoursStartHour,
      quietHoursEndHour: p.quietHoursEndHour,
      criticalOverride: p.criticalOverride,
      isCustomised: true,
    };
  }

  private defaultRow(ev: { code: string; label: string; category: string; critical?: boolean }): GridRow {
    return {
      code: ev.code,
      label: ev.label,
      category: ev.category,
      critical: !!ev.critical,
      smsEnabled: true,
      pushEnabled: true,
      webEnabled: true,
      quietHoursStartHour: null,
      quietHoursEndHour: null,
      criticalOverride: true,
      isCustomised: false,
    };
  }

  private known(code: string) {
    return KNOWN_NOTIFICATION_EVENTS.find(e => e.code === code) ?? {
      code, label: code, category: 'Platform', critical: false,
    };
  }

  private parseHour(raw: string): number | null {
    if (raw === '' || raw === null || raw === undefined) return null;
    const n = Number(raw);
    if (!Number.isFinite(n)) return null;
    return Math.max(0, Math.min(23, Math.trunc(n)));
  }
}
