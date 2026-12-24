import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../attendance/data/attendance_api.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/data/session_scope.dart';
import '../../auth/domain/auth_models.dart';
import '../../fleet/presentation/platform_company_filter.dart';
import '../data/drivers_api.dart';
import '../domain/driver_models.dart';
import '../domain/owner_driver_rows.dart';

class OwnerDriversState {
  const OwnerDriversState({
    this.drivers = const [],
    this.duty,
    this.complete = false,
    this.failed = false,
    this.needsCompany = false,
  });

  final List<DriverListItem> drivers;

  /// See [dutyByDriver]. Null: not known.
  final Map<int, bool>? duty;

  /// Every page has been read once. Until then a driver who is not in
  /// [drivers] may still be on the way.
  final bool complete;

  /// The last load failed; [drivers] are the older ones.
  final bool failed;

  /// Platform admin looking at all companies together: the server would
  /// answer with one company's drivers only.
  final bool needsCompany;
}

final ownerDriversProvider =
    NotifierProvider.autoDispose<OwnerDriversNotifier, OwnerDriversState>(
        OwnerDriversNotifier.new);

/// All drivers of the company with today's clock-ins, kept for the session.
class OwnerDriversNotifier extends AutoDisposeNotifier<OwnerDriversState> {
  static const _pageSize = 100;
  static const _maxPages = 20;

  /// Stands for the account and company of the current rows. An answer that
  /// arrives under another one is thrown away. Null: nothing to load.
  Object? _owner;
  Future<void>? _running;

  @override
  OwnerDriversState build() {
    final scope = ref.keepAliveForSession();
    final session = ref.read(fleetSessionProvider);
    ref.onDispose(() => _owner = null);
    _running = null;
    if (scope == null ||
        session == null ||
        !session.hasPermission(FleetPermissions.driverView)) {
      return const OwnerDriversState(failed: true);
    }
    // Watched: another company starts again from an empty list.
    if (session.canCrossTenantVehicles &&
        ref.watch(platformCompanyFilterProvider) == null) {
      return const OwnerDriversState(needsCompany: true);
    }
    final owner = _owner = Object();
    // Not during build: the first state must exist before a load writes one.
    scheduleMicrotask(() {
      if (_owner == owner) unawaited(refresh());
    });
    return const OwnerDriversState();
  }

  /// Loads everything again; the rows on screen stay until it is done.
  Future<void> refresh() {
    final owner = _owner;
    if (owner == null) return Future.value();
    return _running ??= _load(owner).whenComplete(() {
      if (_owner == owner) _running = null;
    });
  }

  Future<void> _load(Object owner) async {
    final old = state;
    if (old.failed) {
      state = OwnerDriversState(
        drivers: old.drivers,
        duty: old.duty,
        complete: old.complete,
      );
    }
    final clockIns = _clockIns();
    final all = <int, DriverListItem>{};
    try {
      // No total comes with a page, and the server may send fewer rows than
      // asked for: the end is a page with nothing new.
      for (var page = 1; page <= _maxPages; page++) {
        final rows = await ref
            .read(driversApiProvider)
            .list(page: page, pageSize: _pageSize);
        if (_owner != owner) return;
        final before = all.length;
        for (final d in rows) {
          all.putIfAbsent(d.id, () => d);
        }
        if (all.length == before) break;
        if (!old.complete && all.length > state.drivers.length) {
          state = OwnerDriversState(drivers: all.values.toList());
        }
      }
    } catch (_) {
      if (_owner != owner) return;
      state = OwnerDriversState(
        drivers: state.drivers,
        duty: old.duty,
        complete: old.complete,
        failed: true,
      );
      return;
    }
    final duty = await clockIns;
    if (_owner != owner) return;
    state = OwnerDriversState(
      drivers: all.values.toList(),
      duty: duty,
      complete: true,
    );
  }

  /// Needs Driver.View, like the list. A failure only means that nobody is
  /// shown as on or off duty.
  Future<Map<int, bool>?> _clockIns() async {
    try {
      // No date: "today" is then the server's own day, the one it files a
      // clock-in under.
      final rows = await ref.read(attendanceApiProvider).getTeamAttendance();
      return dutyByDriver(rows);
    } catch (_) {
      return null;
    }
  }
}
