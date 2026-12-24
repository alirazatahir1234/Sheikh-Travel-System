import 'dart:async';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/providers/app_lifecycle_provider.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/data/session_scope.dart';
import '../data/admin_cross_tenant_api.dart';
import '../data/fleet_api.dart';
import '../domain/fleet_models.dart';
import '../domain/fleet_status.dart';
import '../services/fleet_realtime_service.dart';
import 'fleet_vehicle_filters.dart';
import 'platform_company_filter.dart';

class FleetHubState {
  const FleetHubState({
    this.kpis = GpsFleetStatusKpis.empty,
    this.ops = FleetOpsDashboard.empty,
    this.locations = const [],
    this.filters = FleetVehicleFilters.empty,
    this.sort = FleetSortOption.status,
    this.search = '',
    this.isRefreshing = false,
    this.realtimeStatus = 'disconnected',
    this.lastFleetRefreshAt,
    this.lastGpsAt,
    this.loadError,
    this.liveFeedWarning,
  });

  final GpsFleetStatusKpis kpis;
  final FleetOpsDashboard ops;
  final List<FleetVehicleLocation> locations;
  final FleetVehicleFilters filters;

  /// List order chosen from "Sort: …" on the Fleet hub.
  final FleetSortOption sort;
  final String search;
  final bool isRefreshing;

  /// SignalR status: connected | reconnecting | disconnected | no_token
  final String realtimeStatus;

  /// When vehicles/KPI HTTP load last succeeded (not GPS freshness).
  final DateTime? lastFleetRefreshAt;

  /// Freshest GPS timestamp across fleet (SignalR or live poll).
  final DateTime? lastGpsAt;

  /// Set when vehicles (or all fleet APIs) fail to load.
  final String? loadError;

  /// Soft warning when live positions failed but vehicle list still loaded.
  final String? liveFeedWarning;

  /// Back-compat for KPI strip / live map highlighting.
  FleetStatusFilterOption get statusFilter => filters.status;

  int get liveVehicleCount => locations
      .where(
        (v) =>
            v.status == FleetTrackStatus.moving ||
            v.status == FleetTrackStatus.idle ||
            v.status == FleetTrackStatus.parked ||
            v.status == FleetTrackStatus.sos ||
            v.status == FleetTrackStatus.unknown,
      )
      .length;

  /// Filtered (status / ignition / signal / driver / alerts), searched
  /// (name, plate, driver, company, type) and sorted vehicle list.
  List<FleetVehicleLocation> get visible {
    final list = locations
        .where((v) => filters.matches(v) && matchesFleetSearch(v, search))
        .toList();
    return sortFleetVehicles(list, sort);
  }

  FleetHubState copyWith({
    GpsFleetStatusKpis? kpis,
    FleetOpsDashboard? ops,
    List<FleetVehicleLocation>? locations,
    FleetVehicleFilters? filters,
    FleetSortOption? sort,
    String? search,
    bool? isRefreshing,
    String? realtimeStatus,
    DateTime? lastFleetRefreshAt,
    DateTime? lastGpsAt,
    String? loadError,
    String? liveFeedWarning,
    bool clearLoadError = false,
    bool clearLiveFeedWarning = false,
  }) {
    return FleetHubState(
      kpis: kpis ?? this.kpis,
      ops: ops ?? this.ops,
      locations: locations ?? this.locations,
      filters: filters ?? this.filters,
      sort: sort ?? this.sort,
      search: search ?? this.search,
      isRefreshing: isRefreshing ?? this.isRefreshing,
      realtimeStatus: realtimeStatus ?? this.realtimeStatus,
      lastFleetRefreshAt: lastFleetRefreshAt ?? this.lastFleetRefreshAt,
      lastGpsAt: lastGpsAt ?? this.lastGpsAt,
      loadError: clearLoadError ? null : (loadError ?? this.loadError),
      liveFeedWarning: clearLiveFeedWarning
          ? null
          : (liveFeedWarning ?? this.liveFeedWarning),
    );
  }
}

final fleetHubProvider =
    AsyncNotifierProvider.autoDispose<FleetHubNotifier, FleetHubState>(
        FleetHubNotifier.new);

class FleetHubNotifier extends AutoDisposeAsyncNotifier<FleetHubState> {
  /// Account this notifier loads for (`tenantId:userId`); null when signed
  /// out. Loads started under one account never write state after a switch.
  String? _scope;

  StreamSubscription<GpsPosition>? _liveSub;
  StreamSubscription<String>? _statusSub;
  Timer? _pollTimer;
  Timer? _staleTimer;

  static const _fallbackPoll = Duration(seconds: 10);

