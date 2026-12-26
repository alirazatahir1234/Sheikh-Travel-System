import { Component, OnDestroy, OnInit } from '@angular/core';
import { Subscription } from 'rxjs';
import { skip } from 'rxjs/operators';
import { GpsTrackingService } from '../../../core/services/gps-tracking.service';
import { TripService } from '../../../core/services/trip.service';
import { ClientTrackingLink, ClientTrackingLinkCreated } from '../../../core/models/gps-tracking.model';
import { TripListItem } from '../../../core/models/trip.model';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { publicTrackingUrl } from '../../../core/utils/public-tracking-url.util';
import { environment } from '../../../../environments/environment';
import { UiSelectOption } from '../../../shared/components/ui/types/ui.types';
import { GpsScopeFilterService } from '../gps-scope-filter.service';

type LinkStatusFilter = 'all' | 'active' | 'expired' | 'revoked';

@Component({
  standalone: false,
  selector: 'app-client-tracking-links-page',
  templateUrl: './client-tracking-links-page.component.html',
  styleUrls: ['./client-tracking-links-page.component.scss']
})
export class ClientTrackingLinksPageComponent implements OnInit, OnDestroy {
  loading = false;
  creating = false;
  revokingId: number | null = null;
  openingId: number | null = null;
  tripsLoading = false;
  loadError: string | null = null;
  rows: ClientTrackingLink[] = [];

  /** Company-scoped trips for the searchable combobox (value = trip id string). */
  tripOptions: TripListItem[] = [];
  tripSelectOptions: UiSelectOption[] = [];
  /** ui-select value — must match an option; never free-typed trip ids. */
  selectedTripKey = '';
  hoursValid = 48;
  created: ClientTrackingLinkCreated | null = null;
  createError: string | null = null;
  copyMessage: string | null = null;

  searchQuery = '';
  statusFilter: LinkStatusFilter = 'all';
  pageSize = 25;
  pageIndex = 0;

  /** Session cache of revealed / created absolute URLs (never invent tokens). */
  private readonly knownUrls = new Map<number, string>();
  private scopeSub: Subscription | null = null;
  private loadSub: Subscription | null = null;
  private openSub: Subscription | null = null;
  private tripSub: Subscription | null = null;
  private copyTimer: ReturnType<typeof setTimeout> | null = null;

  constructor(
    private gps: GpsTrackingService,
    private tripsApi: TripService,
    private scopeFilter: GpsScopeFilterService
  ) {}

  ngOnInit(): void {
    this.load();
    this.loadTripOptions();
    this.scopeSub = this.scopeFilter.scope$.pipe(skip(1)).subscribe(() => {
      this.clearTripSelection();
      this.load();
      this.loadTripOptions();
    });
  }

  ngOnDestroy(): void {
    this.scopeSub?.unsubscribe();
    this.loadSub?.unsubscribe();
    this.openSub?.unsubscribe();
    this.tripSub?.unsubscribe();
    if (this.copyTimer) clearTimeout(this.copyTimer);
  }

  get needsCompanySelection(): boolean {
    return !this.scopeFilter.isFleetScopeReady;
  }

  /** Super Admin company override; undefined for tenant JWT scope. */
  get tenantScopeId(): number | null | undefined {
    return this.scopeFilter.tenantScopeId;
  }

  get selectedTripId(): number | null {
    if (!this.selectedTripKey) return null;
    const id = Number(this.selectedTripKey);
    return Number.isFinite(id) && id > 0 ? id : null;
  }

  get selectedTrip(): TripListItem | null {
    const id = this.selectedTripId;
    if (id == null) return null;
    return this.tripOptions.find(t => t.id === id) ?? null;
  }

  get tripSelectPlaceholder(): string {
    if (this.needsCompanySelection) return 'Select a company first';
    if (this.tripsLoading) return 'Loading trips…';
    if (!this.tripSelectOptions.length) return 'No trips for this company';
    return 'Select a trip';
  }

  get selectedClientName(): string {
    return this.selectedTrip?.customerName?.trim() || '—';
  }

  get selectedVehicleLabel(): string {
    const t = this.selectedTrip;
    if (!t) return '—';
    const plate = t.vehicleName?.trim();
    return plate || (t.vehicleId != null ? `Vehicle #${t.vehicleId}` : '—');
  }

  get kpiActive(): number {
    return this.rows.filter(r => this.linkStatus(r) === 'active').length;
  }

  get kpiViews(): number {
    return this.rows.reduce((sum, r) => sum + (r.viewCount ?? 0), 0);
  }

  get kpiExpired(): number {
    return this.rows.filter(r => this.linkStatus(r) === 'expired').length;
  }

