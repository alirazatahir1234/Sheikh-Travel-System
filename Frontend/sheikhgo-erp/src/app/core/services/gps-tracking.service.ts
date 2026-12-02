import { Injectable } from '@angular/core';
import { CommandAutomation, CommandAutomationRun, CommandChannels, CommandSchedule, SaveCommandAutomation, SaveCommandSchedule } from '../models/gps-command-jobs.model';
import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { BehaviorSubject, Observable, forkJoin, of, throwError } from 'rxjs';
import { map, catchError, switchMap } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { apiMessageOf } from '../interceptors/api-envelope.interceptor';
import {
  VehicleLocation,
  PositionDto,
  FleetTrackStatus,
  GpsDevice,
  TrackerDetail,
  TrackerAnnualPlan,
  RegisterTrackerPayload,
  InstallTrackerPayload,
  TransferTrackerPayload,
  UninstallTrackerPayload,
  TrackerAssignment,
  TrackerInstallVehicle,
  TrackerRegisteredResult,
  Geofence,
  GeofenceAssignment,
  GeofenceStats,
  UpsertGeofenceAssignments,
  GpsAlertRule,
  GpsAlertEvent,
  GpsTrip,
  TripDetailBundle,
  TripListQuery,
  TripAnalyticsBundle,
  TripAnalyticsSummary,
  TripFleetFilters,
  TripReplayBundle,
  HistoryReplayBundle,
  HistoryExportSignedUrl,
  GpsFleetStatus,
  GpsFleetStatusLocal,
  GpsFleetStatusSnapshot,
  TripDeviceContext,
  GpsDeviceCommand,
  GpsDeviceCommandDetail,
  GpsCommandLibraryItem,
  GpsCommandLibraryParam,
  SupportedCommand,
  CommandDevice,
  CommandActivityPage,
  CommandActivityFilter,
  CommandCenterSettings,
  SendCommandRequest,
  SendCommandResult,
  BulkSendResult,
  GpsEta,
  NearbyPlace,
  IngestPositionPayload,
  TraccarStatusDto,
  TraccarDeviceDto,
  TraccarSyncResultDto,
  TraccarSyncRunResult,
  TraccarSyncStatusDto,
  AnalyticsFilters,
  AnalyticsOverview,
  DistanceAnalytics,
  SpeedAnalytics,
  IdleAnalytics,
  StopAnalytics,
  DriverScore,
  DriverScoreWeights,
  DriverScoreHistory,
  DriverPerformanceDetail,
  AccidentRiskDashboard,
  ClientTrackingLink,
  ClientTrackingLinkCreated,
  ClientTrackingLinkUrl,
  FleetUtilization,
  FuelAnalytics,
  GeofenceAnalytics,
  AlertEventStats,
  GpsAlertStats,
  GpsAlertNotificationSetting,
  HeatmapPoint,
  GpsVehicleHealth,
  FleetHealthSummary,
  VehicleRanking,
  CostAnalytics,
  Trends,
  ComparativeAnalytics,
  AnalyticsReportSchedule,
  CreateAnalyticsReportSchedule,
  UpdateAnalyticsReportSchedule,
  GpsLiveFleetVehicleDto,
  FleetTripCreationMode,
  FleetTripModeSettings,
  VehicleActivityReport
} from '../models/gps-tracking.model';
import { ApiResponse, PagedResult, normalizePagedResult } from '../models/common.model';
import {
  normalizeGpsTrip,
  normalizeTripAnalyticsBundle,
  normalizeTripAnalyticsSummary
} from '../../modules/gps-tracking/utils/trip-analytics.util';
import { VehicleService } from './vehicle.service';
import { DriverService } from './driver.service';
import { VehicleStatus } from '../models/vehicle.model';
import { resolveFleetStatus } from '../utils/gps-status.util';
import { parseGpsTimestamp } from '../utils/gps-timestamp.util';
import { DEFAULT_TIME_ZONE } from '../constants/time-zone.constants';

const STALE_MS = 30 * 60 * 1000;
const RECENT_MS = STALE_MS;
// Single generously-sized page rather than a paged UI: the live map re-fetches on every refresh
// tick, and the vehicle list/marker layer already virtual-scrolls/clusters past this point.
// Raise if the fleet genuinely exceeds this — the backend endpoints are unbounded past here.
const LIVE_FLEET_PAGE_SIZE = 2000;

interface NearbyPlacesEnvelope {
  success?: boolean;
  Success?: boolean;
  data?: NearbyPlaceApiRow[];
  Data?: NearbyPlaceApiRow[];
  message?: string;
  Message?: string;
}

interface NearbyPlaceApiRow {
  placeId?: string;
  PlaceId?: string;
  name?: string;
  Name?: string;
  address?: string | null;
  Address?: string | null;
  latitude?: number;
  Latitude?: number;
  longitude?: number;
  Longitude?: number;
  distanceMeters?: number | null;
  DistanceMeters?: number | null;
  rating?: number | null;
  Rating?: number | null;
  userRatingCount?: number | null;
  UserRatingCount?: number | null;
  types?: string[];
  Types?: string[];
  category?: string;
  Category?: string;
  openNow?: boolean | null;
  OpenNow?: boolean | null;
  openingStatus?: string | null;
  OpeningStatus?: string | null;
  googleMapsUri?: string | null;
  GoogleMapsUri?: string | null;
  photoResourceName?: string | null;
  PhotoResourceName?: string | null;
  photoUrl?: string | null;
  PhotoUrl?: string | null;
  photoAttributions?: string[] | null;
  PhotoAttributions?: string[] | null;
}

function extractNearbyPlacesError(err: unknown): string {
  const fallback =
    'Nearby places unavailable. Check Places API (New) on the backend key.';
  if (err instanceof HttpErrorResponse) {
    const body = err.error as NearbyPlacesEnvelope | string | null | undefined;
    if (typeof body === 'string' && body.trim()) return body.trim();
    if (body && typeof body === 'object') {
      const msg = (body.message ?? body.Message)?.trim();
      if (msg) return msg;
    }
    if (err.message?.trim()) return err.message.trim();
    return fallback;
  }
  if (err instanceof Error && err.message.trim()) return err.message.trim();
  return fallback;
}

function mapNearbyPlace(row: NearbyPlaceApiRow): NearbyPlace | null {
  const name = row.name ?? row.Name;
  const lat = row.latitude ?? row.Latitude;
  const lng = row.longitude ?? row.Longitude;
  if (!name || lat == null || lng == null) return null;
  return {
    placeId: row.placeId ?? row.PlaceId ?? `${lat},${lng}`,
    name,
    address: row.address ?? row.Address ?? null,
    latitude: lat,
    longitude: lng,
    distanceMeters: row.distanceMeters ?? row.DistanceMeters ?? null,
    rating: row.rating ?? row.Rating ?? null,
    userRatingCount: row.userRatingCount ?? row.UserRatingCount ?? null,
    types: row.types ?? row.Types ?? [],
    category: row.category ?? row.Category ?? 'fuel',
    openNow: row.openNow ?? row.OpenNow ?? null,
    openingStatus: row.openingStatus ?? row.OpeningStatus ?? null,
    googleMapsUri: row.googleMapsUri ?? row.GoogleMapsUri ?? null,
    photoResourceName: row.photoResourceName ?? row.PhotoResourceName ?? null,
    photoUrl: row.photoUrl ?? row.PhotoUrl ?? null,
    photoAttributions: row.photoAttributions ?? row.PhotoAttributions ?? null
  };
}

@Injectable({ providedIn: 'root' })
export class GpsTrackingService {
  private readonly base = `${environment.apiUrl}/gps`;
  private readonly platformAlertsBase = `${environment.apiUrl}/platform/gps/alerts`;

  /**
   * True after a platform cross-tenant alerts call returned 404 and tenant APIs were used instead
   * (older API build without PlatformGpsAlertsController).
   */
  readonly platformAlertsApiMissing$ = new BehaviorSubject(false);

  constructor(
    private http: HttpClient,
    private vehicleService: VehicleService,
    private driverService: DriverService
  ) {}

  /**
   * Live-map roster. Prefer GET /gps/live/fleet (GPS.View only) so FLEET_MANAGER / GPS operators
   * are not blocked by Vehicle.View 403s or empty scoped /vehicles responses. Falls back to the
   * legacy vehicles+live+devices join only if the dedicated roster endpoint is unavailable.
   * @param tenantScopeId Super Admin company override via X-Tenant-Id (same as alerts fallback).
   */
  getAllVehicleLocations(tenantScopeId?: number | null): Observable<VehicleLocation[]> {
    return this.http.get<GpsLiveFleetVehicleDto[]>(`${this.base}/live/fleet`, {
      ...this.tenantScopedHttpOptions(tenantScopeId)
    }).pipe(
      map(rows => (rows ?? []).map(row => this.mapLiveFleetRow(row))),
      switchMap(locations => this.enrichMissingVehicleImages(locations, tenantScopeId)),
      catchError(err => {
        // Older APIs without /live/fleet — keep previous join path. Other failures must surface
        // so the live map does not silently show "0 of 0".
        if (err?.status === 404) {
          return this.getAllVehicleLocationsLegacy(tenantScopeId);
        }
        return throwError(() => err);
      })
    );
  }