  /// With SignalR up, how long without a position before the guard poll runs.
  static const _signalRQuietLimit = Duration(seconds: 45);

  /// How often cached rows are re-checked against the offline-stale window.
  static const _staleSweep = Duration(seconds: 30);

  /// SignalR positions are buffered (latest per vehicle) and applied in one
  /// state update per window, instead of one full rebuild + KPI pass + marker
  /// rebuild per message (~20/s for a 200-vehicle fleet).
  static const _liveFlushWindow = Duration(milliseconds: 750);
  final Map<int, GpsPosition> _pendingLive = {};
  Timer? _liveFlushTimer;

  void _flushLive() {
    _liveFlushTimer = null;
    final current = state.valueOrNull;
    if (current == null || _pendingLive.isEmpty) {
      _pendingLive.clear();
      return;
    }
    var locations = current.locations;
    DateTime? newest;
    for (final pos in _pendingLive.values) {
      locations = applyLiveUpdate(locations, pos);
      final t = pos.timestamp;
      if (newest == null || t.isAfter(newest)) newest = t;
    }
    _pendingLive.clear();
    state = AsyncData(
      current.copyWith(
        locations: locations,
        kpis: deriveFleetKpisFromLocations(
          locations,
          alertsToday: current.kpis.alertsToday,
        ),
        // A late packet from a long-offline tracker must not move the
        // fleet-wide "GPS … ago" backwards.
        lastGpsAt: _laterOf(current.lastGpsAt, newest),
        realtimeStatus: 'connected',
        clearLiveFeedWarning: true,
      ),
    );
  }

  @override
  Future<FleetHubState> build() async {
    final scope = ref.keepAliveForSession();
    _scope = scope;
    ref.onDispose(() {
      _scope = null;
      unawaited(_liveSub?.cancel());
      unawaited(_statusSub?.cancel());
      _pollTimer?.cancel();
      _liveFlushTimer?.cancel();
      _staleTimer?.cancel();
      _liveSub = null;
      _statusSub = null;
      _pollTimer = null;
      _liveFlushTimer = null;
      _staleTimer = null;
      _pendingLive.clear();
      unawaited(FleetRealtimeService.instance.disconnect());
    });
    if (scope == null) return const FleetHubState();
    // Back in the foreground: resync once and make sure realtime is up.
    ref.listen<bool>(appForegroundProvider, (prev, next) {
      if (next && prev == false) {
        unawaited(refreshQuiet());
        _startRealtime();
      }
    });
    // Rebuild roster when Super Admin company filter changes.
    ref.listen<int?>(platformCompanyFilterProvider, (prev, next) {
      if (prev == next) return;
      // Drop the old company's vehicles at once: refresh() keeps the rows on
      // screen when a load fails, and those must never be another company's.
      final current = state.valueOrNull;
      _pendingLive.clear();
      if (current != null) {
        state = AsyncData(
          FleetHubState(
            filters: current.filters,
            sort: current.sort,
            search: current.search,
            realtimeStatus: current.realtimeStatus,
            isRefreshing: true,
          ),
        );
      }
      unawaited(refresh());
    });
    int? company;
    FleetHubState hub;
    do {
      // The company can change while the first load runs: load again then.
      company = ref.read(platformCompanyFilterProvider);
      hub = await _load();
      if (scope != _scope) return const FleetHubState();
    } while (company != ref.read(platformCompanyFilterProvider));
    _startRealtime();
    // SignalR-first: HTTP poll starts only if hub is not connected after connect attempt.
    _syncPollWithRealtime(FleetRealtimeService.instance.currentStatus);
    // While SignalR is connected the poll is off, so a tracker that goes
    // silent would keep its last Online status (and wrong KPIs) forever.
    // Sweep cached rows so vehicles cross the offline threshold on time.
    _staleTimer?.cancel();
    _staleTimer = Timer.periodic(_staleSweep, (_) => _rederiveStaleStatuses());
    return hub.copyWith(
      realtimeStatus: FleetRealtimeService.instance.currentStatus,
    );
  }

  /// Re-derives statuses from cached telemetry; emits only on a real change.
  void _rederiveStaleStatuses() {
    final current = state.valueOrNull;
    if (current == null || current.locations.isEmpty) return;
    final next = rederiveStatuses(current.locations);
    if (identical(next, current.locations)) return;
    state = AsyncData(
      current.copyWith(
        locations: next,
        kpis: deriveFleetKpisFromLocations(
          next,
          alertsToday: current.kpis.alertsToday,
        ),
      ),
    );
  }