  get kpiRevoked(): number {
    return this.rows.filter(r => this.linkStatus(r) === 'revoked').length;
  }

  get filteredRows(): ClientTrackingLink[] {
    const q = this.searchQuery.trim().toLowerCase();
    return this.rows.filter(r => {
      if (this.statusFilter !== 'all' && this.linkStatus(r) !== this.statusFilter) return false;
      if (!q) return true;
      const trip = (r.tripNumber ?? `trip #${r.tripId}`).toLowerCase();
      const client = (r.customerName ?? '').toLowerCase();
      const vehicle = this.vehicleLabel(r).toLowerCase();
      const url = (this.displayUrl(r) ?? '').toLowerCase();
      return (
        trip.includes(q) ||
        client.includes(q) ||
        vehicle.includes(q) ||
        url.includes(q) ||
        String(r.tripId).includes(q) ||
        String(r.id).includes(q)
      );
    });
  }

  get totalFiltered(): number {
    return this.filteredRows.length;
  }

  get totalPages(): number {
    return Math.max(1, Math.ceil(this.totalFiltered / this.pageSize));
  }

  get pagedRows(): ClientTrackingLink[] {
    const start = this.pageIndex * this.pageSize;
    return this.filteredRows.slice(start, start + this.pageSize);
  }

  get pageStart(): number {
    if (!this.totalFiltered) return 0;
    return this.pageIndex * this.pageSize + 1;
  }

  get pageEnd(): number {
    return Math.min(this.totalFiltered, (this.pageIndex + 1) * this.pageSize);
  }

  onTripSelected(value: string | string[] | null): void {
    const key = Array.isArray(value) ? value[0] ?? '' : value ?? '';
    // Only accept ids present in the company-scoped option list (no free-typed ids).
    if (key && !this.tripSelectOptions.some(o => o.value === key)) {
      this.selectedTripKey = '';
      return;
    }
    this.selectedTripKey = key;
    this.createError = null;
  }

  loadTripOptions(): void {
    if (this.needsCompanySelection) {
      this.tripOptions = [];
      this.tripSelectOptions = [];
      this.tripsLoading = false;
      this.clearTripSelection();
      return;
    }

    this.tripSub?.unsubscribe();
    this.tripsLoading = true;
    const scope = this.tenantScopeId;
    this.tripSub = this.tripsApi.getAll(1, 100, undefined, scope).subscribe({
      next: page => {
        this.tripOptions = page?.items ?? [];
        this.tripSelectOptions = this.tripOptions.map(t => ({
          value: String(t.id),
          label: this.tripOptionLabel(t)
        }));
        this.tripsLoading = false;
        // Drop selection if it is no longer in this company list
        if (
          this.selectedTripKey &&
          !this.tripSelectOptions.some(o => o.value === this.selectedTripKey)
        ) {
          this.clearTripSelection();
        }
      },
      error: () => {
        this.tripOptions = [];
        this.tripSelectOptions = [];
        this.tripsLoading = false;
        this.clearTripSelection();
      }
    });
  }

  tripOptionLabel(t: TripListItem): string {
    const num = t.tripNumber?.trim() || `Trip #${t.id}`;
    const idBit = t.tripNumber?.trim() ? `#${t.id}` : null;
    const dest = t.destinationAddress?.trim() || t.routeName?.trim();
    const vehicle = t.vehicleName?.trim();
    const bits = [num];
    if (idBit) bits.push(idBit);
    if (dest) bits.push(dest);
    if (vehicle) bits.push(vehicle);
    return bits.join(' · ');
  }

  load(): void {
    if (this.needsCompanySelection) {
      this.rows = [];
      this.loading = false;
      this.loadError = null;
      return;
    }

    this.loadSub?.unsubscribe();
    this.loading = true;
    this.loadError = null;
    this.loadSub = this.gps.listClientTrackingLinks(100, undefined, false, this.tenantScopeId).subscribe({
      next: rows => {
        this.rows = rows ?? [];
        for (const r of this.rows) {
          if (this.isOpenablePublicPath(r.publicPath)) {
            this.knownUrls.set(r.id, this.absoluteUrl(r.publicPath!));
          }
        }
        this.loading = false;
        this.clampPage();
      },
      error: err => {
        this.loadError = apiErrorMessage(err);
        this.loading = false;
      }
    });
  }

  onSearchChange(): void {
    this.pageIndex = 0;
  }

  onStatusFilterChange(): void {
    this.pageIndex = 0;
  }

  onPageSizeChange(): void {
    this.pageIndex = 0;
  }

  prevPage(): void {
    if (this.pageIndex > 0) this.pageIndex--;
  }

  nextPage(): void {
    if (this.pageIndex < this.totalPages - 1) this.pageIndex++;
  }

