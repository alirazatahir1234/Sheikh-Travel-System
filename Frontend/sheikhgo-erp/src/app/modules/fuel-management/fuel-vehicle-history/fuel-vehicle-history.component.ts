import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, OnInit, ViewChild, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatPaginator } from '@angular/material/paginator';
import { MatTableDataSource } from '@angular/material/table';
import { ActivatedRoute } from '@angular/router';
import { Subject, catchError, interval, map, of, switchMap } from 'rxjs';
import { FuelReading, VehicleFuelStatus } from '../../../core/models/fuel-management.model';
import { AuthService } from '../../../core/services/auth.service';
import { FuelManagementService } from '../../../core/services/fuel-management.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { TenantTimeService } from '../../../core/services/tenant-time.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { formatRelativeTime } from '../../../core/utils/relative-time.util';
import { toZonedDateInput, zonedParts } from '../../../core/utils/zoned-time.util';
import {
  FUEL_STATUS, FuelChart, FuelRange, FuelRangePreset, buildFuelChart, customRange, fuelBarClass, hasLitres,
  mergeReadings, presetRange
} from './fuel-history.util';

/** Readings per request. The API sends no total, so a full page means there may be more. */
export const HISTORY_PAGE_SIZE = 2000;

type LoadState = 'loading' | 'error' | 'not-found' | 'ready';

interface HistoryRequest {
  range: FuelRange;
  page: number;
}

