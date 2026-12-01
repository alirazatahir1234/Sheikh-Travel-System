import 'dart:async';

import 'package:firebase_crashlytics/firebase_crashlytics.dart';
import 'package:flutter/foundation.dart';

import '../../../core/config/app_config.dart';
import '../domain/auth_models.dart';

/// Which user and company Crashlytics reports belong to. Set on login and on
/// session restore, cleared on every sign-out, so a crash after a switch of
/// account is never filed under the previous user or tenant.
class CrashIdentity {
  CrashIdentity._();

  @visibleForTesting
  static CrashIdentitySink sink = const _FirebaseCrashIdentitySink();

  static void setFor(FleetSession session) {
    try {
      sink.set(
        session.driverId?.toString() ?? session.userId.toString(),
        {
          'user_id': session.userId,
          'tenant_id': session.tenantId,
          'env': AppConfig.environmentLabel,
          if (session.driverId != null) 'driver_id': session.driverId!,
        },
      );
    } catch (_) {
      // Firebase may not be initialized (dev / tests).
    }
  }

  static void clear() {
    try {
      sink.clear();
    } catch (_) {}
  }
}

abstract class CrashIdentitySink {
  void set(String userIdentifier, Map<String, Object> keys);
  void clear();
}

class _FirebaseCrashIdentitySink implements CrashIdentitySink {
  const _FirebaseCrashIdentitySink();

  static const _keys = ['user_id', 'tenant_id', 'driver_id'];

  static void _quiet(Future<void> call) =>
      unawaited(call.catchError((Object _) {}));

  @override
  void set(String userIdentifier, Map<String, Object> keys) {
    final c = FirebaseCrashlytics.instance;
    _quiet(c.setUserIdentifier(userIdentifier));
    // A driver signing in after an owner must not keep the owner's key.
    if (!keys.containsKey('driver_id')) _quiet(c.setCustomKey('driver_id', ''));
    for (final e in keys.entries) {
      _quiet(c.setCustomKey(e.key, e.value));
    }
  }

  @override
  void clear() {
    final c = FirebaseCrashlytics.instance;
    _quiet(c.setUserIdentifier(''));
    for (final k in _keys) {
      _quiet(c.setCustomKey(k, ''));
    }
  }
}
