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
    keepAlive();
    return scope;
  }
}