  /**
   * Best-effort fill for primary photos when /gps/live/fleet predates ImageUrl (or returns null).
   * Uses the same Vehicles list ImageUrl the fleet table already shows; 403/errors are ignored.
   */
  private enrichMissingVehicleImages(
    locations: VehicleLocation[],
    tenantScopeId?: number | null
  ): Observable<VehicleLocation[]> {
    if (!locations.some(loc => !loc.imageUrl?.trim())) {
      return of(locations);
    }
    return this.vehicleService
      .getAll(1, LIVE_FLEET_PAGE_SIZE, false, tenantScopeId ?? undefined)
      .pipe(
        map(page => {
          const byId = new Map<number, string>();
          for (const v of page.items ?? []) {
            const url = v.imageUrl?.trim();
            if (url) byId.set(v.id, url);
          }
          if (byId.size === 0) return locations;
          return locations.map(loc => {
            if (loc.imageUrl?.trim()) return loc;
            const imageUrl = byId.get(loc.vehicleId);
            return imageUrl ? { ...loc, imageUrl } : loc;
          });
        }),
        catchError(() => of(locations))
      );
  }

  private mapLiveFleetRow(row: GpsLiveFleetVehicleDto): VehicleLocation {
    const lat = this.toCoord(row.latitude);
    const lng = this.toCoord(row.longitude);
    const hasCoords = this.hasValidCoords(lat, lng);
    const lastUpdated = row.lastUpdated ?? '';
    const speed = Number(row.speed) || 0;
    const trackerFields = {
      imei: row.imei ?? undefined,
      trackerName: row.trackerName ?? undefined,
      relayOutput: row.relayOutput ?? undefined
    };
    const imageUrl = (row.imageUrl ?? row.ImageUrl)?.trim() || undefined;
    const base = {
      vehicleId: row.vehicleId,
      vehicleName: row.vehicleName || `Vehicle #${row.vehicleId}`,
      registrationNumber: row.registrationNumber ?? '',
      driverName: row.driverName ?? undefined,
      vehicleType: row.vehicleType ?? undefined,
      imageUrl,
      ...trackerFields
    };

    // No live tracker assigned — never Online, even if orphan VCL coords exist (e.g. MG ZS EV).
    if (!row.hasGpsDevice) {
      return {
        ...base,
        latitude: hasCoords ? lat! : 0,
        longitude: hasCoords ? lng! : 0,
        lastUpdated: hasCoords ? lastUpdated : '',
        speed: hasCoords ? speed : 0,
        status: (row.vehicleStatus === VehicleStatus.OnTrip ? 'scheduled' : 'offline') as FleetTrackStatus,
        hasGps: false,
        routeHint: 'No GPS signal',
        ignition: row.ignition ?? undefined,
        heading: row.heading ?? undefined,
        address: row.address ?? undefined,
        driverPhone: row.driverPhone ?? undefined,
        bookingId: row.bookingId ?? undefined
      };
    }

    if (hasCoords) {
      const gpsOk = row.isGpsValid !== false;
      const status = lastUpdated
        ? resolveFleetStatus({
            speed,
            ignition: row.ignition ?? undefined,
            lastUpdated,
            hasGps: true,
            alarmType: row.alarmType ?? undefined,
            isGpsValid: gpsOk
          })
        : 'offline';
      return {
        ...base,
        latitude: lat!,
        longitude: lng!,
        lastUpdated,
        speed,
        status,
        hasGps: true,
        isLive: this.isRecentTelemetry(lastUpdated),
        isGpsValid: gpsOk,
        gpsQualityCode: row.gpsQualityCode ?? undefined,
        routeHint: !gpsOk
          ? 'GPS unreliable — location may be stale'
          : status === 'offline'
            ? 'Last known position'
            : this.routeHint(status, speed),
        ignition: row.ignition ?? undefined,
        heading: row.heading ?? undefined,
        fuelLevel: row.fuelLevel ?? undefined,
        batteryLevel: row.batteryLevel ?? undefined,
        gsmSignal: row.gsmSignal ?? undefined,
        totalDistanceKm: row.totalDistanceKm ?? undefined,
        address: row.address ?? undefined,
        alarmType: row.alarmType ?? undefined,
        temperature: row.temperature ?? undefined,
        driverPhone: row.driverPhone ?? undefined,
        bookingId: row.bookingId ?? undefined
      };
    }

    // Tracker assigned but no fix yet — Never Seen (grid only; map markers need coords).
    return {
      ...base,
      latitude: 0,
      longitude: 0,
      lastUpdated: '',
      speed: 0,
      status: 'never_seen',
      hasGps: false,
      routeHint: 'Awaiting GPS signal'
    };
  }

  /** Legacy join used only when /gps/live/fleet is missing (older API) or fails transiently. */
  private getAllVehicleLocationsLegacy(tenantScopeId?: number | null): Observable<VehicleLocation[]> {
    const scoped = this.tenantScopedHttpOptions(tenantScopeId);
    return forkJoin({
      tracking: this.http
        .get<PagedResult<PositionDto>>(`${this.base}/live`, {
          params: { pageSize: LIVE_FLEET_PAGE_SIZE },
          ...scoped
        })
        .pipe(map(r => r.items), catchError(() => of([] as PositionDto[]))),
      vehicles: this.vehicleService.getAll(1, LIVE_FLEET_PAGE_SIZE, false, tenantScopeId ?? undefined)
        .pipe(catchError(() => of({ items: [] }))),
      drivers: this.driverService.getAll(1, LIVE_FLEET_PAGE_SIZE).pipe(catchError(() => of({ items: [] }))),
      devices: this.getDevices(tenantScopeId).pipe(catchError(() => of([])))
    }).pipe(
      map(({ tracking, vehicles, drivers, devices }) => {
        const driverMap = new Map(drivers.items.map(d => [d.id, d.fullName]));
        const driverPhoneMap = new Map(
          drivers.items
            .filter(d => !!(d.phone && String(d.phone).trim()))
            .map(d => [d.id, String(d.phone).trim()])
        );
        const liveByVehicle = new Map(tracking.map(t => [t.vehicleId, t]));
        const deviceByVehicle = new Map(
          devices.filter(d => d.vehicleId != null).map(d => [d.vehicleId as number, d])
        );

        const resolveDriverPhone = (
          livePhone: string | null | undefined,
          driverId: number | null | undefined,
          vehiclePhone: string | null | undefined
        ): string | undefined => {
          const fromLive = livePhone?.trim();
          if (fromLive) return fromLive;
          if (driverId != null) {
            const fromDriver = driverPhoneMap.get(driverId)?.trim();
            if (fromDriver) return fromDriver;
          }
          const fromVehicle = vehiclePhone?.trim();
          return fromVehicle || undefined;
        };

        const result: VehicleLocation[] = vehicles.items
          .filter(v => v.status !== VehicleStatus.Retired)
          .map(v => {
            const tracker = deviceByVehicle.get(v.id);
            const trackerFields = {
              imei: tracker?.uniqueId,
              trackerName: tracker?.name,
              relayOutput: tracker?.relayOutput
            };

            const live = liveByVehicle.get(v.id);
            const hasTracker = !!v.hasGpsDevice || !!tracker;
            const imageUrl = v.imageUrl?.trim() || undefined;

            if (live && this.hasValidCoords(live.latitude, live.longitude) && hasTracker) {
              const status = resolveFleetStatus({
                speed: Number(live.speed) || 0,
                ignition: live.ignition,
                lastUpdated: live.timestamp,
                hasGps: true,
                alarmType: live.alarmType
              });
              return {
                vehicleId: v.id,
                vehicleName: v.name ?? `Vehicle #${v.id}`,
                registrationNumber: v.registrationNumber ?? '',
                latitude: this.toCoord(live.latitude)!,
                longitude: this.toCoord(live.longitude)!,
                lastUpdated: live.timestamp,
                speed: Number(live.speed) || 0,
                status,
                driverName: live.driverId ? driverMap.get(live.driverId) : v.driverName ?? undefined,
                hasGps: true,
                isLive: this.isRecentTelemetry(live.timestamp),
                routeHint: this.routeHint(status, Number(live.speed) || 0),
                ignition: live.ignition,
                heading: live.heading,
                fuelLevel: live.fuelLevel,
                batteryLevel: live.batteryLevel,
                gsmSignal: live.gsmSignal,
                totalDistanceKm: live.totalDistanceKm,
                address: live.address,
                alarmType: live.alarmType,
                temperature: live.temperature,
                vehicleType: v.vehicleType,
                driverPhone: resolveDriverPhone(live.driverPhone, live.driverId ?? v.driverId, v.driverPhone),
                bookingId: live.bookingId,
                imageUrl,
                ...trackerFields
              };
            }

            const lat = this.toCoord(v.locationLatitude);
            const lng = this.toCoord(v.locationLongitude);
            if (this.hasValidCoords(lat, lng) && hasTracker) {
              const lastUpdated = v.locationLastUpdate ?? '';
              // A snapshot position exists, so this vehicle has a marker — never fall through to
              // resolveFleetStatus's "never_seen" (that's reserved for vehicles with no fix at all).
              const status: FleetTrackStatus = lastUpdated
                ? resolveFleetStatus({ speed: 0, ignition: v.engineIgnition, lastUpdated, hasGps: true })
                : 'offline';
              return {
                vehicleId: v.id,
                vehicleName: v.name ?? `Vehicle #${v.id}`,
                registrationNumber: v.registrationNumber ?? '',
                latitude: lat!,
                longitude: lng!,
                lastUpdated,
                speed: 0,
                status,
                driverName: v.driverName ?? undefined,
                hasGps: true,
                isLive: this.isRecentTelemetry(lastUpdated),
                routeHint: status === 'offline' ? 'Last known position' : this.routeHint(status, 0),
                ignition: v.engineIgnition ?? undefined,
                vehicleType: v.vehicleType,
                driverPhone: resolveDriverPhone(undefined, v.driverId, v.driverPhone),
                imageUrl,
                ...trackerFields
              };
            }

            if (!hasTracker) {
              return {
                vehicleId: v.id,
                vehicleName: v.name ?? `Vehicle #${v.id}`,
                registrationNumber: v.registrationNumber ?? '',
                latitude: 0,
                longitude: 0,
                lastUpdated: '',
                speed: 0,
                status: (v.status === VehicleStatus.OnTrip ? 'scheduled' : 'offline') as FleetTrackStatus,
                driverName: v.driverName ?? undefined,
                hasGps: false,
                routeHint: 'No GPS signal',
                vehicleType: v.vehicleType,
                driverPhone: resolveDriverPhone(undefined, v.driverId, v.driverPhone),
                imageUrl,
                ...trackerFields
              };
            }

            // Tracker assigned but no live cache / snapshot fix yet.
            return {
              vehicleId: v.id,
              vehicleName: v.name ?? `Vehicle #${v.id}`,
              registrationNumber: v.registrationNumber ?? '',
              latitude: 0,
              longitude: 0,
              lastUpdated: '',
              speed: 0,
              status: 'never_seen' as FleetTrackStatus,
              driverName: v.driverName ?? undefined,
              hasGps: false,
              routeHint: 'Awaiting GPS signal',
              vehicleType: v.vehicleType,
              driverPhone: resolveDriverPhone(undefined, v.driverId, v.driverPhone),
              imageUrl,
              ...trackerFields
            };
          });

        return result;
      })
    );
  }

