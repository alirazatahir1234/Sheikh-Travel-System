import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/errors/app_exception.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/providers/app_lifecycle_provider.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/data/session_scope.dart';
import '../../auth/domain/auth_models.dart';
import '../../compliance/data/compliance_api.dart';
import '../../compliance/domain/compliance_models.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/platform_company_filter.dart';
import '../../guardian_ai/data/theft_alerts_api.dart';
import '../../maintenance/data/maintenance_api.dart';
import '../../maintenance/domain/maintenance_models.dart';
import '../../notifications/services/notifications_realtime_service.dart';
import '../../sos_dispatch/data/sos_dispatch_api.dart';
import '../../sos_dispatch/domain/sos_event.dart';
import '../../sos_dispatch/presentation/sos_dispatch_screen.dart';
import '../data/gps_alerts_api.dart';
import '../domain/gps_alert_models.dart';
import '../domain/owner_inbox.dart';

class OwnerInboxState {
  const OwnerInboxState({
    this.cards = const [],
    this.loading = false,
    this.failed = const {},
    this.more = false,
    this.needsCompany = false,
    this.seesAlerts = true,
  });

  final List<InboxCard> cards;

  /// Nothing has been checked yet: show grey cards, not "All is well".
  final bool loading;

  /// Parts that could not be checked just now. Their last known cards stay.
  final Set<InboxSource> failed;

  /// There are more alerts than the app reads; the number gets a "+".
  final bool more;

  /// Platform admin looking at all companies together.
  final bool needsCompany;

  /// This account may see alerts and SOS at all.
  final bool seesAlerts;

  int get count => cards.length;
  String get countLabel => more ? '$count+' : '$count';

  /// Only when every part was checked and nothing is waiting.
  bool get allWell =>
      !loading &&
      !needsCompany &&
      seesAlerts &&
      !more &&
      failed.isEmpty &&
      cards.isEmpty;
}

enum DoneResult { saved, undone, failed }

final ownerInboxProvider =
    NotifierProvider.autoDispose<OwnerInboxNotifier, OwnerInboxState>(
        OwnerInboxNotifier.new);

/// Loads everything that can need the owner and keeps it fresh: on each
/// realtime message, when the app comes back to the front, and every 25 s
/// while it is in front.
class OwnerInboxNotifier extends AutoDisposeNotifier<OwnerInboxState> {
  static const _tick = Duration(seconds: 25);
  static const undoTime = Duration(seconds: 5);

  /// Saved a moment later than Undo goes away: the bar needs time to slide in
  /// and out, and a tap on it must never come too late.
  static const _saveAfter = Duration(seconds: 6);

  /// Service and papers change by the day, not by the second.
  static const _slowEvery = Duration(minutes: 10);

  /// Less urgent alerts and Guardian: every fourth tick, and on any message.
  static const _mediumTicks = 4;

  static const _pageSize = 200;
  static const _maxPages = 5;

  /// Account and company the loaded rows belong to. An answer that arrives
  /// under another key is thrown away.
  String? _key;
  FleetSession? _session;
  int _ticks = 0;
  DateTime? _slowAt;
  bool _busy = false;
  bool _again = false;
  Completer<void>? _running;

  // Last good rows of each part.
  List<SosEvent> _sos = const [];
  final Map<String, List<GpsAlertEvent>> _alerts = {};
  final Set<String> _fullLists = {};
  List<TheftAlert> _thefts = const [];
  MaintenanceDashboard? _service;
  List<ComplianceDocument> _papers = const [];
  List<FleetVehicleLocation> _fleet = const [];

  /// Calls that failed last time, by name, with the part they belong to.
  final Map<String, InboxSource> _failed = {};
  bool _checked = false;
  bool _fleetReady = false;

  /// Closed here: hidden at once and kept hidden, so an answer that was
  /// already on its way cannot bring the card back.
  final Set<int> _closedAlerts = {};
  final Set<int> _closedSos = {};

  /// Cards waiting for the Undo time to pass.
  final Map<String, _Pending> _pending = {};

