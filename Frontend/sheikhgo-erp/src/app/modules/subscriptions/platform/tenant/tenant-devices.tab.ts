import { Component, DestroyRef, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../../../core/services/auth.service';
import {
  DeviceLicence, DeviceLicencesPage, SUBSCRIPTION_PERMISSIONS, TenantSubscription
} from '../../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../../core/subscription/subscription-api.service';
import { subscriptionErrorMessage } from '../../../../core/subscription/subscription.util';
import { TenantDatePipe } from '../../../../shared/pipes/tenant-date.pipe';
import { ReasonDialogComponent, ReasonDialogConfig, ReasonDialogResult } from '../../dialogs/reason-dialog.component';
import { SgsDayPipe } from '../../shared/sgs.pipes';

type LicenceAction = 'activate' | 'suspend' | 'deactivate';
type Filter = 'all' | 'Active' | 'Suspended' | 'Deactivated' | 'offline';

const SUSPEND_REASONS = ['Vehicle in workshop', 'Seasonal — not in use', 'Device fault', 'Customer request', 'Other'];
const DAY_MS = 86_400_000;

/**
 * S6 — the unit level: one licence per GPS device, set by staff and independent of the
 * company's status. IMEIs arrive masked from the API.
 */
@Component({
  selector: 'sgs-tenant-devices-tab',
  standalone: true,
  imports: [FormsModule, TenantDatePipe, SgsDayPipe, ReasonDialogComponent],
  templateUrl: './tenant-devices.tab.html'
})
export class TenantDevicesTab {
  private readonly api = inject(SubscriptionApiService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly tenant = input.required<TenantSubscription>();
  readonly refresh = input(0);
  readonly changed = output<string>();

  readonly page = signal<DeviceLicencesPage | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly filter = signal<Filter>('all');
  readonly search = signal('');

  readonly canLicence = this.auth.hasPermission(SUBSCRIPTION_PERMISSIONS.deviceLicence);

  readonly change = signal<{ licence: DeviceLicence; action: LicenceAction } | null>(null);
  readonly changeBusy = signal(false);
  readonly changeError = signal<string | null>(null);

  readonly rows = computed(() => {
    const page = this.page();
    if (!page) return [];
    const term = this.search().trim().toLowerCase();
    const filter = this.filter();
    return page.rows.filter(row => {
      if (filter === 'offline' ? !this.offline(row) : filter !== 'all' && row.status !== filter) return false;
      if (!term) return true;
      return [row.imeiMasked, row.model, row.vehiclePlate].some(v => (v ?? '').toLowerCase().includes(term));
    });
  });

  constructor() {
    effect(() => {
      const tenantId = this.tenant().tenantId;
      this.refresh();
      untracked(() => this.load(tenantId));
    });
  }

  private load(tenantId: number): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.getDevices(tenantId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: page => { this.page.set(page); this.loading.set(false); },
      error: err => { this.loading.set(false); this.error.set(subscriptionErrorMessage(err, 'The device licences could not be loaded.')); }
    });
  }

  /** An active licence whose device has not reported for more than 24 hours. */
  offline(row: DeviceLicence): boolean {
    if (row.status !== 'Active') return false;
    if (!row.lastDataAtUtc) return true;
    const last = Date.parse(row.lastDataAtUtc.endsWith('Z') ? row.lastDataAtUtc : `${row.lastDataAtUtc}Z`);
    return Number.isFinite(last) && Date.now() - last > DAY_MS;
  }

  validTo(row: DeviceLicence): string {
    switch (row.validTo) {
      case 'FollowsSubscription': return 'follows sub.';
      case 'Released': return 'released';
      default: return '—';
    }
  }

  traccar(row: DeviceLicence): { text: string; tone: string } {
    switch (row.traccar) {
      case 'Enabled': return { text: '✓ enabled', tone: 'good' };
      case 'Disabled': return { text: 'disabled', tone: 'warn' };
      case 'Removed': return { text: 'removed', tone: '' };
      default: return { text: 'not linked', tone: '' };
    }
  }

  actionsFor(row: DeviceLicence): { action: LicenceAction; label: string }[] {
    switch (row.status) {
      case 'Active': return [{ action: 'suspend', label: 'Suspend' }, { action: 'deactivate', label: 'Deactivate' }];
      case 'Suspended': return [{ action: 'activate', label: 'Resume' }, { action: 'deactivate', label: 'Deactivate' }];
      default: return [{ action: 'activate', label: 'Activate' }];
    }
  }

  changeConfig(): ReasonDialogConfig {
    const current = this.change();
    const row = current?.licence;
    const t = this.tenant();
    const context = row ? [row.vehiclePlate || 'unassigned', row.model, row.imeiMasked].filter(Boolean).join(' · ') : null;
    switch (current?.action) {
      case 'suspend':
        return {
          title: 'Suspend licence', context, confirmLabel: 'Suspend licence', reasonLabel: 'Note', reasonRequired: false,
          fields: [
            { key: 'reason', label: 'Reason', type: 'select', required: true, value: SUSPEND_REASONS[0],
              options: SUSPEND_REASONS.map(r => ({ value: r, label: r })) },
            { key: 'billing', label: 'Billing', type: 'radio', value: 'stop', options: [
              { value: 'stop', label: 'Stop billing from next period' },
              { value: 'keep', label: 'Keep billing (unit stays reserved)' }] },
            { key: 'resumeOn', label: 'Resume automatically on', type: 'date', min: t.dates.today, help: 'Leave empty to resume by hand.' }
          ],
          consequences: [
            'New positions and alerts from this device are not accepted while GPS intake enforcement is on.',
            'Recorded history stays viewable.',
            `Billable units stay at least ${t.plan.minUnits} (the plan's minimum).`
          ]
        };
      case 'deactivate':
        return {
          title: 'Deactivate licence', context, confirmLabel: 'Deactivate licence', danger: true,
          consequences: ['The unit is released and no longer billed from the next period.', 'Recorded history stays viewable. The device is not deleted.']
        };
      default:
        return {
          title: row?.status === 'Suspended' ? 'Resume licence' : 'Activate licence', context,
          confirmLabel: row?.status === 'Suspended' ? 'Resume licence' : 'Activate licence',
          consequences: ['The device counts as a billable unit again.', 'Refused when the company has no free licensed unit.']
        };
    }
  }

  confirmChange(result: ReasonDialogResult): void {
    const current = this.change();
    if (!current) return;
    const chosen = String(result.values['reason'] ?? '').trim();
    const reason = current.action === 'suspend' ? chosen : result.reason;
    this.changeBusy.set(true);
    this.changeError.set(null);
    this.api.changeLicence(this.tenant().tenantId, current.licence.id, current.action, {
      reason,
      note: current.action === 'suspend' ? result.reason || null : null,
      stopBilling: current.action === 'suspend' ? result.values['billing'] !== 'keep' : true,
      resumeOn: current.action === 'suspend' ? (String(result.values['resumeOn'] ?? '') || null) : null
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.changeBusy.set(false);
        this.change.set(null);
        this.changed.emit('Device licence updated.');
      },
      error: err => { this.changeBusy.set(false); this.changeError.set(subscriptionErrorMessage(err)); }
    });
  }
}