  private hasValidCoords(lat?: number | null, lng?: number | null): boolean {
    if (lat == null || lng == null) return false;
    if (!Number.isFinite(lat) || !Number.isFinite(lng)) return false;
    return !(lat === 0 && lng === 0);
  }

  private toCoord(value: unknown): number | null {
    const n = Number(value);
    return Number.isFinite(n) ? n : null;
  }

  private isRecentTelemetry(timestamp: string): boolean {
    if (!timestamp) return false;
    const age = Date.now() - parseGpsTimestamp(timestamp);
    return Number.isFinite(age) && age >= 0 && age <= RECENT_MS;
  }

  ingestPosition(payload: IngestPositionPayload): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/positions`, payload);
  }

  reverseGeocode(lat: number, lng: number, forceRefresh = false): Observable<{
    formattedAddress: string;
    road?: string;
    city?: string;
    state?: string;
    country?: string;
    postalCode?: string;
    fromCache?: boolean;
    placeName?: string;
    placeType?: string;
    primaryAddress?: string;
    nearbyPlaceName?: string;
    localityLine?: string;
    addressQuality?: 'exact' | 'nearby' | 'coarse' | string;
  } | null> {
    const params: Record<string, string> = {
      lat: String(lat),
      lng: String(lng)
    };
    if (forceRefresh) params['forceRefresh'] = 'true';
    return this.http
      .get<{
        success?: boolean;
        data?: {
          formattedAddress: string;
          road?: string;
          city?: string;
          state?: string;
          country?: string;
          postalCode?: string;
          fromCache?: boolean;
          placeName?: string;
          placeType?: string;
          primaryAddress?: string;
          nearbyPlaceName?: string;
          localityLine?: string;
          addressQuality?: 'exact' | 'nearby' | 'coarse' | string;
        };
        formattedAddress?: string;
        road?: string;
        city?: string;
        state?: string;
        country?: string;
        postalCode?: string;
        fromCache?: boolean;
        placeName?: string;
        placeType?: string;
        primaryAddress?: string;
        nearbyPlaceName?: string;
        localityLine?: string;
        addressQuality?: 'exact' | 'nearby' | 'coarse' | string;
      }>(`${this.base}/location/reverse`, { params })
      .pipe(
        map(res => {
          const raw = (res as { data?: unknown }).data ?? res;
          if (!raw || typeof raw !== 'object') return null;
          const r = raw as {
            formattedAddress?: string;
            FormattedAddress?: string;
            road?: string;
            Road?: string;
            city?: string;
            City?: string;
            state?: string;
            State?: string;
            country?: string;
            Country?: string;
            postalCode?: string;
            PostalCode?: string;
            fromCache?: boolean;
            FromCache?: boolean;
            placeName?: string;
            PlaceName?: string;
            placeType?: string;
            PlaceType?: string;
            primaryAddress?: string;
            PrimaryAddress?: string;
            nearbyPlaceName?: string;
            NearbyPlaceName?: string;
            localityLine?: string;
            LocalityLine?: string;
            addressQuality?: 'exact' | 'nearby' | 'coarse' | string;
            AddressQuality?: 'exact' | 'nearby' | 'coarse' | string;
          };
          const formattedAddress =
            r.formattedAddress?.trim() || r.FormattedAddress?.trim() || '';
          if (!formattedAddress) return null;
          return {
            formattedAddress,
            road: r.road ?? r.Road,
            city: r.city ?? r.City,
            state: r.state ?? r.State,
            country: r.country ?? r.Country,
            postalCode: r.postalCode ?? r.PostalCode,
            fromCache: r.fromCache ?? r.FromCache,
            placeName: r.placeName ?? r.PlaceName,
            placeType: r.placeType ?? r.PlaceType,
            primaryAddress: r.primaryAddress ?? r.PrimaryAddress,
            nearbyPlaceName: r.nearbyPlaceName ?? r.NearbyPlaceName,
            localityLine: r.localityLine ?? r.LocalityLine,
            addressQuality: r.addressQuality ?? r.AddressQuality
          };
        }),
        catchError(() => of(null))
      );
  }

  /** Roads snapToRoads — display enrichment only; never overwrite stored GPS. */
  snapGpsPath(points: { lat: number; lng: number }[]): Observable<{ lat: number; lng: number }[]> {
    if (points.length < 2) return of([]);
    const body = points.map(p => ({ latitude: p.lat, longitude: p.lng }));
    return this.http
      .post<{
        success?: boolean;
        data?: { latitude: number; longitude: number }[];
      } | { latitude: number; longitude: number }[]>(`${this.base}/maps/snap-path`, body)
      .pipe(
        map(res => {
          const raw = Array.isArray(res) ? res : (res as { data?: { latitude: number; longitude: number }[] }).data;
          if (!raw?.length) return [];
          return raw.map(p => ({
            lat: (p as { latitude?: number; Latitude?: number }).latitude
              ?? (p as { Latitude?: number }).Latitude
              ?? 0,
            lng: (p as { longitude?: number; Longitude?: number }).longitude
              ?? (p as { Longitude?: number }).Longitude
              ?? 0
          })).filter(p => Number.isFinite(p.lat) && Number.isFinite(p.lng));
        }),
        catchError(() => of([]))
      );
  }

  getLocationTimeZone(lat: number, lng: number, timestampUtc?: Date): Observable<{
    timeZoneId: string;
    rawOffsetSeconds: number;
    dstOffsetSeconds: number;
  } | null> {
    const params: Record<string, string> = { lat: String(lat), lng: String(lng) };
    if (timestampUtc) params['timestampUtc'] = timestampUtc.toISOString();
    return this.http
      .get<{
        success?: boolean;
        data?: {
          timeZoneId?: string;
          TimeZoneId?: string;
          rawOffsetSeconds?: number;
          RawOffsetSeconds?: number;
          dstOffsetSeconds?: number;
          DstOffsetSeconds?: number;
        };
      }>(`${this.base}/maps/timezone`, { params })
      .pipe(
        map(res => {
          const d = res?.data;
          if (!d) return null;
          const timeZoneId = d.timeZoneId ?? d.TimeZoneId;
          if (!timeZoneId) return null;
          return {
            timeZoneId,
            rawOffsetSeconds: d.rawOffsetSeconds ?? d.RawOffsetSeconds ?? 0,
            dstOffsetSeconds: d.dstOffsetSeconds ?? d.DstOffsetSeconds ?? 0
          };
        }),
        catchError(() => of(null))
      );
  }

  /** Places API (New) Nearby Search around a vehicle GPS fix. */
  getNearbyPlaces(
    lat: number,
    lng: number,
    category: string,
    radiusMeters = 1500,
    maxResults = 8
  ): Observable<NearbyPlace[]> {
    const params: Record<string, string> = {
      lat: String(lat),
      lng: String(lng),
      category,
      radiusMeters: String(radiusMeters),
      maxResults: String(maxResults)
    };
    // ApiEnvelopeInterceptor unwraps `{ success, data }` → `data` (the place array).
    return this.http
      .get<NearbyPlaceApiRow[] | NearbyPlacesEnvelope>(`${this.base}/maps/nearby-places`, { params })
      .pipe(
        map(res => {
          const rows = Array.isArray(res)
            ? res
            : (res?.data ?? res?.Data);
          if (!Array.isArray(rows)) {
            const message =
              (!Array.isArray(res) ? (res?.message ?? res?.Message) : undefined)?.trim() ||
              'Nearby places unavailable. Check Places API (New) on the backend key.';
            throw new Error(message);
          }
          return rows.map(mapNearbyPlace).filter((p): p is NearbyPlace => !!p);
        }),
        catchError((err: unknown) => {
          const message = extractNearbyPlacesError(err);
          return throwError(() => new Error(message));
        })
      );
  }

  /** Resolves Places photo resource → browser image URL (backend Place Photos media). */
  getNearbyPlacePhoto(
    photoResourceName: string,
    maxWidthPx = 800
  ): Observable<{ photoUrl: string | null; attributions: string[] }> {
    const params: Record<string, string> = {
      name: photoResourceName,
      maxWidthPx: String(maxWidthPx)
    };
    return this.http
      .get<{
        photoUrl?: string | null;
        PhotoUrl?: string | null;
        attributions?: string[] | null;
        Attributions?: string[] | null;
      }>(`${this.base}/maps/place-photo`, { params })
      .pipe(
        map(res => ({
          photoUrl: res?.photoUrl ?? res?.PhotoUrl ?? null,
          attributions: res?.attributions ?? res?.Attributions ?? []
        })),
        catchError(() => of({ photoUrl: null, attributions: [] as string[] }))
      );
  }

  getHistory(
    vehicleId: number,
    from?: Date,
    to?: Date,
    tenantScopeId?: number | null
  ): Observable<PositionDto[]> {
    const params: Record<string, string> = {};
    if (from) params['from'] = from.toISOString();
    if (to) params['to'] = to.toISOString();
    return this.http.get<PositionDto[]>(`${this.base}/history/${vehicleId}`, {
      params,
      ...this.tenantScopedHttpOptions(tenantScopeId)
    });
  }

  getHistoryReplay(
    vehicleId?: number,
    from?: Date,
    to?: Date,
    options?: {
      deviceId?: number;
      routeMaxPoints?: number;
      playbackMaxPoints?: number;
      includeRaw?: boolean;
      /** Super Admin company override via X-Tenant-Id. */
      tenantScopeId?: number | null;
    }
  ): Observable<HistoryReplayBundle> {
    const params: Record<string, string> = {};
    if (vehicleId != null) params['vehicleId'] = String(vehicleId);
    if (options?.deviceId != null) params['deviceId'] = String(options.deviceId);
    if (from) params['from'] = from.toISOString();
    if (to) params['to'] = to.toISOString();
    if (options?.routeMaxPoints != null) params['routeMaxPoints'] = String(options.routeMaxPoints);
    if (options?.playbackMaxPoints != null) params['playbackMaxPoints'] = String(options.playbackMaxPoints);
    if (options?.includeRaw != null) params['includeRaw'] = String(options.includeRaw);
    return this.http.get<HistoryReplayBundle>(`${this.base}/history/replay`, {
      params,
      ...this.tenantScopedHttpOptions(options?.tenantScopeId)
    });
  }

  /** Vehicle Activity Report for one vehicle and one period; every figure is worked out by the API. */
  getVehicleActivityReport(
    vehicleId: number,
    from: Date,
    to: Date,
    options?: {
      /** Adds the position log appendix. */
      includePositionLog?: boolean;
      /** Super Admin company override via X-Tenant-Id. */
      tenantScopeId?: number | null;
    }
  ): Observable<VehicleActivityReport> {
    const params: Record<string, string> = {
      vehicleId: String(vehicleId),
      from: from.toISOString(),
      to: to.toISOString()
    };
    if (options?.includePositionLog) params['includePositionLog'] = 'true';
    return this.http.get<VehicleActivityReport>(`${this.base}/history/report`, {
      params,
      ...this.tenantScopedHttpOptions(options?.tenantScopeId)
    });
  }

  exportHistory(
    vehicleId: number,
    from: Date,
    to: Date,
    format: 'csv' | 'gpx' | 'geojson' | 'kml',
    tenantScopeId?: number | null
  ): Observable<Blob> {
    const params: Record<string, string> = {
      from: from.toISOString(),
      to: to.toISOString(),
      format,
      delivery: 'file'
    };
    return this.http.get(`${this.base}/history/${vehicleId}/export`, {
      params,
      responseType: 'blob',
      ...this.tenantScopedHttpOptions(tenantScopeId)
    });
  }

  /**
   * Export history coordinates via private Azure blob SAS (gps-playbacks container).
   * Never uses public blob ACLs — URL expires after FileStorage:PlaybackSasExpiryMinutes.
   */
  exportHistorySignedUrl(
    vehicleId: number,
    from: Date,
    to: Date,
    format: 'csv' | 'gpx' | 'geojson' | 'kml',
    tenantScopeId?: number | null
  ): Observable<HistoryExportSignedUrl> {
    const params: Record<string, string> = {
      from: from.toISOString(),
      to: to.toISOString(),
      format,
      delivery: 'signed'
    };
    return this.http.get<ApiResponse<HistoryExportSignedUrl>>(
      `${this.base}/history/${vehicleId}/export`,
      {
        params,
        ...this.tenantScopedHttpOptions(tenantScopeId)
      }
    ).pipe(
      map(raw => {
        if (!raw?.success || !raw.data?.signedUrl) {
          throw new Error(raw?.message || 'Signed playback URL missing from export response.');
        }
        return raw.data;
      })
    );
  }

  getTripAnalytics(vehicleId: number, from?: Date, to?: Date): Observable<TripAnalyticsBundle> {
    const params: Record<string, string> = { vehicleId: String(vehicleId) };
    if (from) params['from'] = from.toISOString();
    if (to) params['to'] = to.toISOString();
    return this.http.get<TripAnalyticsBundle>(`${this.base}/trips/analytics`, { params }).pipe(
      map(raw => {
        const bundle = normalizeTripAnalyticsBundle(raw);
        if (bundle) return bundle;
        const summaryOnly = normalizeTripAnalyticsSummary(raw as never);
        if (summaryOnly) return { summary: summaryOnly, events: [], stops: [] };
        return { summary: emptyTripAnalyticsSummary(), events: [], stops: [] };
      })
    );
  }

  getTripReplay(
    vehicleId: number,
    from?: Date,
    to?: Date,
    options?: { routeMaxPoints?: number; playbackMaxPoints?: number; includeRaw?: boolean }
  ): Observable<TripReplayBundle> {
    const params: Record<string, string> = { vehicleId: String(vehicleId) };
    if (from) params['from'] = from.toISOString();
    if (to) params['to'] = to.toISOString();
    if (options?.routeMaxPoints != null) params['routeMaxPoints'] = String(options.routeMaxPoints);
    if (options?.playbackMaxPoints != null) params['playbackMaxPoints'] = String(options.playbackMaxPoints);
    if (options?.includeRaw != null) params['includeRaw'] = String(options.includeRaw);
    return this.http.get<TripReplayBundle>(`${this.base}/trips/replay`, { params });
  }

  getFleetStatus(): Observable<GpsFleetStatus> {
    return this.http.get<GpsFleetStatus>(`${this.base}/dashboard/fleet-status`);
  }

  getFleetStatusLocal(tenantScopeId?: number | null): Observable<GpsFleetStatusLocal> {
    return this.http.get<GpsFleetStatusLocal>(
      `${this.base}/dashboard/fleet-status-local`,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  /** Explainable fleet health (Optimal/Healthy/Attention/Critical/Unknown) — real factors only. */
  getFleetHealth(tenantScopeId?: number | null): Observable<FleetHealthSummary> {
    return this.http.get<FleetHealthSummary>(
      `${this.base}/fleet-health`,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  getFleetStatusHistory(from?: Date, to?: Date, tenantScopeId?: number | null): Observable<GpsFleetStatusSnapshot[]> {
    const params: Record<string, string> = {};
    if (from) params['from'] = from.toISOString();
    if (to) params['to'] = to.toISOString();
    return this.http.get<GpsFleetStatusSnapshot[]>(`${this.base}/dashboard/fleet-status-history`, {
      params,
      ...this.tenantScopedHttpOptions(tenantScopeId)
    });
  }

  getTripContext(vehicleId: number): Observable<TripDeviceContext> {
    return this.http.get<TripDeviceContext>(`${this.base}/trips/context`, {
      params: { vehicleId: String(vehicleId) }
    });
  }

  getTrips(
    vehicleId?: number | null,
    from?: Date,
    to?: Date,
    filters?: TripFleetFilters,
    query?: TripListQuery
  ): Observable<PagedResult<GpsTrip>> {
    const params: Record<string, string> = {};
    if (vehicleId) params['vehicleId'] = String(vehicleId);
    if (from) params['from'] = from.toISOString();
    if (to) params['to'] = to.toISOString();
    if (filters?.branchId) params['branchId'] = String(filters.branchId);
    if (filters?.departmentId) params['departmentId'] = String(filters.departmentId);
    if (filters?.driverId) params['driverId'] = String(filters.driverId);
    if (query?.page) params['page'] = String(query.page);
    if (query?.pageSize) params['pageSize'] = String(query.pageSize);
    if (query?.search) params['search'] = query.search;
    if (query?.sortBy) params['sortBy'] = query.sortBy;
    if (query?.sortDir) params['sortDir'] = query.sortDir;
    if (query?.minDistanceKm != null) params['minDistanceKm'] = String(query.minDistanceKm);
    if (query?.maxDistanceKm != null) params['maxDistanceKm'] = String(query.maxDistanceKm);
    if (query?.minAvgSpeedKmh != null) params['minAvgSpeedKmh'] = String(query.minAvgSpeedKmh);
    if (query?.maxAvgSpeedKmh != null) params['maxAvgSpeedKmh'] = String(query.maxAvgSpeedKmh);
    if (query?.status) params['status'] = query.status;
    return this.http.get<PagedResult<GpsTrip>>(`${this.base}/trips`, { params }).pipe(
      map(r => {
        const page = normalizePagedResult(r);
        return { ...page, items: page.items.map(t => normalizeGpsTrip(t as Partial<GpsTrip>)) };
      })
    );
  }

  getTripCreationMode(): Observable<FleetTripModeSettings> {
    return this.http
      .get<ApiResponse<FleetTripModeSettings>>(`${this.base}/trip-mode`)
      .pipe(map(r => normalizeFleetTripModeSettings(r.data)));
  }

  saveTripCreationMode(mode: FleetTripCreationMode): Observable<FleetTripModeSettings> {
    return this.http
      .put<ApiResponse<FleetTripModeSettings>>(`${this.base}/trip-mode`, { tripCreationMode: mode })
      .pipe(map(r => normalizeFleetTripModeSettings(r.data)));
  }

  private tripDetailCache = new Map<string, TripDetailBundle>();

  getTripDetail(tripKey: string, useCache = true): Observable<TripDetailBundle> {
    if (useCache && this.tripDetailCache.has(tripKey)) {
      return of(this.tripDetailCache.get(tripKey)!);
    }
    return this.http.get<TripDetailBundle>(`${this.base}/trips/${encodeURIComponent(tripKey)}`).pipe(
      map(bundle => {
        this.tripDetailCache.set(tripKey, bundle);
        return bundle;
      })
    );
  }

  clearTripDetailCache(tripKey?: string): void {
    if (tripKey) this.tripDetailCache.delete(tripKey);
    else this.tripDetailCache.clear();
  }

  getFleetTripSummary(from?: Date, to?: Date, filters?: TripFleetFilters): Observable<TripAnalyticsSummary> {
    const params: Record<string, string> = {};
    if (from) params['from'] = from.toISOString();
    if (to) params['to'] = to.toISOString();
    if (filters?.branchId) params['branchId'] = String(filters.branchId);
    if (filters?.departmentId) params['departmentId'] = String(filters.departmentId);
    if (filters?.driverId) params['driverId'] = String(filters.driverId);
    return this.http.get<TripAnalyticsSummary>(`${this.base}/trips/fleet-summary`, { params }).pipe(
      map(raw => normalizeTripAnalyticsSummary(raw) ?? emptyTripAnalyticsSummary())
    );
  }

  getGeofences(filters?: {
    search?: string;
    areaType?: string;
    isActive?: boolean;
    vehicleId?: number;
  }): Observable<Geofence[]> {
    const params: Record<string, string> = {};
    if (filters?.search) params['search'] = filters.search;
    if (filters?.areaType) params['areaType'] = filters.areaType;
    if (filters?.isActive != null) params['isActive'] = String(filters.isActive);
    if (filters?.vehicleId) params['vehicleId'] = String(filters.vehicleId);
    return this.http.get<Geofence[]>(`${this.base}/geofences`, { params });
  }

  getGeofenceStats(): Observable<GeofenceStats> {
    return this.http.get<GeofenceStats>(`${this.base}/geofences/stats`);
  }

  createGeofence(body: Partial<Geofence>): Observable<number> {
    return this.http.post<number>(`${this.base}/geofences`, body);
  }

  updateGeofence(id: number, body: Partial<Geofence>): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/geofences/${id}`, body);
  }

  deleteGeofence(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/geofences/${id}`);
  }

  duplicateGeofence(id: number): Observable<number> {
    return this.http.post<number>(`${this.base}/geofences/${id}/duplicate`, {});
  }

  getGeofenceAssignments(geofenceId: number): Observable<GeofenceAssignment[]> {
    return this.http.get<GeofenceAssignment[]>(`${this.base}/geofences/${geofenceId}/assignments`);
  }

  upsertGeofenceAssignments(geofenceId: number, body: UpsertGeofenceAssignments): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/geofences/${geofenceId}/assignments`, body);
  }

  deleteGeofenceAssignment(geofenceId: number, assignmentId: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/geofences/${geofenceId}/assignments/${assignmentId}`);
  }

  getGeofenceEvents(geofenceId: number, from?: string, to?: string): Observable<GpsAlertEvent[]> {
    const params: Record<string, string> = {};
    if (from) params['from'] = from;
    if (to) params['to'] = to;
    return this.http.get<GpsAlertEvent[]>(`${this.base}/geofences/${geofenceId}/events`, { params });
  }

  getAlertRules(): Observable<GpsAlertRule[]> {
    return this.http.get<GpsAlertRule[]>(`${this.base}/alerts/rules`);
  }

  createAlertRule(body: Partial<GpsAlertRule>): Observable<number> {
    return this.http.post<number>(`${this.base}/alerts/rules`, body);
  }

  getAlertEvents(
    vehicleId?: number,
    optionsOrUnacknowledgedOnly?: boolean | {
      severity?: string;
      status?: string;
      readState?: string;
      datePreset?: string;
      driverId?: number;
      eventType?: string;
      geofenceId?: number;
      limit?: number;
      /** Super Admin tenant override (X-Tenant-Id) when not using platform feed. */
      tenantScopeId?: number | null;
    },
    severity?: string,
    status?: string,
    limit?: number
  ): Observable<GpsAlertEvent[]> {
    const options = typeof optionsOrUnacknowledgedOnly === 'object'
      ? optionsOrUnacknowledgedOnly
      : {
          readState: optionsOrUnacknowledgedOnly ? 'unread' : undefined,
          severity,
          status,
          limit
        };
    const params: Record<string, string> = {};
    if (vehicleId) params['vehicleId'] = String(vehicleId);
    if (options?.severity) params['severity'] = options.severity;
    if (options?.status) params['status'] = options.status;
    if (options?.readState) params['readState'] = options.readState;
    if (options?.datePreset) params['datePreset'] = options.datePreset;
    if (options?.driverId) params['driverId'] = String(options.driverId);
    if (options?.eventType) params['eventType'] = options.eventType;
    if (options?.geofenceId) params['geofenceId'] = String(options.geofenceId);
    return this.http.get<GpsAlertEvent[]>(`${this.base}/alerts/events`, {
      params,
      ...this.tenantScopedHttpOptions(options?.tenantScopeId)
    }).pipe(
      map(events => (options?.limit ? events.slice(0, options.limit) : events))
    );
  }

  getAlertStats(tenantScopeId?: number | null): Observable<GpsAlertStats> {
    return this.http.get<GpsAlertStats>(
      `${this.base}/alerts/stats`,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  getPlatformAlertEvents(
    tenantId?: number | null,
    options?: {
      severity?: string;
      status?: string;
      readState?: string;
      datePreset?: string;
      driverId?: number;
      eventType?: string;
      geofenceId?: number;
      vehicleId?: number;
      limit?: number;
    }
  ): Observable<GpsAlertEvent[]> {
    const params: Record<string, string> = {};
    if (tenantId != null) params['tenantId'] = String(tenantId);
    if (options?.vehicleId) params['vehicleId'] = String(options.vehicleId);
    if (options?.severity) params['severity'] = options.severity;
    if (options?.status) params['status'] = options.status;
    if (options?.readState) params['readState'] = options.readState;
    if (options?.datePreset) params['datePreset'] = options.datePreset;
    if (options?.driverId) params['driverId'] = String(options.driverId);
    if (options?.eventType) params['eventType'] = options.eventType;
    if (options?.geofenceId) params['geofenceId'] = String(options.geofenceId);
    return this.http.get<GpsAlertEvent[]>(`${this.platformAlertsBase}/events`, { params }).pipe(
      map(events => (options?.limit ? events.slice(0, options.limit) : events)),
      catchError(err => this.fallbackPlatformAlerts404(err, () =>
        this.getAlertEvents(options?.vehicleId, {
          ...options,
          tenantScopeId: tenantId
        })
      ))
    );
  }

  getPlatformAlertStats(tenantId?: number | null): Observable<GpsAlertStats> {
    let params = new HttpParams();
    if (tenantId != null) params = params.set('tenantId', tenantId);
    return this.http.get<GpsAlertStats>(`${this.platformAlertsBase}/stats`, { params }).pipe(
      catchError(err => this.fallbackPlatformAlerts404(err, () => this.getAlertStats(tenantId)))
    );
  }

  private fallbackPlatformAlerts404<T>(
    err: unknown,
    tenantFallback: () => Observable<T>
  ): Observable<T> {
    if (!(err instanceof HttpErrorResponse) || err.status !== 404) {
      return throwError(() => err);
    }
    this.platformAlertsApiMissing$.next(true);
    return tenantFallback();
  }

  acknowledgeAlert(id: number, tenantScopeId?: number | null): Observable<boolean> {
    return this.http.post<boolean>(
      `${this.base}/alerts/events/${id}/acknowledge`,
      {},
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  markRead(id: number, tenantScopeId?: number | null): Observable<boolean> {
    return this.http.post<boolean>(
      `${this.base}/alerts/events/${id}/read`,
      {},
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  resolveAlert(id: number, resolutionNotes?: string, tenantScopeId?: number | null): Observable<boolean> {
    return this.http.post<boolean>(
      `${this.base}/alerts/events/${id}/resolve`,
      { resolutionNotes },
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  archiveAlert(id: number, archiveReason?: string, tenantScopeId?: number | null): Observable<boolean> {
    return this.http.post<boolean>(
      `${this.base}/alerts/events/${id}/archive`,
      { archiveReason },
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  /**
   * SG-06: X-Tenant-Id is set only by AuthInterceptor from TenantContextService.
   * Kept as a no-op so call sites can drop the arg later without a mass rename.
   */
  private tenantScopedHttpOptions(_tenantScopeId?: number | null): { headers?: HttpHeaders } {
    return {};
  }

  getAlertNotificationSettings(): Observable<GpsAlertNotificationSetting[]> {
    return this.http.get<GpsAlertNotificationSetting[]>(`${this.base}/alerts/settings`);
  }

  updateAlertNotificationSettings(settings: GpsAlertNotificationSetting[]): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/alerts/settings`, { settings });
  }

  getGeofenceBreachCount(): Observable<number> {
    return this.http.get<number>(`${this.base}/alerts/geofence-breaches/count`);
  }

  getDevices(tenantId?: number | null): Observable<GpsDevice[]> {
    let params = new HttpParams();
    if (tenantId != null) params = params.set('tenantId', tenantId);
    return this.http.get<TrackerDetail[]>(`${this.base}/trackers`, { params }).pipe(
      map(list => list as GpsDevice[])
    );
  }

  getTracker(id: number, tenantScopeId?: number | null): Observable<TrackerDetail> {
    return this.http.get<TrackerDetail>(
      `${this.base}/trackers/${id}`,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  getTrackerAnnualPlans(): Observable<TrackerAnnualPlan[]> {
    return this.http.get<TrackerAnnualPlan[]>(`${this.base}/trackers/annual-plans`);
  }

  assignTrackerAnnualPlan(
    id: number,
    body: { planCode: string | null; renewFromToday?: boolean }
  ): Observable<TrackerDetail> {
    return this.http.put<TrackerDetail>(`${this.base}/trackers/${id}/annual-plan`, body);
  }

  registerTracker(body: RegisterTrackerPayload): Observable<TrackerRegisteredResult> {
    return this.http.post<TrackerRegisteredResult>(`${this.base}/trackers/register`, body);
  }

  updateTracker(id: number, body: Partial<RegisterTrackerPayload> & { isActive?: boolean }): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/trackers/${id}`, body);
  }

  deleteTracker(id: number, tenantScopeId?: number | null): Observable<boolean> {
    return this.http.delete<boolean>(
      `${this.base}/trackers/${id}`,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  installTracker(
    id: number,
    body: InstallTrackerPayload,
    tenantScopeId?: number | null
  ): Observable<boolean> {
    return this.http.post<boolean>(
      `${this.base}/trackers/${id}/install`,
      body,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  transferTracker(
    id: number,
    body: TransferTrackerPayload,
    tenantScopeId?: number | null
  ): Observable<boolean> {
    return this.http.post<boolean>(
      `${this.base}/trackers/${id}/transfer`,
      body,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  uninstallTracker(
    id: number,
    body?: UninstallTrackerPayload,
    tenantScopeId?: number | null
  ): Observable<boolean> {
    return this.http.post<boolean>(
      `${this.base}/trackers/${id}/uninstall`,
      body ?? {},
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  getTrackerAssignments(
    id: number,
    tenantScopeId?: number | null
  ): Observable<TrackerAssignment[]> {
    return this.http.get<TrackerAssignment[]>(
      `${this.base}/trackers/${id}/assignments`,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  getTrackerInstallVehicles(
    trackerId?: number,
    tenantScopeId?: number | null
  ): Observable<TrackerInstallVehicle[]> {
    const url = trackerId
      ? `${this.base}/trackers/install-vehicles?trackerId=${trackerId}`
      : `${this.base}/trackers/install-vehicles`;
    return this.http.get<TrackerInstallVehicle[]>(url, this.tenantScopedHttpOptions(tenantScopeId));
  }

  createDevice(body: Partial<GpsDevice>): Observable<number> {
    return this.http.post<number>(`${this.base}/devices`, body);
  }

  updateDevice(id: number, body: Partial<GpsDevice>): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/devices/${id}`, body);
  }

  deleteDevice(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/devices/${id}`);
  }

  sendCommand(
    gpsDeviceId: number,
    commandType: string,
    reason?: string,
    attributes?: Record<string, unknown>
  ): Observable<number> {
    return this.http.post<number>(`${this.base}/commands/send`, { gpsDeviceId, commandType, reason, attributes });
  }

  // ── Command Center ─────────────────────────────────────────────────────
  getCommandDevices(): Observable<CommandDevice[]> {
    return this.http.get<CommandDevice[]>(`${this.base}/commands/devices`);
  }

  /** Send and keep the server's message (e.g. "Armed — moving at 34 km/h …"). */
  sendCommandWithResult(body: SendCommandRequest): Observable<SendCommandResult> {
    return this.http.post<number>(`${this.base}/commands/send`, body, { observe: 'response' }).pipe(
      map(res => ({ id: Number(res.body ?? 0), message: apiMessageOf(res) }))
    );
  }

  getCommandActivity(filter: CommandActivityFilter = {}): Observable<CommandActivityPage> {
    let params = new HttpParams();
    Object.entries(filter).forEach(([k, v]) => {
      if (v !== undefined && v !== null && v !== '') params = params.set(k, String(v));
    });
    return this.http.get<CommandActivityPage>(`${this.base}/commands/activity`, { params });
  }

  // ── Command Center: schedules, automations, channels ──
  getCommandChannels(): Observable<CommandChannels> {
    return this.http.get<CommandChannels>(`${this.base}/commands/channels`);
  }

  getCommandSchedules(): Observable<CommandSchedule[]> {
    return this.http.get<CommandSchedule[]>(`${this.base}/commands/schedules`);
  }

  saveCommandSchedule(id: number | null, body: SaveCommandSchedule): Observable<CommandSchedule> {
    return id
      ? this.http.put<CommandSchedule>(`${this.base}/commands/schedules/${id}`, body)
      : this.http.post<CommandSchedule>(`${this.base}/commands/schedules`, body);
  }

  setCommandScheduleEnabled(id: number, enabled: boolean): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/commands/schedules/${id}/${enabled ? 'resume' : 'pause'}`, {});
  }

  runCommandScheduleNow(id: number): Observable<BulkSendResult> {
    return this.http.post<BulkSendResult>(`${this.base}/commands/schedules/${id}/run-now`, {});
  }

  deleteCommandSchedule(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/commands/schedules/${id}`);
  }

  getCommandAutomations(): Observable<CommandAutomation[]> {
    return this.http.get<CommandAutomation[]>(`${this.base}/commands/automations`);
  }

  saveCommandAutomation(id: number | null, body: SaveCommandAutomation): Observable<CommandAutomation> {
    return id
      ? this.http.put<CommandAutomation>(`${this.base}/commands/automations/${id}`, body)
      : this.http.post<CommandAutomation>(`${this.base}/commands/automations`, body);
  }

  setCommandAutomationEnabled(id: number, enabled: boolean): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/commands/automations/${id}/${enabled ? 'enable' : 'disable'}`, {});
  }

  deleteCommandAutomation(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/commands/automations/${id}`);
  }

  getCommandAutomationRuns(id: number, take = 100): Observable<CommandAutomationRun[]> {
    return this.http.get<CommandAutomationRun[]>(`${this.base}/commands/automations/${id}/runs`, { params: { take } });
  }

  getCommandCenterSettings(): Observable<CommandCenterSettings> {
    return this.http.get<CommandCenterSettings>(`${this.base}/commands/settings`);
  }

  updateCommandCenterSettings(settings: CommandCenterSettings): Observable<CommandCenterSettings> {
    return this.http.put<CommandCenterSettings>(`${this.base}/commands/settings`, settings);
  }

  bulkSendCommand(body: {
    gpsDeviceIds: number[];
    commandType: string;
    reason?: string;
    note?: string;
    attributes?: Record<string, unknown>;
  }): Observable<BulkSendResult> {
    return this.http.post<BulkSendResult>(`${this.base}/commands/bulk`, body);
  }

  approveCommand(id: number, approve = true, note?: string): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/commands/${id}/approve`, { approve, note });
  }

  getCommands(
    deviceId: number,
    filters?: { status?: string; commandType?: string; from?: Date; to?: Date; page?: number; pageSize?: number }
  ): Observable<GpsDeviceCommand[]> {
    const params: Record<string, string> = {};
    if (filters?.status) params['status'] = filters.status;
    if (filters?.commandType) params['commandType'] = filters.commandType;
    if (filters?.from) params['from'] = filters.from.toISOString();
    if (filters?.to) params['to'] = filters.to.toISOString();
    if (filters?.page) params['page'] = String(filters.page);
    if (filters?.pageSize) params['pageSize'] = String(filters.pageSize);
    return this.http.get<GpsDeviceCommand[]>(`${this.base}/commands/${deviceId}`, { params });
  }

  getCommandLibrary(): Observable<GpsCommandLibraryItem[]> {
    return this.http.get<GpsCommandLibraryItem[]>(`${this.base}/commands/library`);
  }

  getCommandLibraryParameters(commandKey?: string): Observable<GpsCommandLibraryParam[]> {
    const params: Record<string, string> = {};
    if (commandKey) params['commandKey'] = commandKey;
    return this.http.get<GpsCommandLibraryParam[]>(`${this.base}/commands/library/parameters`, { params });
  }

  getCommandById(id: number): Observable<GpsDeviceCommandDetail> {
    return this.http.get<GpsDeviceCommandDetail>(`${this.base}/commands/item/${id}`);
  }

  getVehicleCommands(vehicleId: number): Observable<GpsDeviceCommand[]> {
    return this.http.get<GpsDeviceCommand[]>(`${this.base}/commands/vehicle/${vehicleId}`);
  }

  getSupportedCommands(deviceId: number): Observable<SupportedCommand[]> {
    return this.http.get<SupportedCommand[]>(`${this.base}/commands/supported/${deviceId}`);
  }

  retryCommand(id: number): Observable<boolean> {
    return this.http.post<boolean>(`${this.base}/commands/${id}/retry`, {});
  }

  cancelCommand(id: number, reason?: string): Observable<boolean> {
    const params: Record<string, string> = {};
    if (reason) params['reason'] = reason;
    return this.http.post<boolean>(`${this.base}/commands/${id}/cancel`, {}, { params });
  }

  getEta(bookingId: number): Observable<GpsEta> {
    return this.http.get<GpsEta>(`${this.base}/eta`, { params: { bookingId: String(bookingId) } });
  }

  // ── Analytics ────────────────────────────────────────────────────────────────

  private analyticsParams(filters?: AnalyticsFilters): Record<string, string> {
    const params: Record<string, string> = {};
    if (filters?.from) params['from'] = filters.from;
    if (filters?.to) params['to'] = filters.to;
    if (filters?.branchId) params['branchId'] = String(filters.branchId);
    if (filters?.departmentId) params['departmentId'] = String(filters.departmentId);
    if (filters?.driverId) params['driverId'] = String(filters.driverId);
    if (filters?.vehicleId) params['vehicleId'] = String(filters.vehicleId);
    return params;
  }

  private analyticsHttpOptions(
    filters?: AnalyticsFilters,
    tenantScopeId?: number | null
  ): { params: Record<string, string>; headers?: HttpHeaders } {
    return {
      params: this.analyticsParams(filters),
      ...this.tenantScopedHttpOptions(tenantScopeId)
    };
  }

  getAnalyticsOverview(filters?: AnalyticsFilters): Observable<AnalyticsOverview> {
    return this.http.get<AnalyticsOverview>(`${this.base}/analytics/overview`, { params: this.analyticsParams(filters) });
  }

  getDistanceAnalytics(filters?: AnalyticsFilters): Observable<DistanceAnalytics> {
    return this.http.get<DistanceAnalytics>(`${this.base}/analytics/distance`, { params: this.analyticsParams(filters) });
  }

  getSpeedAnalytics(filters?: AnalyticsFilters): Observable<SpeedAnalytics> {
    return this.http.get<SpeedAnalytics>(`${this.base}/analytics/speed`, { params: this.analyticsParams(filters) });
  }

  getIdleAnalytics(filters?: AnalyticsFilters): Observable<IdleAnalytics> {
    return this.http.get<IdleAnalytics>(`${this.base}/analytics/idle`, { params: this.analyticsParams(filters) });
  }

  getStopAnalytics(filters?: AnalyticsFilters): Observable<StopAnalytics> {
    return this.http.get<StopAnalytics>(`${this.base}/analytics/stops`, { params: this.analyticsParams(filters) });
  }

  getDriverScoreRanking(
    filters?: AnalyticsFilters,
    tenantScopeId?: number | null
  ): Observable<DriverScore[]> {
    return this.http.get<DriverScore[]>(
      `${this.base}/analytics/drivers/ranking`,
      this.analyticsHttpOptions(filters, tenantScopeId)
    );
  }

  getDriverScoreWeights(tenantScopeId?: number | null): Observable<DriverScoreWeights> {
    return this.http.get<DriverScoreWeights>(
      `${this.base}/analytics/drivers/performance/weights`,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  upsertDriverScoreWeights(
    body: DriverScoreWeights,
    tenantScopeId?: number | null
  ): Observable<DriverScoreWeights> {
    return this.http.put<DriverScoreWeights>(
      `${this.base}/analytics/drivers/performance/weights`,
      body,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  getDriverPerformanceDetail(
    driverId: number,
    filters?: AnalyticsFilters,
    tenantScopeId?: number | null
  ): Observable<DriverPerformanceDetail> {
    return this.http.get<DriverPerformanceDetail>(
      `${this.base}/analytics/drivers/${driverId}/performance`,
      this.analyticsHttpOptions(filters, tenantScopeId)
    );
  }

  getDriverScoreHistory(
    driverId: number,
    filters?: AnalyticsFilters & { limit?: number },
    tenantScopeId?: number | null
  ): Observable<DriverScoreHistory[]> {
    const params = this.analyticsParams(filters);
    if (filters?.limit != null) {
      params['limit'] = String(filters.limit);
    }
    return this.http.get<DriverScoreHistory[]>(
      `${this.base}/analytics/drivers/${driverId}/performance/history`,
      { params, ...this.tenantScopedHttpOptions(tenantScopeId) }
    );
  }

  getAccidentRiskDashboard(from?: string, to?: string): Observable<AccidentRiskDashboard> {
    let params = new HttpParams();
    if (from) params = params.set('from', from);
    if (to) params = params.set('to', to);
    return this.http.get<AccidentRiskDashboard>(`${environment.apiUrl}/gps/accident-risk/dashboard`, { params });
  }

  getFleetUtilization(filters?: AnalyticsFilters): Observable<FleetUtilization> {
    return this.http.get<FleetUtilization>(`${this.base}/analytics/utilization`, { params: this.analyticsParams(filters) });
  }

  getFuelAnalytics(filters?: AnalyticsFilters): Observable<FuelAnalytics> {
    return this.http.get<FuelAnalytics>(`${this.base}/analytics/fuel`, { params: this.analyticsParams(filters) });
  }

  getGeofenceAnalytics(filters?: AnalyticsFilters): Observable<GeofenceAnalytics> {
    return this.http.get<GeofenceAnalytics>(`${this.base}/analytics/geofences`, { params: this.analyticsParams(filters) });
  }

  getAlertEventStats(filters?: AnalyticsFilters): Observable<AlertEventStats> {
    return this.http.get<AlertEventStats>(`${this.base}/analytics/events`, { params: this.analyticsParams(filters) });
  }

  getPositionHeatmap(vehicleIds: number[], filters?: AnalyticsFilters): Observable<HeatmapPoint[]> {
    let params = new HttpParams();
    vehicleIds.forEach(id => { params = params.append('vehicleIds', String(id)); });
    const f = this.analyticsParams(filters);
    Object.keys(f).forEach(key => { params = params.set(key, f[key]); });
    return this.http.get<HeatmapPoint[]>(`${this.base}/analytics/heatmap`, { params });
  }

  getVehicleHealth(branchId?: number, departmentId?: number): Observable<GpsVehicleHealth[]> {
    const params: Record<string, string> = {};
    if (branchId) params['branchId'] = String(branchId);
    if (departmentId) params['departmentId'] = String(departmentId);
    return this.http.get<GpsVehicleHealth[]>(`${this.base}/analytics/vehicle-health`, { params });
  }

  getVehicleRanking(filters?: AnalyticsFilters): Observable<VehicleRanking[]> {
    return this.http.get<VehicleRanking[]>(`${this.base}/analytics/vehicles/ranking`, { params: this.analyticsParams(filters) });
  }

  getCostAnalytics(filters?: AnalyticsFilters): Observable<CostAnalytics> {
    return this.http.get<CostAnalytics>(`${this.base}/analytics/cost`, { params: this.analyticsParams(filters) });
  }

  getAnalyticsTrends(filters?: AnalyticsFilters, granularity: 'daily' | 'weekly' | 'monthly' = 'daily'): Observable<Trends> {
    const params = { ...this.analyticsParams(filters), granularity };
    return this.http.get<Trends>(`${this.base}/analytics/trends`, { params });
  }

  getComparativeAnalytics(fromA: string, toA: string, fromB?: string, toB?: string, filters?: AnalyticsFilters): Observable<ComparativeAnalytics> {
    const params: Record<string, string> = { fromA, toA };
    if (fromB) params['fromB'] = fromB;
    if (toB) params['toB'] = toB;
    if (filters?.branchId) params['branchId'] = String(filters.branchId);
    if (filters?.departmentId) params['departmentId'] = String(filters.departmentId);
    return this.http.get<ComparativeAnalytics>(`${this.base}/analytics/comparative`, { params });
  }

  getAnalyticsReportSchedules(): Observable<AnalyticsReportSchedule[]> {
    return this.http.get<AnalyticsReportSchedule[]>(`${this.base}/analytics/reports/schedules`);
  }

  createAnalyticsReportSchedule(body: CreateAnalyticsReportSchedule): Observable<number> {
    return this.http.post<number>(`${this.base}/analytics/reports/schedules`, body);
  }

  updateAnalyticsReportSchedule(id: number, body: UpdateAnalyticsReportSchedule): Observable<boolean> {
    return this.http.put<boolean>(`${this.base}/analytics/reports/schedules/${id}`, body);
  }

  deleteAnalyticsReportSchedule(id: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.base}/analytics/reports/schedules/${id}`);
  }

  // ── Traccar admin ───────────────────────────────────────────────────────────

  getTraccarStatus(): Observable<TraccarStatusDto> {
    return this.http.get<TraccarStatusDto>(`${this.base}/traccar/status`);
  }

  getTraccarDevices(): Observable<TraccarDeviceDto[]> {
    return this.http.get<TraccarDeviceDto[]>(`${this.base}/traccar/devices`);
  }

  syncTraccarDevices(): Observable<TraccarSyncResultDto> {
    return this.http.post<TraccarSyncResultDto>(`${this.base}/traccar/sync-devices`, {});
  }

  runTraccarSync(): Observable<TraccarSyncRunResult> {
    return this.http.post<TraccarSyncRunResult>(`${this.base}/traccar/sync`, {});
  }

  getTraccarSyncStatus(): Observable<TraccarSyncStatusDto> {
    return this.http.get<TraccarSyncStatusDto>(`${this.base}/traccar/sync-status`);
  }

  listClientTrackingLinks(
    take = 50,
    tripId?: number,
    activeOnly = false,
    tenantScopeId?: number | null
  ): Observable<ClientTrackingLink[]> {
    let params = new HttpParams().set('take', take).set('activeOnly', activeOnly);
    if (tripId != null) params = params.set('tripId', tripId);
    return this.http.get<ClientTrackingLink[]>(`${this.base}/client-tracking-links`, {
      params,
      ...this.tenantScopedHttpOptions(tenantScopeId)
    });
  }

  createClientTrackingLink(
    tripId: number,
    hoursValid?: number,
    tenantScopeId?: number | null
  ): Observable<ClientTrackingLinkCreated> {
    return this.http.post<ClientTrackingLinkCreated>(
      `${this.base}/client-tracking-links`,
      { tripId, hoursValid },
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  revealClientTrackingLinkUrl(
    linkId: number,
    tenantScopeId?: number | null
  ): Observable<ClientTrackingLinkUrl> {
    return this.http.get<ClientTrackingLinkUrl>(
      `${this.base}/client-tracking-links/${linkId}/public-url`,
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  revokeClientTrackingLink(linkId: number, tenantScopeId?: number | null): Observable<unknown> {
    return this.http.post(
      `${this.base}/client-tracking-links/${linkId}/revoke`,
      {},
      this.tenantScopedHttpOptions(tenantScopeId)
    );
  }

  private routeHint(status: FleetTrackStatus, speed: number): string {
    if (status === 'moving') return `${Math.round(speed)} km/h`;
    if (status === 'idle') return 'Idle • awaiting movement';
    if (status === 'parked') return 'Parked • ignition off';
    if (status === 'unknown') return 'Unknown telemetry';
    if (status === 'sos') return 'SOS / panic alarm';
    if (status === 'never_seen') return 'Never seen • no fix yet';
    if (status === 'delayed') return 'Delayed • check route';
    return 'Last known position';
  }
}

function normalizeFleetTripModeSettings(raw: FleetTripModeSettings | undefined | null): FleetTripModeSettings {
  const modeRaw = (raw as { tripCreationMode?: number; TripCreationMode?: number })?.tripCreationMode
    ?? (raw as { TripCreationMode?: number })?.TripCreationMode
    ?? FleetTripCreationMode.Booking;
  const mode = modeRaw === FleetTripCreationMode.AutoGpsDaily
    ? FleetTripCreationMode.AutoGpsDaily
    : FleetTripCreationMode.Booking;
  return {
    tripCreationMode: mode,
    timeZoneId: raw?.timeZoneId ?? (raw as { TimeZoneId?: string })?.TimeZoneId ?? DEFAULT_TIME_ZONE,
    modeDescription: raw?.modeDescription ?? (raw as { ModeDescription?: string })?.ModeDescription ?? ''
  };
}

export { FleetTripCreationMode };

function emptyTripAnalyticsSummary(): TripAnalyticsSummary {
  return {
    tripCount: 0,
    distanceKm: 0,
    drivingMinutes: 0,
    idleMinutes: 0,
    avgSpeedKmh: 0,
    maxSpeedKmh: 0,
    stopCount: 0,
    overspeedCount: 0,
    harshBrakeCount: 0,
    harshAccelCount: 0,
    engineHours: null
  };
}