@Component({
  standalone: false,
  selector: 'app-fuel-vehicle-history',
  templateUrl: './fuel-vehicle-history.component.html',
  styleUrls: ['./fuel-vehicle-history.component.scss']
})
export class FuelVehicleHistoryComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly auth = inject(AuthService);
  private readonly fuel = inject(FuelManagementService);
  private readonly tenantContext = inject(TenantContextService);
  private readonly tenantTime = inject(TenantTimeService);
  private readonly destroyRef = inject(DestroyRef);

  readonly presets: { id: FuelRangePreset; label: string }[] = [
    { id: 'today', label: 'Today' },
    { id: '7d', label: 'Last 7 days' },
    { id: '30d', label: 'Last 30 days' }
  ];
  /** The sensors page needs View to open and Manage to register; without both, its button would lead nowhere useful. */
  readonly canSetUpSensors = ['FuelSensor.View', 'FuelSensor.Manage'].every(p => this.auth.hasPermission(p));
  readonly displayedColumns = ['time', 'litres', 'percent', 'ignition', 'raw'];
  readonly dataSource = new MatTableDataSource<FuelReading>([]);

  vehicleId = 0;
  current: VehicleFuelStatus | null = null;
  currentState: 'loading' | 'error' | 'ready' = 'loading';
  lastReadingAge = '';

  preset: FuelRangePreset | 'custom' = '7d';
  range: FuelRange = presetRange('7d');
  customFrom = '';
  customTo = '';
  today = '';
  customError = '';

  state: LoadState = 'loading';
  errorText = '';
  chart: FuelChart | null = null;
  notCalibrated = false;
  /** Set while older readings of the chosen dates may still be on the server. */
  mayHaveOlder = false;
  loadingOlder = false;
  olderError = '';

  private page = 1;
  private readonly history$ = new Subject<HistoryRequest>();
  private readonly current$ = new Subject<number>();

  @ViewChild(MatPaginator) set paginator(paginator: MatPaginator | undefined) {
    this.dataSource.paginator = paginator ?? null;
  }

  ngOnInit(): void {
    this.history$.pipe(
      switchMap(request => this.fuel.getVehicleFuelHistory(
        this.vehicleId, request.range.from.toISOString(), request.range.to.toISOString(), request.page, HISTORY_PAGE_SIZE
      ).pipe(
        map(rows => ({ request, rows: rows ?? [], error: null as unknown })),
        catchError((error: unknown) => of({ request, rows: [] as FuelReading[], error }))
      )),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(({ request, rows, error }) => this.applyHistory(request, rows, error));

    this.current$.pipe(
      switchMap(id => this.fuel.getVehicleFuelCurrent(id).pipe(
        map(status => ({ status: status as VehicleFuelStatus | null, error: null as unknown })),
        catchError((error: unknown) => of({ status: null, error }))
      )),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(({ status, error }) => this.applyCurrent(status, error));

    // The reading gets older while the page is open.
    interval(30_000).pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.updateAge());

    this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      this.vehicleId = Number(params.get('vehicleId'));
      this.current = null;
      if (!Number.isInteger(this.vehicleId) || this.vehicleId <= 0) {
        this.currentState = 'error';
        this.state = 'not-found';
        return;
      }
      this.refresh();
    });
  }

  refresh(): void {
    this.currentState = this.current ? 'ready' : 'loading';
    this.current$.next(this.vehicleId);
    if (this.preset !== 'custom') {
      this.load(presetRange(this.preset));
    } else {
      this.load(customRange(this.customFrom, this.customTo) ?? this.range);
    }
  }

  selectPreset(preset: FuelRangePreset): void {
    this.preset = preset;
    this.customError = '';
    this.load(presetRange(preset));
  }

  /** Opens the two date boxes, filled with the dates on screen. Nothing loads until "Show". */
  openCustom(): void {
    if (this.preset === 'custom') return;
    this.preset = 'custom';
    this.today = toZonedDateInput(new Date());
    this.customFrom = toZonedDateInput(this.range.from);
    this.customTo = toZonedDateInput(this.range.to);
  }

  applyCustom(): void {
    const range = customRange(this.customFrom, this.customTo);
    this.customError = range ? '' : 'Choose a start date that is not after the end date or today.';
    if (range) this.load(range);
  }

  loadOlder(): void {
    if (this.loadingOlder) return;
    this.loadingOlder = true;
    this.olderError = '';
    this.history$.next({ range: this.range, page: this.page + 1 });
  }

  get title(): string {
    return this.current?.vehicleRegistration || this.current?.vehicleName || this.dataSource.data[0]?.vehicleName || 'Vehicle';
  }

  get subtitle(): string {
    if (!this.current) return '';
    const { vehicleName, driverName } = this.current;
    return [vehicleName !== this.title ? vehicleName : '', driverName ? `Driver: ${driverName}` : ''].filter(Boolean).join(' · ');
  }

  get statusMeta(): { label: string; css: string } {
    return FUEL_STATUS[this.current?.status ?? 'NoData'] ?? FUEL_STATUS.NoData;
  }

  get zoneLabel(): string {
    return `${this.tenantTime.timeZone().split('/').pop()?.replace(/_/g, ' ')} time`;
  }

  /** First moment on screen: the chosen start, or the oldest loaded reading while older ones are missing. */
  get shownFrom(): Date | string {
    return this.mayHaveOlder ? this.dataSource.data.at(-1)!.deviceTimestamp : this.range.from;
  }

  get oneDay(): boolean {
    return toZonedDateInput(this.shownFrom) === toZonedDateInput(this.range.to);
  }

  get oneYear(): boolean {
    return zonedParts(this.shownFrom)?.year === zonedParts(this.range.to)?.year;
  }

  readonly barClass = fuelBarClass;

  private load(range: FuelRange): void {
    this.range = range;
    this.page = 1;
    this.state = 'loading';
    this.loadingOlder = false;
    this.olderError = '';
    this.history$.next({ range, page: 1 });
  }

  private applyHistory(request: HistoryRequest, rows: FuelReading[], error: unknown): void {
    this.loadingOlder = false;
    if (error) {
      if (request.page > 1) {
        this.olderError = apiErrorMessage(error);
      } else if (this.state !== 'not-found') {
        this.state = 'error';
        this.errorText = this.tenantContext.isAllCompanies
          ? 'Choose one company in the header to see this vehicle.'
          : apiErrorMessage(error);
      }
      return;
    }

    this.page = request.page;
    this.dataSource.data = request.page > 1 ? mergeReadings(this.dataSource.data, rows) : rows;
    this.mayHaveOlder = rows.length === HISTORY_PAGE_SIZE;
    this.notCalibrated = this.dataSource.data.length > 0 && !hasLitres(this.dataSource.data);
    this.buildChart();
    if (this.state !== 'not-found') this.state = 'ready';
  }

  private applyCurrent(status: VehicleFuelStatus | null, error: unknown): void {
    this.current = status;
    this.currentState = status ? 'ready' : 'error';
    this.updateAge();
    if (isNotFound(error)) {
      this.state = 'not-found';
      return;
    }
    // The tank size sets the height of the chart and the low-fuel line.
    this.buildChart();
  }

  private buildChart(): void {
    const color = getComputedStyle(document.documentElement).getPropertyValue('--stb-primary').trim() || '#0F766E';
    this.chart = buildFuelChart(this.dataSource.data, this.current?.tankCapacityLiters ?? 0, color);
  }

  private updateAge(): void {
    this.lastReadingAge = this.current?.lastFuelUpdate ? formatRelativeTime(this.current.lastFuelUpdate) : '';
  }
}

/** The API answers an unknown vehicle, or one of another company, with 200 and `success: false`. */
function isNotFound(error: unknown): boolean {
  return error instanceof HttpErrorResponse && (error.status === 404 || (error.status === 200 && error.error?.success === false));
}
