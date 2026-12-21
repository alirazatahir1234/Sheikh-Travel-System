import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { forkJoin } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { GpsTrackingService } from '../../../core/services/gps-tracking.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TrackerAssignment, TrackerDetail } from '../../../core/models/gps-tracking.model';
import { GpsScopeFilterService } from '../gps-scope-filter.service';
import { relayOutputLabel } from '../utils/relay-immobilizer.util';
import { formatMoney } from '../../../core/subscription/subscription.util';
import { DEFAULT_CURRENCY } from '../../../core/models/platform.model';
import {
  assignmentBadgeClass,
  assignmentLabel,
  isTrackerInInventory,
  isTrackerInstalled,
  normalizeInventoryStatus
} from '../utils/tracker-status.util';
import { formatDateInZone } from '../../../core/utils/zoned-time.util';

@Component({
  standalone: false,
  selector: 'app-tracker-details-page',
  templateUrl: './tracker-details-page.component.html',
  styleUrls: ['./tracker-details-page.component.scss']
})
export class TrackerDetailsPageComponent implements OnInit {
  private readonly gps = inject(GpsTrackingService);
  private readonly auth = inject(AuthService);
  private readonly scopeFilter = inject(GpsScopeFilterService);
  private readonly toast = inject(UiToastService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  private get tenantScopeId(): number | null | undefined {
    return this.scopeFilter.tenantScopeId;
  }

  tracker: TrackerDetail | null = null;
  assignments: TrackerAssignment[] = [];
  loading = true;
  removing = false;
  trackerId = 0;
  readonly canManageDevices = this.auth.hasPermission('Gps.DeviceManage');

  ngOnInit(): void {
    this.trackerId = Number(this.route.snapshot.paramMap.get('id'));
    if (!this.trackerId) {
      void this.router.navigate(['/gps-tracking/devices']);
      return;
    }
    this.load();
  }

  get statusLabel(): string {
    if (!this.tracker) return '—';
    return assignmentLabel(this.tracker);
  }

  get statusClass(): string {
    if (!this.tracker) return 'badge-gray';
    return assignmentBadgeClass(this.tracker);
  }

  get isInstalled(): boolean {
    return !!this.tracker && isTrackerInstalled(this.tracker);
  }

  get isMaintenance(): boolean {
    return normalizeInventoryStatus(this.tracker?.currentStatus) === 'Maintenance';
  }

  get annualPlanLabel(): string {
    if (!this.tracker?.trackerAnnualPlanCode) return 'Not assigned';
    const name = this.tracker.trackerAnnualPlanDisplayName ?? this.tracker.trackerAnnualPlanCode;
    const amount = this.tracker.trackerAnnualAmountPkr;
    if (amount != null) {
      return `${name} — ${formatMoney(amount, DEFAULT_CURRENCY)}/year`;
    }
    return name;
  }

  get annualPlanExpiry(): string | null {
    if (!this.tracker?.trackerSubscriptionEndUtc) return null;
    return this.formatDate(this.tracker.trackerSubscriptionEndUtc);
  }

  get immobilizerLabel(): string {
    if (!this.tracker?.supportsEngineCutoff) return 'Not configured';
    return relayOutputLabel(this.tracker.relayOutput ?? 'output1');
  }

  get trackerModelLine(): string {
    if (!this.tracker) return '—';
    const brand = this.tracker.trackerBrandName || this.tracker.vendor || '';
    const model = this.tracker.modelName || this.tracker.model || '';
    return [brand, model].filter(Boolean).join(' ') || '—';
  }

  assignmentStatus(row: TrackerAssignment): string {
    return row.isActive ? 'Active' : 'Completed';
  }

  formatDate(value?: string | null): string {
    if (!value) return '—';
    return formatDateInZone(value, { day: '2-digit', month: 'short', year: 'numeric' });
  }

  back(): void {
    void this.router.navigate(['/gps-tracking/devices']);
  }

  goTransfer(): void {
    if (!this.canManageDevices) {
      this.toast.error('You do not have permission to transfer trackers.');
      return;
    }
    void this.router.navigate(['/gps-tracking/devices', this.trackerId, 'transfer']);
  }

  goEditInventory(): void {
    if (!this.canManageDevices) {
      this.toast.error('You do not have permission to edit trackers.');
      return;
    }
    void this.router.navigate(['/gps-tracking/devices', this.trackerId, 'edit']);
  }

  removeInstallation(): void {
    if (!this.canManageDevices) {
      this.toast.error('You do not have permission to uninstall trackers.');
      return;
    }
    if (!this.tracker || this.removing) return;
    const reason = prompt('Reason for removal (optional):');
    if (reason === null) return;

    if (!confirm(`Remove "${this.tracker.name}" from ${this.tracker.vehicleName ?? 'vehicle'}?`)) return;

    this.removing = true;
    this.gps.uninstallTracker(
      this.trackerId,
      { reason: reason || undefined },
      this.tenantScopeId
    ).pipe(
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: () => {
        this.toast.success('Installation removed — tracker is available');
        void this.router.navigate(['/gps-tracking/devices', this.trackerId, 'install']);
      },
      error: err => {
        this.toast.error(err?.error?.message ?? 'Remove failed');
        this.removing = false;
      }
    });
  }

  private load(): void {
    this.loading = true;
    forkJoin({
      tracker: this.gps.getTracker(this.trackerId, this.tenantScopeId),
      assignments: this.gps.getTrackerAssignments(this.trackerId, this.tenantScopeId)
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: ({ tracker, assignments }) => {
        if (isTrackerInInventory(tracker) && normalizeInventoryStatus(tracker.currentStatus) !== 'Maintenance') {
          void this.router.navigate(['/gps-tracking/devices', this.trackerId, 'install']);
          return;
        }

        this.tracker = tracker;
        this.assignments = assignments;
        this.loading = false;
      },
      error: () => {
        this.toast.error('Tracker not found');
        void this.router.navigate(['/gps-tracking/devices']);
      }
    });
  }
}