  static DateTime? _laterOf(DateTime? a, DateTime? b) {
    if (a == null) return b;
    if (b == null) return a;
    return b.isAfter(a) ? b : a;
  }

  DateTime? _freshestGps(List<FleetVehicleLocation> locations) {
    DateTime? best;
    for (final v in locations) {
      final t = v.lastUpdated;
      if (t == null) continue;
      if (best == null || t.isAfter(best)) best = t;
    }
    return best;
  }

  Future<FleetHubState> _load() async {
    if (_scope == null) {
      return const FleetHubState(loadError: 'Not signed in');
    }
    final api = ref.read(fleetApiProvider);
    GpsFleetStatusKpis apiKpis = GpsFleetStatusKpis.empty;
    FleetOpsDashboard ops = FleetOpsDashboard.empty;
    List<FleetVehicleLocation> locations = const [];
    String? loadError;
    String? liveFeedWarning;

    await Future.wait([
      () async {
        try {
          apiKpis = await api.getFleetStatusLocal();
        } catch (_) {}
      }(),
      () async {
        try {
          ops = await api.getOpsDashboard();
        } catch (_) {}
      }(),
      () async {
        try {
          final session = ref.read(fleetSessionProvider);
          if (session?.canCrossTenantVehicles == true) {
            // Platform Super Admin: cross-company admin vehicles API.
            final companyId = ref.read(platformCompanyFilterProvider);
            final admin = ref.read(adminCrossTenantApiProvider);
            // One answer holds at most 200 vehicles.
            const pageSize = 200;
            final rows = <FleetVehicleLocation>[];
            for (var page = 1; page <= 20; page++) {
              final next = await admin.getVehicles(
                companyId: companyId,
                page: page,
                pageSize: pageSize,
              );
              rows.addAll(next);
              if (next.length < pageSize) break;
            }
            locations = rows;
          } else {
            // Prefer /gps/live/fleet (GPS.View + data-scope) over Vehicles+live merge.
            locations = await api.getLiveFleet();
          }
        } catch (fleetErr) {
          try {
            // Fetch every page — a 300-vehicle fleet would otherwise drop
            // the tail of both lists on every fallback refetch.
            final vehicles = await api.getAllVehicles();
            final live = await api.getAllLivePositions();
            locations = mergeVehiclesWithLive(vehicles: vehicles, live: live);
            liveFeedWarning =
                'Using legacy fleet join (live/fleet unavailable: ${ErrorHandler.message(fleetErr)})';
          } catch (e) {
            loadError = ErrorHandler.message(e);
          }
        }
      }(),
    ]);

    // Prefer counts derived from the same rows the list renders.
    // If the live roster failed/empty but fleet-status-local succeeded, show API KPIs.
    final kpis = locations.isEmpty && apiKpis.totalVehicles > 0
        ? apiKpis
        : deriveFleetKpisFromLocations(
            locations,
            alertsToday: apiKpis.alertsToday,
          );
    final now = DateTime.now();
    return FleetHubState(
      kpis: kpis,
      ops: ops,
      locations: locations,
      loadError: loadError,
      liveFeedWarning: liveFeedWarning,
      lastFleetRefreshAt: now,
      lastGpsAt: _freshestGps(locations),
    );
  }

  void _startRealtime() {
    final scope = _scope;
    if (scope == null) return;
    unawaited(FleetRealtimeService.instance.connect(identity: scope));
    unawaited(_liveSub?.cancel());
    _liveSub = FleetRealtimeService.instance.locationUpdates.listen((pos) {
      _pendingLive[pos.vehicleId] = pos;
      _liveFlushTimer ??= Timer(_liveFlushWindow, _flushLive);
    });
    unawaited(_statusSub?.cancel());
    _statusSub =
        FleetRealtimeService.instance.connectionStatus.listen((status) {
      final current = state.valueOrNull;
      if (current != null) {
        state = AsyncData(current.copyWith(realtimeStatus: status));
      }
      _syncPollWithRealtime(status);
      if (status == 'connected') {
        // One quiet resync after reconnect, then SignalR-only — but skip it
        // when the fleet was just loaded (initial connect), so startup does
        // not fetch the whole fleet twice.
        final last = state.valueOrNull?.lastFleetRefreshAt;
        final justLoaded = last != null &&
            DateTime.now().difference(last) < const Duration(seconds: 30);
        if (!justLoaded) unawaited(refreshQuiet());
      }
    });
  }