  createLink(): void {
    if (this.creating) return;
    if (this.needsCompanySelection) {
      this.createError = 'Select a company first.';
      return;
    }
    const tripId = this.selectedTripId;
    if (
      tripId == null ||
      tripId < 1 ||
      !this.tripSelectOptions.some(o => o.value === String(tripId))
    ) {
      this.createError = 'Select a trip from the list.';
      return;
    }
    const hours = Math.round(Number(this.hoursValid));
    if (!Number.isFinite(hours) || hours < 1 || hours > 168) {
      this.createError = 'Valid duration must be between 1 and 168 hours.';
      return;
    }

    this.createError = null;
    this.created = null;
    this.creating = true;
    this.gps.createClientTrackingLink(tripId, hours, this.tenantScopeId).subscribe({
      next: res => {
        this.created = res;
        this.creating = false;
        if (res?.linkId != null && res.publicUrl) {
          this.knownUrls.set(res.linkId, this.absoluteUrl(res.publicUrl));
        }
        this.load();
      },
      error: err => {
        this.createError = apiErrorMessage(err);
        this.creating = false;
      }
    });
  }

  revoke(row: ClientTrackingLink): void {
    if (!row.isActive || this.revokingId != null) return;
    if (!confirm(`Revoke tracking link for ${this.tripLabel(row)}? Customers will lose access immediately.`)) {
      return;
    }
    this.revokingId = row.id;
    this.gps.revokeClientTrackingLink(row.id, this.tenantScopeId).subscribe({
      next: () => {
        this.revokingId = null;
        this.knownUrls.delete(row.id);
        if (this.created?.linkId === row.id) this.created = null;
        const idx = this.rows.findIndex(r => r.id === row.id);
        if (idx >= 0) {
          this.rows[idx] = {
            ...this.rows[idx],
            isActive: false,
            revokedAt: new Date().toISOString(),
            canOpen: false,
            publicPath: null
          };
          this.rows = [...this.rows];
        }
        this.load();
      },
      error: err => {
        this.revokingId = null;
        this.loadError = apiErrorMessage(err);
      }
    });
  }

  linkStatus(row: ClientTrackingLink): 'active' | 'expired' | 'revoked' {
    if (row.revokedAt) return 'revoked';
    if (row.isActive) return 'active';
    return 'expired';
  }

  tripLabel(row: ClientTrackingLink): string {
    return row.tripNumber?.trim() || `Trip #${row.tripId}`;
  }

  clientLabel(row: ClientTrackingLink): string {
    return row.customerName?.trim() || '—';
  }

  vehicleLabel(row: ClientTrackingLink): string {
    const plate = row.plateNumber?.trim();
    const desc = row.vehicleDescription?.trim();
    if (plate && desc) return `${desc} (${plate})`;
    if (plate) return plate;
    if (desc) return desc;
    if (row.vehicleId != null) return `Vehicle #${row.vehicleId}`;
    return '—';
  }

  displayUrl(row: ClientTrackingLink): string | null {
    const known = this.knownUrls.get(row.id);
    if (known) return known;
    if (this.created?.linkId === row.id && this.created.publicUrl) {
      return this.absoluteUrl(this.created.publicUrl);
    }
    const path = row.publicPath?.trim();
    if (path && this.isOpenablePublicPath(path)) {
      return this.absoluteUrl(path);
    }
    return null;
  }

