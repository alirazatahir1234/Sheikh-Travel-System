import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'auth_repository.dart';

extension SessionScopedRef on Ref {
  /// Caches this provider for the signed-in account only. Inside a session
  /// it stays alive like a plain provider (no refetch on tab switches). When
  /// the account signs out or changes, the watched key changes: the keep-alive
  /// is released and the provider is disposed (or rebuilt, if a screen still
  /// listens), so the previous account's value is gone.
  ///
  /// Returns `tenantId:userId`, or null when signed out. Callers must return
  /// an empty state without calling the API when it is null.
  String? keepAliveForSession() {
    final scope = watch(sessionScopeKeyProvider);
    // Signed out: no keep-alive, so the provider is disposed once no screen
    // listens instead of lingering (empty) until the next sign-in.
    if (scope != null) keepAlive();
    return scope;
  }

  /// Like [keepAliveForSession], but the cached value is kept only for
  /// [ttl] after the last screen stops listening. For detail screens: a
  /// vehicle or driver reopened later is fetched again instead of showing
  /// the first snapshot of the session. Still dropped at sign-out.
  String? keepAliveForSessionFor(Duration ttl) {
    final scope = watch(sessionScopeKeyProvider);
    if (scope == null) return null; // signed out: nothing to keep
    final link = keepAlive();
    final timer = Timer(ttl, link.close);
    onDispose(timer.cancel);
    return scope;
  }
}

/// How long a per-vehicle / per-driver detail stays cached (Low #17).
const kDetailCacheTtl = Duration(minutes: 2);