  @override
  OwnerInboxState build() {
    final scope = ref.keepAliveForSession();
    _session = ref.read(fleetSessionProvider);
    final session = _session;
    ref.onDispose(() {
      _key = null;
      _dropPending();
    });
    _clear();
    if (scope == null || session == null || !session.isOwnerTracking) {
      _key = null;
      return const OwnerInboxState();
    }
    final platform = session.canCrossTenantVehicles;
    _key = _keyFor(scope, platform);

    if (platform) {
      ref.listen<int?>(platformCompanyFilterProvider, (prev, next) {
        if (prev == next) return;
        _dropPending();
        _clear();
        _key = _keyFor(scope, true);
        state = _snapshot();
        unawaited(refresh());
      });
    }
    ref.listen<bool>(appForegroundProvider, (prev, next) {
      if (next && prev == false) unawaited(_load(medium: true));
      // Leaving the app ends the Undo time: save now, or the tap is lost.
      if (!next) _pending.values.toList().forEach((p) => p.commit());
    });
    if (_can(FleetPermissions.gpsView)) {
      ref.listen<AsyncValue<FleetHubState>>(
        fleetHubProvider,
        (_, next) {
          final hub = next.valueOrNull;
          if (hub == null) {
            if (next.hasError) _failed['fleet'] = InboxSource.vehicles;
          } else {
            _fleet = hub.locations;
            _fleetReady = !hub.isRefreshing || hub.locations.isNotEmpty;
            if (hub.loadError != null) {
              _failed['fleet'] = InboxSource.vehicles;
            } else {
              _failed.remove('fleet');
            }
          }
          if (_checked) state = _snapshot();
        },
        fireImmediately: true,
      );
    }
    final messages = NotificationsRealtimeService.instance.updates
        .listen((_) => unawaited(_load(medium: true)));
    final timer = Timer.periodic(_tick, (_) {
      if (!ref.read(appForegroundProvider)) return;
      _ticks++;
      unawaited(_load(medium: _ticks % _mediumTicks == 0));
    });
    ref.onDispose(() {
      unawaited(messages.cancel());
      timer.cancel();
    });
    // Not during build: the first state must exist before a load writes one.
    scheduleMicrotask(() {
      if (_key != null) unawaited(refresh());
    });
    return _snapshot();
  }

  String _keyFor(String scope, bool platform) =>
      '$scope:${platform ? ref.read(platformCompanyFilterProvider) : ''}';

  bool get _needsCompany =>
      (_session?.canCrossTenantVehicles ?? false) &&
      ref.read(platformCompanyFilterProvider) == null;

  bool _can(String permission) => _session?.hasPermission(permission) ?? false;

  void _clear() {
    _sos = const [];
    _alerts.clear();
    _fullLists.clear();
    _thefts = const [];
    _service = null;
    _papers = const [];
    _fleet = const [];
    _failed.clear();
    _checked = false;
    _fleetReady = false;
    _slowAt = null;
  }

  OwnerInboxState _snapshot() {
    if (_needsCompany) return const OwnerInboxState(needsCompany: true);
    final cards = buildInbox(
      InboxRows(
        sos: [
          for (final e in _sos)
            if (!_closedSos.contains(e.id)) e,
        ],
        alerts: [
          for (final list in _alerts.values)
            for (final e in list)
              if (!_closedAlerts.contains(e.id)) e,
        ],
        thefts: _thefts,
        fleet: _fleet,
        services: _service?.upcomingServices ?? const [],
        overdueServices: _service?.kpis.overdueServices ?? 0,
        papers: _papers,
      ),
    );
    return OwnerInboxState(
      cards: cards,
      loading: !_checked,
      failed: _failed.values.toSet(),
      more: _fullLists.isNotEmpty,
      seesAlerts: _can(FleetPermissions.gpsAlertView),
    );
  }

  /// Checks everything again, service and papers included.
  Future<void> refresh() => _load(medium: true, slow: true);

  Future<void> _load({bool medium = false, bool slow = false}) async {
    if (_key == null || _needsCompany) return;
    if (_busy) {
      // One more full round after this one, instead of loads side by side.
      _again = true;
      return _running?.future;
    }
    _busy = true;
    final running = _running = Completer<void>();
    try {
      var all = medium;
      var slowToo = slow;
      do {
        _again = false;
        await _loadOnce(medium: all, slow: slowToo);
        all = true;
        slowToo = _slowAt == null;
      } while (_again && _key != null && !_needsCompany);
    } finally {
      _busy = false;
      running.complete();
    }
  }