  isOpenablePublicPath(path: string | null | undefined): boolean {
    if (!path) return false;
    const p = path.trim();
    if (!p || p.includes('{token}')) return false;
    return /^\/t\/[^/\s?#]+$/i.test(p) || /^https?:\/\/.+/i.test(p);
  }

  createdAbsoluteUrl(): string | null {
    if (!this.created?.publicUrl) return null;
    return this.absoluteUrl(this.created.publicUrl);
  }

  copyUrl(url: string | null | undefined): void {
    if (!url || typeof navigator === 'undefined') {
      this.flashCopy('No shareable URL available for this link.');
      return;
    }
    void navigator.clipboard?.writeText(url).then(
      () => this.flashCopy('Link copied to clipboard.'),
      () => this.flashCopy('Could not copy link.')
    );
  }

  copyRow(row: ClientTrackingLink): void {
    const url = this.displayUrl(row);
    if (url) {
      this.copyUrl(url);
      return;
    }
    this.openingId = row.id;
    this.openSub?.unsubscribe();
    this.openSub = this.gps.revealClientTrackingLinkUrl(row.id, this.tenantScopeId).subscribe({
      next: res => {
        this.openingId = null;
        const path = res?.publicUrl?.trim();
        if (!path || !this.isOpenablePublicPath(path)) {
          this.flashCopy('Cannot copy — generate a new tracking link for this trip.');
          return;
        }
        const absolute = this.absoluteUrl(path);
        this.knownUrls.set(row.id, absolute);
        this.copyUrl(absolute);
      },
      error: err => {
        this.openingId = null;
        this.flashCopy(apiErrorMessage(err) || 'Cannot copy — generate a new link for this trip.');
      }
    });
  }

  copyCreated(): void {
    this.copyUrl(this.createdAbsoluteUrl());
  }

  openLink(row: ClientTrackingLink, event?: Event): void {
    event?.preventDefault();
    event?.stopPropagation();
    if (typeof window === 'undefined') return;

    const cached = this.displayUrl(row);
    if (cached) {
      this.navigatePublic(cached);
      return;
    }

    this.openingId = row.id;
    this.openSub?.unsubscribe();
    this.openSub = this.gps.revealClientTrackingLinkUrl(row.id, this.tenantScopeId).subscribe({
      next: res => {
        this.openingId = null;
        const path = res?.publicUrl?.trim();
        if (!path || !this.isOpenablePublicPath(path)) {
          this.flashCopy(
            'Cannot open — generate a new tracking link for the trip (token cannot be recovered after server key rotation).'
          );
          return;
        }
        const absolute = this.absoluteUrl(path);
        this.knownUrls.set(row.id, absolute);
        this.navigatePublic(absolute);
      },
      error: err => {
        this.openingId = null;
        this.flashCopy(
          apiErrorMessage(err) ||
            'Cannot open — generate a new tracking link for the trip, then Open.'
        );
      }
    });
  }

  expiresRelative(row: ClientTrackingLink): string {
    const end = new Date(row.expiresAt).getTime();
    if (!Number.isFinite(end)) return '';
    const diffMs = end - Date.now();
    if (diffMs <= 0) return 'expired';
    const hours = Math.round(diffMs / 3_600_000);
    if (hours < 1) return 'in under an hour';
    if (hours < 48) return `in ${hours} hour${hours === 1 ? '' : 's'}`;
    const days = Math.round(hours / 24);
    return `in ${days} day${days === 1 ? '' : 's'}`;
  }

  exportCsv(): void {
    const rows = this.filteredRows;
    if (!rows.length) return;
    const header = [
      'Id',
      'TripId',
      'TripNumber',
      'Client',
      'Vehicle',
      'Status',
      'Views',
      'CreatedAt',
      'ExpiresAt',
      'RevokedAt',
      'PublicUrl'
    ];
    const lines = [
      header.join(','),
      ...rows.map(r =>
        [
          r.id,
          r.tripId,
          csvEscape(r.tripNumber ?? ''),
          csvEscape(r.customerName ?? ''),
          csvEscape(this.vehicleLabel(r)),
          this.linkStatus(r),
          r.viewCount ?? 0,
          csvEscape(r.createdAt),
          csvEscape(r.expiresAt),
          csvEscape(r.revokedAt ?? ''),
          csvEscape(this.displayUrl(r) ?? '')
        ].join(',')
      )
    ];
    const blob = new Blob([lines.join('\n')], { type: 'text/csv;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `client-tracking-links-${new Date().toISOString().slice(0, 10)}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }

  trackById(_: number, row: ClientTrackingLink): number {
    return row.id;
  }

  private navigatePublic(url: string): void {
    const opened = window.open(url, '_blank', 'noopener,noreferrer');
    if (!opened) {
      window.location.assign(url);
    }
  }

  private absoluteUrl(publicPath: string): string {
    if (typeof window === 'undefined') return publicPath;
    return publicTrackingUrl(publicPath, environment.apiUrl, window.location.origin);
  }

  private flashCopy(msg: string): void {
    this.copyMessage = msg;
    if (this.copyTimer) clearTimeout(this.copyTimer);
    this.copyTimer = setTimeout(() => {
      this.copyMessage = null;
      this.copyTimer = null;
    }, 4200);
  }

  private clearTripSelection(): void {
    this.selectedTripKey = '';
  }

  private clampPage(): void {
    if (this.pageIndex >= this.totalPages) {
      this.pageIndex = Math.max(0, this.totalPages - 1);
    }
  }
}

/**
 * One CSV cell. A value that starts with = + - @ (or a tab / carriage return) is run as a
 * formula when the file is opened in Excel or Sheets, and the client name comes from customer
 * data, so such a value gets a leading apostrophe: the spreadsheet then reads it as text.
 * Exported for the spec.
 */
export function csvEscape(value: string | null | undefined): string {
  let s = value ?? '';
  if (/^[=+\-@\t\r]/.test(s)) s = `'${s}`;
  if (/[",\n\r]/.test(s)) return `"${s.replace(/"/g, '""')}"`;
  return s;
}
