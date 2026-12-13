import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/providers/app_lifecycle_provider.dart';
import '../../auth/data/auth_repository.dart';
import '../../fleet/presentation/platform_company_filter.dart';
import '../data/dashboard_api.dart';
import '../domain/dashboard_models.dart';
import '../domain/dashboard_role.dart';
import '../../auth/data/session_scope.dart';

final dashboardProvider =
    AsyncNotifierProvider.autoDispose<DashboardNotifier, RoleDashboardData>(
        DashboardNotifier.new);

class DashboardNotifier extends AutoDisposeAsyncNotifier<RoleDashboardData> {
  @override
  Future<RoleDashboardData> build() {
    ref.keepAliveForSession();
    // Re-fetch whenever auth session changes (staff ↔ driver, login/logout).
    final session = ref.watch(fleetSessionProvider);
    if (session == null) {
      return Future.value(
        const RoleDashboardData(
          role: DashboardRole.driver,
          displayName: '',
          widgets: [],
          quickActions: [],
        ),
      );
    }
    // Super Admin switched company in the dashboard dropdown: reload for it
    // (the request already carries the new X-Tenant-Id — see
    // PlatformCompanyFilterNotifier.select).
    if (session.canCrossTenantVehicles) {
      ref.listen<int?>(platformCompanyFilterProvider, (prev, next) {
        if (prev != next) unawaited(refresh());
      });
    }
    if (session.isGpsOperator || session.isOwnerTracking) {
      // The owner dashboard fans out to ~12 endpoints; only poll while the
      // app is on screen, and catch up once when it comes back.
      final timer = Timer.periodic(const Duration(seconds: 25), (_) {
        if (ref.read(appForegroundProvider)) unawaited(silentRefresh());
      });
      ref.onDispose(timer.cancel);
      ref.listen<bool>(appForegroundProvider, (prev, next) {
        if (next && prev == false) unawaited(silentRefresh());
      });
    }
    return _fetch();
  }

  bool _silentInFlight = false;

  Future<void> silentRefresh() async {
    if (!ref.read(authRepositoryProvider).isLoggedIn) return;
    if (_silentInFlight) return;
    _silentInFlight = true;
    try {
      final next = await _fetch();
      state = AsyncData(next);
    } catch (_) {
    } finally {
      _silentInFlight = false;
    }
  }

  Future<RoleDashboardData> _fetch() =>
      ref.read(dashboardApiProvider).getRoleDashboard();

  /// Full reload (first load, retry after an error, role switch): shows the
  /// loading skeleton.
  Future<void> refresh() async {
    state = const AsyncLoading();
    state = await AsyncValue.guard(_fetch);
  }

  /// Pull-to-refresh: the current dashboard stays on screen while it reloads
  /// (no skeleton flash, scroll position kept). A failed reload keeps the
  /// data that was showing and returns the error for a SnackBar.
  Future<Object?> pullToRefresh() async {
    final previous = state;
    if (!previous.hasValue || previous.hasError) {
      await refresh();
      return null;
    }
    state = const AsyncLoading<RoleDashboardData>().copyWithPrevious(previous);
    try {
      state = AsyncData(await _fetch());
      return null;
    } catch (e) {
      state = previous;
      return e;
    }
  }

  Future<void> setStatus(String status) async {
    await ref.read(dashboardApiProvider).setStatus(status);
    await refresh();
  }
}