  Future<void> _loadOnce({required bool medium, required bool slow}) async {
    final key = _key!;
    final alertsApi = ref.read(gpsAlertsApiProvider);
    final now = DateTime.now();
    final slowDue =
        slow || _slowAt == null || now.difference(_slowAt!) >= _slowEvery;
    if (slowDue) _slowAt = now;

    /// Runs one call; writes its result only if the account and company are
    /// still the same. On failure the last good rows stay.
    Future<void> part<T>(
      String name,
      InboxSource source,
      Future<T> Function() call,
      void Function(T) save,
    ) async {
      try {
        final value = await call();
        if (_key != key) return;
        save(value);
        _failed.remove(name);
      } catch (e) {
        if (_key != key) return;
        // Not part of this company's plan. SOS and alerts are never left out
        // quietly.
        final error = e is DioException ? ErrorHandler.fromDio(e) : e;
        final off = error is ForbiddenException &&
            source != InboxSource.sos &&
            source != InboxSource.alerts;
        off ? _failed.remove(name) : _failed[name] = source;
      }
    }

    Future<void> alerts(
      String name,
      InboxSource source,
      Future<List<GpsAlertEvent>> Function(int page) page,
    ) =>
        part(name, source, () => _allPages(page), (r) {
          _alerts[name] = r.$1;
          r.$2 ? _fullLists.add(name) : _fullLists.remove(name);
        });

    final canAlerts = _can(FleetPermissions.gpsAlertView);
    await Future.wait([
      if (canAlerts) ...[
        part(
          'calls',
          InboxSource.sos,
          () => ref.read(sosDispatchApiProvider).events(open: true),
          (List<SosEvent> v) => _sos = v,
        ),
        // No status and no "unacknowledged only" on the serious ones: an SOS
        // somebody has only acknowledged is still open. See [buildInbox].
        alerts(
          'sos',
          InboxSource.sos,
          (p) => alertsApi.listEvents(
            eventType: 'sos',
            datePreset: 'last30',
            page: p,
            pageSize: _pageSize,
          ),
        ),
        alerts(
          'critical',
          InboxSource.alerts,
          (p) => alertsApi.listEvents(
            severity: 'critical',
            datePreset: 'last30',
            page: p,
            pageSize: _pageSize,
          ),
        ),
        alerts(
          'high',
          InboxSource.alerts,
          (p) => alertsApi.listEvents(
            severity: 'high',
            datePreset: 'last7',
            unacknowledgedOnly: true,
            page: p,
            pageSize: _pageSize,
          ),
        ),
        if (medium) ...[
          // Serious, but the server files both under "medium".
          for (final type in const ['tow', 'tamper'])
            alerts(
              type,
              InboxSource.alerts,
              (p) => alertsApi.listEvents(
                eventType: type,
                datePreset: 'last30',
                page: p,
                pageSize: _pageSize,
              ),
            ),
          alerts(
            'battery',
            InboxSource.alerts,
            (p) => alertsApi.listEvents(
              eventType: 'low_battery',
              datePreset: 'last7',
              unacknowledgedOnly: true,
              page: p,
              pageSize: _pageSize,
            ),
          ),
        ],
      ],
      if (medium && _can(FleetPermissions.guardianView))
        part(
          'theft',
          InboxSource.security,
          () => ref.read(theftAlertsApiProvider).active(),
          (List<TheftAlert> v) => _thefts = v,
        ),
      if (slowDue && _can(FleetPermissions.maintenanceView))
        part(
          'service',
          InboxSource.service,
          () => ref.read(maintenanceApiProvider).getDashboard(),
          (MaintenanceDashboard v) => _service = v,
        ),
      if (slowDue && _can(FleetPermissions.vehicleView))
        part(
          'papers',
          InboxSource.papers,
          () => ref.read(complianceApiProvider).list(),
          (List<ComplianceDocument> v) => _papers = v,
        ),
      if (!_checked && _can(FleetPermissions.gpsView)) _firstFleet(),
    ]);
    if (_key != key) return;
    // Try the slow parts again on the next tick when one of them failed.
    if (_failed.containsKey('service') || _failed.containsKey('papers')) {
      _slowAt = null;
    }
    _checked = true;
    state = _snapshot();
  }

  /// The first answer waits for the vehicles too, or the number would start
  /// low and jump.
  Future<void> _firstFleet() async {
    if (_fleetReady) return;
    try {
      await ref.read(fleetHubProvider.future);
    } catch (_) {
      // Reported through the fleetHubProvider listener.
    }
  }

  /// All pages of a list, up to [_maxPages]; true when there are more.
  static Future<(List<GpsAlertEvent>, bool)> _allPages(
    Future<List<GpsAlertEvent>> Function(int page) load,
  ) async {
    final all = <GpsAlertEvent>[];
    for (var page = 1; page <= _maxPages; page++) {
      final rows = await load(page);
      all.addAll(rows);
      if (rows.length < _pageSize) return (all, false);
    }
    return (all, true);
  }

  /// With the ids: a new event of the same group during the Undo time makes a
  /// new card, which must not share the old one's timer.
  static String _pendingId(InboxCard card) =>
      '${card.key}#${card.alertIds.join(',')}';

  bool canFinish(InboxCard card) => switch (card.done) {
        InboxDone.resolve => _can(FleetPermissions.gpsAlertResolve),
        InboxDone.acknowledge => _can(FleetPermissions.gpsAlertAcknowledge),
        InboxDone.none => false,
      };

