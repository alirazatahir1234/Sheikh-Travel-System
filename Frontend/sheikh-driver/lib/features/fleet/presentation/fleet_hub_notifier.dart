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

  List<FleetVehicleLocation> get visible {
    var list = locations.where(filters.matches).toList();
    final q = search.trim().toLowerCase();
    if (q.isNotEmpty) {
      list = list
          .where(
            (v) =>
                v.vehicleName.toLowerCase().contains(q) ||
                v.registrationNumber.toLowerCase().contains(q) ||
                (v.driverName?.toLowerCase().contains(q) ?? false),
          )
          .toList();
    }
    return list;
  }

  FleetHubState copyWith({
    GpsFleetStatusKpis? kpis,
    FleetOpsDashboard? ops,
    List<FleetVehicleLocation>? locations,
    FleetVehicleFilters? filters,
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

  static const _fallbackPoll = Duration(seconds: 10);

  /// SignalR positions are buffered (latest per vehicle) and applied in one
  /// state update per window, instead of one full rebuild + KPI pass + marker
  /// rebuild per message (~20/s for a 200-vehicle fleet).
  static const _liveFlushWindow = Duration(milliseconds: 750);

  /// How often statuses are re-derived from report age (SG-04).
  static const _reageEvery = Duration(seconds: 30);
  Timer? _reageTimer;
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
        lastGpsAt: newest,
        realtimeStatus: FleetRealtimeService.instance.currentStatus,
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
      _reageTimer?.cancel();
      _liveSub = null;
      _statusSub = null;
      _pollTimer = null;
      _liveFlushTimer = null;
      _reageTimer = null;
      _pendingLive.clear();
      unawaited(FleetRealtimeService.instance.disconnect());
    });
    if (scope == null) return const FleetHubState();
    // Back in the foreground: resync once and make sure realtime is up.
    // In the background the live feed stops (M070): the GPS foreground
    // service keeps the process alive, and nobody is looking at the fleet.
    ref.listen<bool>(appForegroundProvider, (prev, next) {
      if (next && prev == false) {
        unawaited(refreshQuiet());
        _startRealtime();
      } else if (!next && prev == true) {
        _pauseRealtime();
      }
    });
    _reageTimer ??= Timer.periodic(_reageEvery, (_) => _reage());
    // Rebuild roster when Super Admin company filter changes.
    ref.listen<int?>(platformCompanyFilterProvider, (prev, next) {
      if (prev == next) return;
      unawaited(refresh());
    });
    final hub = await _load();
    if (scope != _scope) return const FleetHubState();
    _startRealtime();
    // SignalR-first: HTTP poll starts only if hub is not connected after connect attempt.
    _syncPollWithRealtime(FleetRealtimeService.instance.currentStatus);
    return hub.copyWith(
      realtimeStatus: FleetRealtimeService.instance.currentStatus,
    );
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
            locations = await ref
                .read(adminCrossTenantApiProvider)
                .getVehicles(companyId: companyId);
          } else {
            // Prefer /gps/live/fleet (GPS.View + data-scope) over Vehicles+live merge.
            locations = await api.getLiveFleet();
          }
        } catch (fleetErr) {
          try {
            final vehicles = await api.getVehicles();
            final live = await api.getLivePositions(pageSize: 500);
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

  /// App in the background: stop the live feed and its flush timer.
  void _pauseRealtime() {
    unawaited(_liveSub?.cancel());
    _liveSub = null;
    unawaited(_statusSub?.cancel());
    _statusSub = null;
    _liveFlushTimer?.cancel();
    _liveFlushTimer = null;
    _pendingLive.clear();
    unawaited(FleetRealtimeService.instance.disconnect());
  }

  /// SG-04: re-derive statuses from report age, so a silent tracker turns
  /// Unknown / Offline even while SignalR is connected and nothing polls.
  void _reage() {
    if (!ref.read(appForegroundProvider)) return;
    final current = state.valueOrNull;
    if (current == null) return;
    final locations = reageFleetLocations(current.locations);
    if (identical(locations, current.locations)) return;
    state = AsyncData(
      current.copyWith(
        locations: locations,
        kpis: deriveFleetKpisFromLocations(
          locations,
          alertsToday: current.kpis.alertsToday,
        ),
      ),
    );
  }

  /// SignalR only feeds this list when the dispatcher group was joined and
  /// the group is the one whose vehicles are shown. A Super Admin viewing
  /// companies through the cross-tenant API joins only their own tenant's
  /// group, so that view always keeps the HTTP poll.
  bool _realtimeCoversList(String status) {
    if (status != 'connected') return false;
    final session = ref.read(fleetSessionProvider);
    return session?.canCrossTenantVehicles != true;
  }

  void _syncPollWithRealtime(String status) {
    final needPoll = !_realtimeCoversList(status);
    if (!needPoll) {
      _pollTimer?.cancel();
      _pollTimer = null;
      return;
    }
    if (_pollTimer != null) return;
    _pollTimer = Timer.periodic(_fallbackPoll, (_) {
      // No background polling: on Android the GPS foreground service keeps
      // the process (and this timer) alive with the screen off.
      if (!ref.read(appForegroundProvider)) return;
      unawaited(refreshQuiet());
    });
  }

  Future<void> refresh() async {
    final scope = _scope;
    if (scope == null) return;
    final previous = state.valueOrNull;
    if (previous != null) {
      state = AsyncData(previous.copyWith(isRefreshing: true));
    }
    try {
      final hub = await _load();
      if (scope != _scope) return;
      final current = state.valueOrNull;
      state = AsyncData(
        hub.copyWith(
          filters: current?.filters,
          search: current?.search,
          isRefreshing: false,
          realtimeStatus: FleetRealtimeService.instance.currentStatus,
          clearLoadError: hub.loadError == null,
          loadError: hub.loadError,
          clearLiveFeedWarning: hub.liveFeedWarning == null,
          liveFeedWarning: hub.liveFeedWarning,
        ),
      );
      _startRealtime();
    } catch (e, st) {
      if (scope != _scope) return;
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
    try {
      final hub = await _load();
      if (scope != _scope) return;
      final current = state.valueOrNull;
      state = AsyncData(
        hub.copyWith(
          filters: current?.filters,
          search: current?.search,
          isRefreshing: false,
          realtimeStatus: FleetRealtimeService.instance.currentStatus,
          clearLoadError: hub.loadError == null,
          loadError: hub.loadError,
          clearLiveFeedWarning: hub.liveFeedWarning == null,
          liveFeedWarning: hub.liveFeedWarning,
        ),
      );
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
