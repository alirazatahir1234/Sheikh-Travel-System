import 'dart:async';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:hive_flutter/hive_flutter.dart';
import '../../../core/api/dio_client.dart';
import '../../auth/data/auth_repository.dart';
import '../data/admin_cross_tenant_api.dart';

/// Selected company for Super Admin cross-tenant views.
/// `null` = All Companies.
///
/// Bound to one account: [_scope] is `tenantId:userId` for a session that may
/// cross tenants, else null. A different account gets a new notifier with no
/// filter, and the saved choice is stored per user.
class PlatformCompanyFilterNotifier extends StateNotifier<int?> {
  PlatformCompanyFilterNotifier(this._ref, this._scope) : super(null) {
    unawaited(_restore());
  }

  final Ref _ref;
  final String? _scope;
  final _secure = const FlutterSecureStorage();

  String get _hiveKey => '$platformCompanyFilterHiveKey:$_scope';

  Future<void> _restore() async {
    if (_scope == null) {
      // Signed out, or an account that may not switch companies: no filter
      // may reach the X-Tenant-Id header.
      try {
        await _secure.delete(key: platformCompanyFilterStorageKey);
      } catch (_) {}
      AuthHeaderCache.invalidate();
      return;
    }
    try {
      final box = Hive.box<dynamic>('prefs');
      // The old key was shared by every account on this phone.
      await box.delete(platformCompanyFilterHiveKey);
      final raw = box.get(_hiveKey);
      if (raw is int && raw > 0) {
        if (!mounted) return;
        // Header source first, then state (same reason as [select]).
        await _secure.write(
          key: platformCompanyFilterStorageKey,
          value: '$raw',
        );
        AuthHeaderCache.invalidate();
        if (mounted) state = raw;
        return;
      }
    } catch (_) {}
    try {
      final s = await _secure.read(key: platformCompanyFilterStorageKey);
      final id = int.tryParse(s ?? '');
      if (id != null && id > 0 && mounted) state = id;
    } catch (_) {}
  }

  Future<void> select(int? companyId) async {
    final session = _ref.read(fleetSessionProvider);
    if (_scope == null || session == null || !session.canCrossTenantVehicles) {
      return;
    }

    // Persist and drop the header cache BEFORE publishing the new state:
    // listeners (dashboard, fleet hub) refetch the moment state changes, and
    // that request must already carry the new company's X-Tenant-Id — not
    // the previous one under the new company's label.
    try {
      final box = Hive.box<dynamic>('prefs');
      if (companyId == null) {
        await box.delete(_hiveKey);
      } else {
        await box.put(_hiveKey, companyId);
      }
    } catch (_) {}
    try {
      if (companyId == null) {
        await _secure.delete(key: platformCompanyFilterStorageKey);
      } else {
        await _secure.write(
          key: platformCompanyFilterStorageKey,
          value: '$companyId',
        );
      }
    } catch (_) {}
    AuthHeaderCache.invalidate();
    if (mounted) state = companyId;
  }
}

final platformCompanyFilterProvider =
    StateNotifierProvider<PlatformCompanyFilterNotifier, int?>((ref) {
  final scope = ref.watch(
    fleetSessionProvider.select(
      (s) => s == null || !s.canCrossTenantVehicles
          ? null
          : '${s.tenantId}:${s.userId}',
    ),
  );
  return PlatformCompanyFilterNotifier(ref, scope);
});

final adminCompaniesProvider =
    FutureProvider.autoDispose<List<AdminCompanyOption>>((ref) async {
  final session = ref.watch(fleetSessionProvider);
  if (session == null || !session.canCrossTenantVehicles) {
    return const [];
  }
  return ref.read(adminCrossTenantApiProvider).getCompanies();
});