  /// Resolves every open row of [card]. False when any of them failed; those
  /// stay on the list.
  Future<bool> resolve(InboxCard card) async {
    final key = _key;
    if (key == null || !canFinish(card)) return false;
    var ok = true;
    Future<void> each(int id, Set<int> closed, Future<void> Function() call) =>
        call().then((_) {
          closed.add(id);
        }).catchError((Object _) {
          ok = false;
        });
    await Future.wait([
      for (final id in card.sosIds)
        each(
          id,
          _closedSos,
          () => ref.read(sosDispatchApiProvider).resolve(id),
        ),
      for (final id in card.alertIds)
        each(
          id,
          _closedAlerts,
          () => ref.read(gpsAlertsApiProvider).resolve(id),
        ),
    ]);
    if (_key != key) return ok;
    ref
      ..invalidate(sosEventsProvider)
      ..invalidate(trackerSosProvider)
      ..invalidate(ownerDoneProvider);
    state = _snapshot();
    unawaited(_load(medium: true));
    return ok;
  }

  /// Hides [card] now and saves it when [undoTime] is over. Completes when saved,
  /// undone or failed (the card is back then).
  Future<DoneResult> acknowledge(InboxCard card) {
    if (_key == null || !canFinish(card)) {
      return Future.value(DoneResult.failed);
    }
    final id = _pendingId(card);
    final running = _pending[id];
    if (running != null) return running.result.future;
    final pending = _Pending(() => _saveAcknowledged(card));
    _pending[id] = pending;
    _closedAlerts.addAll(card.alertIds);
    state = _snapshot();
    pending.timer = Timer(_saveAfter, pending.commit);
    return pending.result.future;
  }

  void undo(InboxCard card) {
    final pending = _pending.remove(_pendingId(card));
    if (pending == null) return; // already saved
    pending.timer?.cancel();
    _closedAlerts.removeAll(card.alertIds);
    pending.result.complete(DoneResult.undone);
    state = _snapshot();
  }

  Future<void> _saveAcknowledged(InboxCard card) async {
    final pending = _pending.remove(_pendingId(card));
    if (pending == null) return;
    final key = _key;
    var result = DoneResult.saved;
    try {
      await ref.read(gpsAlertsApiProvider).bulkAcknowledge(card.alertIds);
    } catch (_) {
      result = DoneResult.failed;
    }
    if (_key == key && key != null) {
      if (result == DoneResult.failed) _closedAlerts.removeAll(card.alertIds);
      ref.invalidate(ownerDoneProvider);
      state = _snapshot();
    }
    pending.result.complete(result);
  }

  /// Sign-out or company switch: nothing is saved under another account.
  void _dropPending() {
    for (final p in _pending.values) {
      p.timer?.cancel();
      p.result.complete(DoneResult.undone);
    }
    _pending.clear();
    _closedAlerts.clear();
    _closedSos.clear();
  }
}

class _Pending {
  _Pending(this._save);

  final Future<void> Function() _save;
  final result = Completer<DoneResult>();
  Timer? timer;

  void commit() {
    timer?.cancel();
    unawaited(_save());
  }
}

const _doneListSize = 100;

/// Rebuilds the lists below when the account or company changes. Null: signed
/// out, or a platform admin without a chosen company.
FleetSession? _alertsSession(Ref ref) {
  if (ref.watch(sessionScopeKeyProvider) == null) return null;
  final session = ref.read(fleetSessionProvider);
  if (session == null ||
      !session.hasPermission(FleetPermissions.gpsAlertView)) {
    return null;
  }
  if (session.canCrossTenantVehicles &&
      ref.watch(platformCompanyFilterProvider) == null) {
    return null;
  }
  return session;
}

/// Alerts dealt with in the last 30 days (newest 100 of each sort).
final ownerDoneProvider =
    FutureProvider.autoDispose<List<InboxCard>>((ref) async {
  if (_alertsSession(ref) == null) return const [];
  final api = ref.read(gpsAlertsApiProvider);
  final (sos, resolved, seen) = await (
    ref.read(sosDispatchApiProvider).events(open: false),
    api.listEvents(
      status: 'resolved',
      datePreset: 'last30',
      page: 1,
      pageSize: _doneListSize,
    ),
    api.listEvents(
      status: 'acknowledged',
      datePreset: 'last30',
      page: 1,
      pageSize: _doneListSize,
    ),
  ).wait;
  return buildDoneCards(
    sos: sos,
    alerts: [...resolved, ...seen],
    fleet: ref.read(fleetHubProvider).valueOrNull?.locations ?? const [],
  );
});

/// Engine switched on or off today, one card per vehicle. Shown under the
/// to-do list on Alerts and never counted.
final ownerEngineTodayProvider =
    FutureProvider.autoDispose<List<InboxCard>>((ref) async {
  if (_alertsSession(ref) == null) return const [];
  final api = ref.read(gpsAlertsApiProvider);
  Future<List<GpsAlertEvent>> today(String type) => api.listEvents(
        eventType: type,
        datePreset: 'today',
        page: 1,
        pageSize: 200,
      );
  final (on, off) = await (today('ignition_on'), today('ignition_off')).wait;
  return buildEngineCards([...on, ...off]);
});