  void _syncPollWithRealtime(String status) {
    // A guard timer always runs. Polls every tick while SignalR is down;
    // while it is up it polls only when no position has arrived for a while —
    // a silent hub (missed group join, server restart, backend idle) used to
    // leave the map frozen until the user pressed refresh.
    if (_pollTimer != null) return;
    _pollTimer = Timer.periodic(_fallbackPoll, (_) {
      // No background polling: on Android the GPS foreground service keeps
      // the process (and this timer) alive with the screen off.
      if (!ref.read(appForegroundProvider)) return;
      if (FleetRealtimeService.instance.isConnected) {
        final lastSignalR = FleetRealtimeService.instance.lastLocationAt;
        if (lastSignalR != null &&
            DateTime.now().difference(lastSignalR) < _signalRQuietLimit) {
          return;
        }
      }
      unawaited(refreshQuiet());
    });
  }

  /// [hub] with the list settings already chosen on screen. When the vehicles
  /// could not be loaded, the ones on screen stay (with their real ages)
  /// instead of the list going empty on one lost request.
  FleetHubState _applied(FleetHubState hub, FleetHubState? current) {
    final keepRows = hub.loadError != null &&
        current != null &&
        current.locations.isNotEmpty;
    final rows = keepRows ? rederiveStatuses(current.locations) : hub.locations;
    return hub.copyWith(
      locations: rows,
      kpis: keepRows
          ? deriveFleetKpisFromLocations(
              rows,
              alertsToday: current.kpis.alertsToday,
            )
          : null,
      lastFleetRefreshAt: keepRows ? current.lastFleetRefreshAt : null,
      lastGpsAt: keepRows ? current.lastGpsAt : null,
      filters: current?.filters,
      sort: current?.sort,
      search: current?.search,
      isRefreshing: false,
      realtimeStatus: FleetRealtimeService.instance.currentStatus,
    );
  }

  /// True when the company was switched after a load for [company] started.
  /// The switch starts its own load, so the older answer is thrown away.
  bool _companyChanged(int? company) =>
      ref.read(platformCompanyFilterProvider) != company;

  Future<void> refresh() async {
    final scope = _scope;
    if (scope == null) return;
    final company = ref.read(platformCompanyFilterProvider);
    final previous = state.valueOrNull;
    if (previous != null) {
      state = AsyncData(previous.copyWith(isRefreshing: true));
    }
    try {
      final hub = await _load();
      if (scope != _scope || _companyChanged(company)) return;
      state = AsyncData(_applied(hub, state.valueOrNull));
      _startRealtime();
    } catch (e, st) {
      if (scope != _scope || _companyChanged(company)) return;
      if (previous != null) {
        state = AsyncData(previous.copyWith(isRefreshing: false));
      } else {
        state = AsyncError(e, st);
      }
    }
  }

  Future<void> refreshQuiet() async {
    final scope = _scope;
    if (scope == null) return;
    final company = ref.read(platformCompanyFilterProvider);
    try {
      final hub = await _load();
      if (scope != _scope || _companyChanged(company)) return;
      state = AsyncData(_applied(hub, state.valueOrNull));
    } catch (_) {}
  }

  /// KPI strip shortcut — tap again on the same status clears status filter.
  void setStatusFilter(FleetStatusFilterOption option) {
    final current = state.valueOrNull;
    if (current == null) return;
    final next =
        current.filters.status == option ? FleetStatusFilterOption.all : option;
    state = AsyncData(
      current.copyWith(filters: current.filters.copyWith(status: next)),
    );
  }

  /// Apply an absolute status filter (e.g. deep-link from dashboard KPIs).
  void applyStatusFilter(FleetStatusFilterOption option) {
    final current = state.valueOrNull;
    if (current == null) return;
    state = AsyncData(
      current.copyWith(filters: current.filters.copyWith(status: option)),
    );
  }

  void setFilters(FleetVehicleFilters filters) {
    final current = state.valueOrNull;
    if (current == null) return;
    state = AsyncData(current.copyWith(filters: filters));
  }

  void clearFilters() {
    final current = state.valueOrNull;
    if (current == null) return;
    state = AsyncData(current.copyWith(filters: FleetVehicleFilters.empty));
  }

  void setSort(FleetSortOption sort) {
    final current = state.valueOrNull;
    if (current == null) return;
    state = AsyncData(current.copyWith(sort: sort));
  }

  void setSearch(String q) {
    final current = state.valueOrNull;
    if (current == null) return;
    state = AsyncData(current.copyWith(search: q));
  }
}

final vehicleDetailProvider =
    FutureProvider.autoDispose.family<VehicleDetail, int>((ref, id) {
  if (ref.keepAliveForSessionFor(kDetailCacheTtl) == null) {
    return Future.error(StateError('Not signed in'));
  }
  return ref.read(fleetApiProvider).getVehicle(id);
});
