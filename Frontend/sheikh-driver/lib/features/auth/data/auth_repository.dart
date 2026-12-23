import 'dart:async';
import 'dart:convert';
import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:hive_flutter/hive_flutter.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/offline/export_file_store.dart';
import '../../../core/offline/offline_file_store.dart';
import '../../../core/offline/offline_outbox.dart';
import '../../../core/offline/attendance_cache.dart';
import '../../../core/offline/offline_sync_service.dart';
import '../../../core/offline/trips_cache.dart';
import '../../gps/services/location_queue.dart';
import '../domain/auth_models.dart';
import 'auth_api.dart';
import 'crash_identity.dart';
import '../../notifications/services/fcm_service.dart';
import '../../notifications/services/push_registration_service.dart';
import '../../fleet/services/fleet_realtime_service.dart';
import '../../notifications/services/notifications_realtime_service.dart';
import '../../gps/services/background_gps_tracker.dart';
import '../../gps/services/gps_background_service.dart';
import '../../gps/services/gps_session_store.dart';
import '../../gps/services/signalr_service.dart';
import '../../../core/security/device_registration_service.dart';
import '../../../core/analytics/analytics_service.dart';
import '../../../core/time/tenant_time.dart';
import '../../trips/data/trip_route_loader.dart';

const _sessionKey = 'fleet_session';
const _legacySessionKey = 'driver_session';
const _accessTokenKey = 'fleet_access_token';
const _refreshTokenKey = 'fleet_refresh_token';
const _legacyAccessTokenKey = 'driver_access_token';
const _legacyRefreshTokenKey = 'driver_refresh_token';
const _migrationDoneKey = 'fleet_session_migrated';
const _rememberMeKey = 'fleet_remember_me';

final authRepositoryProvider = ChangeNotifierProvider<AuthRepository>(
  (ref) => AuthRepository(
    ref.read(secureStorageProvider),
    ref.read(authApiProvider),
    ref.read(dioProvider),
    ref.read(sessionInvalidationProvider),
  ),
);

final fleetSessionProvider = Provider<FleetSession?>((ref) {
  return ref.watch(authRepositoryProvider).session;
});

/// `tenantId:userId` of [s]; null when signed out.
String? sessionScopeKeyOf(FleetSession? s) =>
    s == null ? null : '${s.tenantId}:${s.userId}';

/// `tenantId:userId` of the signed-in account; null when signed out. Changes
/// only when the account changes (not when company context loads), so
/// providers that watch it drop their data exactly at sign-out or switch.
final sessionScopeKeyProvider = Provider<String?>(
  (ref) => ref.watch(fleetSessionProvider.select(sessionScopeKeyOf)),
);

class AuthRepository extends ChangeNotifier {
  AuthRepository(
    this._storage,
    this._api,
    this._dio,
    this._sessionInvalidation,
  ) {
    _sessionInvalidation.addListener(_onSessionInvalidated);
    unawaited(_restoreSession());
  }

  final FlutterSecureStorage _storage;
  final AuthApi _api;
  final Dio _dio;
  final SessionInvalidationNotifier _sessionInvalidation;

  FleetSession? _session;
  bool _loading = true;

  /// The one session termination in flight (manual or expiry); null when
  /// none. Every caller joins it instead of starting a second run.
  Future<void>? _termination;
  bool _terminationIsManual = false;

  /// Bound on each sign-out network call (device-token unregister, logout).
  static const _signOutCallTimeout = Duration(seconds: 6);

  FleetSession? get session => _session;
  bool get isLoggedIn => _session != null;
  bool get isLoading => _loading;

  Future<void> _restoreSession() async {
    try {
      await _migrateLegacySessionIfNeeded();

      final remember = await _storage.read(key: _rememberMeKey);
      if (remember == 'false') {
        await _clearEphemeralAuth();
        return;
      }

      final raw = await _storage.read(key: _sessionKey);
      if (raw != null) {
        try {
          _session = FleetSession.fromJson(
            jsonDecode(raw) as Map<String, dynamic>,
          );
          AuthHeaderCache.setCrossTenantAllowed(
            _session!.canCrossTenantVehicles,
          );
          await _bindLocalDataOwner(_session!);
        } catch (_) {
          await _storage.delete(key: _sessionKey);
        }
      }
    } catch (e, st) {
      // Keychain denial (macOS -128) or storage failures must not crash startup.
      debugPrint('[Auth] Session restore failed: $e\n$st');
      _session = null;
      try {
        await _storage.delete(key: _sessionKey);
      } catch (_) {}
    } finally {
      _loading = false;
      notifyListeners();
    }
    if (_session != null && _session!.companyContext == null) {
      // ignore: unawaited_futures
      _hydrateCompanyContext();
    }
    if (_session != null) {
      // Restored sessions report crashes under this user too, not nobody.
      CrashIdentity.setFor(_session!);
      // GPS times are shown in the company timezone, not the phone's.
      unawaited(TenantTime.loadCompanyTimeZone(_dio));
      // Push tokens are only registered inside login() for a typed login.
      // A session restored from storage (remember-me) never called login(),
      // so the foreground listener and token refresh are never wired up.
      // Register here so push works on every cold start.
      final appName =
          _session!.authMode == AuthMode.driver || _session!.isDriverOnly
              ? 'driver'
              : 'fleet';
      unawaited(PushRegistrationService.instance.start(_dio, appName: appName));
    }
  }

  Future<void> _migrateLegacySessionIfNeeded() async {
    try {
      final migrated = await _storage.read(key: _migrationDoneKey);
      if (migrated == 'true') return;

      final legacyRaw = await _storage.read(key: _legacySessionKey);
      if (legacyRaw != null) {
        try {
          final legacySession = FleetSession.fromLegacyDriverJson(
            jsonDecode(legacyRaw) as Map<String, dynamic>,
          );
          await _persist(legacySession);
          _session = legacySession;
        } catch (_) {
          await _storage.delete(key: _legacySessionKey);
        }
      }

      final legacyAccess = await _storage.read(key: _legacyAccessTokenKey);
      final legacyRefresh = await _storage.read(key: _legacyRefreshTokenKey);
      if (legacyAccess != null) {
        await _storage.write(key: _accessTokenKey, value: legacyAccess);
        await _storage.delete(key: _legacyAccessTokenKey);
      }
      if (legacyRefresh != null) {
        await _storage.write(key: _refreshTokenKey, value: legacyRefresh);
        await _storage.delete(key: _legacyRefreshTokenKey);
      }

      await _storage.delete(key: _legacySessionKey);
      await _storage.write(key: _migrationDoneKey, value: 'true');
      AuthHeaderCache.invalidate();
    } catch (e) {
      debugPrint('[Auth] Legacy session migration skipped: $e');
    }
  }

  void _onSessionInvalidated() {
    final reason = _sessionInvalidation.reason;
    // A manual sign-out is driven and awaited by [logout] itself.
    if (reason == null || reason == SessionTerminationReason.manual) return;
    if (_session == null && _termination == null) {
      // Late 401 from a poll after sign-out: there is nothing to end, and
      // the user must not be sent to /session-expired.
      _sessionInvalidation.completeTermination();
      return;
    }
    unawaited(_terminateSession(reason));
  }

  Future<void> _terminateSession(SessionTerminationReason reason) {
    final inFlight = _termination;
    if (inFlight != null) return inFlight;
    _terminationIsManual = reason == SessionTerminationReason.manual;
    // Started in a microtask so [_termination] is set before any step runs.
    final run = Future<void>.microtask(() => _runTermination(reason))
        .whenComplete(() {
      _termination = null;
      _terminationIsManual = false;
    });
    _termination = run;
    return run;
  }

  Future<void> _runTermination(SessionTerminationReason reason) async {
    final manual = reason == SessionTerminationReason.manual;

    // 1. Stop everything that sends with this token or writes the queues.
    OfflineOutbox.setOwner();
    await _quietly(() => BackgroundGpsTracker.instance.stop());
    await _quietly(GpsBackgroundService.cancelDrainTask);
    await _quietly(() => SignalRService.instance.disconnect());
    await _quietly(() => FleetRealtimeService.instance.disconnect());
    await _quietly(() => NotificationsRealtimeService.instance.disconnect());
    await _quietly(GpsSessionStore.clear);
    // Only a signed-in cross-tenant account may send X-Tenant-Id; static
    // caches that Riverpod cannot reach go with the session.
    AuthHeaderCache.setCrossTenantAllowed(false);
    TripRouteLoader.clearSessionMemory();
    TenantTime.reset();

    // 2. While the access token is still stored: stop this user's pushes to
    //    this phone, then end the server session. Logout revokes the token,
    //    so the device-token call must go first. An expiry makes no API
    //    calls (the interceptor already deleted the tokens).
    final hasToken = manual && await _hasAccessToken();
    await _quietly(
      () => PushRegistrationService.instance
          .signOut(_dio, notifyApi: hasToken)
          .timeout(_signOutCallTimeout * 2),
    );
    if (hasToken) {
      await _quietly(
        () => _api.logout().timeout(_signOutCallTimeout * 2),
      );
    }

    // 3. FCM local sign-out: no more token refreshes or banners for this
    //    account, and the old token is invalidated at Google.
    await _quietly(
      () => FcmService.instance.signOut().timeout(_signOutCallTimeout),
    );

    // 4. A manual sign-out deletes this account's on-device data. Involuntary
    //    expiry keeps the queue (same driver usually signs back in); the
    //    owner stamp stops anyone else from replaying it.
    if (manual) await _wipeLocalUserData();

    // 5. Credentials.
    await _quietly(_clear);

    // 6. Signed out: the router goes straight to /login.
    _session = null;
    _sessionExpired = !manual;
    CrashIdentity.clear();
    // ignore: unawaited_futures
    AnalyticsService.instance.logout();
    // ignore: unawaited_futures
    AnalyticsService.instance.setDriverId(null);
    _sessionInvalidation.completeTermination();
    notifyListeners();
  }

  Future<bool> _hasAccessToken() async {
    try {
      final token = await AuthHeaderCache.accessToken(_storage);
      return token != null && token.isNotEmpty;
    } catch (_) {
      return false;
    }
  }

  static Future<void> _quietly(Future<void> Function() step) async {
    try {
      await step();
    } catch (e) {
      debugPrint('[Auth] Sign-out step failed: $e');
    }
  }

  bool _sessionExpired = false;
  bool get sessionExpired => _sessionExpired;

  void clearSessionExpiredFlag() {
    if (!_sessionExpired) return;
    _sessionExpired = false;
    notifyListeners();
  }

  Future<void> login(LoginRequest request) async {
    final session = await _api.login(request);
    await _storage.write(
      key: _rememberMeKey,
      value: request.rememberMe ? 'true' : 'false',
    );
    await _persist(session);
    await _bindLocalDataOwner(session);
    _session = session;
    AuthHeaderCache.setCrossTenantAllowed(session.canCrossTenantVehicles);
    CrashIdentity.setFor(session);
    // ignore: unawaited_futures
    AnalyticsService.instance.setDriverId(session.driverId);
    // ignore: unawaited_futures
    AnalyticsService.instance.loginSuccess();
    notifyListeners();
    // Register FCM after auth so Authorization header is available.
    final appName = session.authMode == AuthMode.driver || session.isDriverOnly
        ? 'driver'
        : 'fleet';
    // ignore: unawaited_futures
    PushRegistrationService.instance.start(_dio, appName: appName);
    // The register endpoint is Driver-only on the API; owner and staff
    // logins only produced a 403 there.
    if (shouldRegisterDevice(session)) {
      // ignore: unawaited_futures
      DeviceRegistrationService(_dio).registerCurrentDevice();
    }
    // Sign-out cancels the periodic GPS drain/heartbeat; re-arm it so a
    // re-login in the same app run keeps background sync working.
    unawaited(GpsBackgroundService.registerDrainTask());
    // ignore: unawaited_futures
    _hydrateCompanyContext();
    unawaited(TenantTime.loadCompanyTimeZone(_dio));
  }

  /// Reads the company's modules and branding again, e.g. after its plan
  /// changed. False when the API did not answer; what is known then stays.
  Future<bool> refreshCompanyContext() => _hydrateCompanyContext();

  Future<bool> _hydrateCompanyContext() async {
    final current = _session;
    if (current == null) return false;
    final context = await _api.fetchCompanyContext();
    if (context == null || _session?.userId != current.userId) return false;
    final enriched = current.copyWith(companyContext: context);
    // Only the session JSON changes here. The token keys may have been rotated
    // by the refresh interceptor since this session was restored, so leave
    // them untouched — persisting the stale login-time tokens would force a
    // sign-out on the next request.
    await _persist(enriched, persistTokens: false);
    _session = enriched;
    notifyListeners();
    return true;
  }

  /// Manual sign-out. Also deletes this account's on-device offline data
  /// (queued writes, trip cache, GPS backlog) so the next person on a shared
  /// phone starts clean — callers warn first when items are still pending.
  ///
  /// Completes only when the sign-out has fully run (session cleared and
  /// listeners notified), so callers can navigate without a bounce. Calling
  /// it again while it runs joins the same run.
  Future<void> logout() async {
    final inFlight = _termination;
    if (inFlight != null) {
      final joinedManual = _terminationIsManual;
      await inFlight;
      if (!joinedManual) {
        // An expiry was already ending the session (tokens are gone, so no
        // API call). Still honour the shared-phone wipe the user asked for.
        await _wipeLocalUserData();
        if (_sessionExpired) {
          _sessionExpired = false;
          notifyListeners();
        }
      }
      return;
    }
    _sessionInvalidation.requestTermination(SessionTerminationReason.manual);
    await _terminateSession(SessionTerminationReason.manual);
  }

  static const _localDataOwnerKey = 'local_data_owner';

  /// Binds on-device offline data to the signed-in account. When a different
  /// user or tenant signs in on this phone, the previous account's queued
  /// work, trip cache and GPS backlog are wiped before anything can sync.
  Future<void> _bindLocalDataOwner(FleetSession session) async {
    final owner = '${session.tenantId}:${session.userId}';
    try {
      final prefs = Hive.isBoxOpen('prefs') ? Hive.box<dynamic>('prefs') : null;
      final previous = prefs?.get(_localDataOwnerKey) as String?;
      if (previous != null && previous != owner) {
        await _wipeLocalUserData();
      }
      await prefs?.put(_localDataOwnerKey, owner);
    } catch (e) {
      debugPrint('[Auth] Local data owner bind failed: $e');
    }
    OfflineOutbox.setOwner(userId: session.userId, tenantId: session.tenantId);
  }

  Future<void> _wipeLocalUserData() async {
    final steps = <Future<void> Function()>[
      OfflineOutbox.clearAll,
      TripsCache.clear,
      AttendanceCache.clear,
      LocationQueue.clear,
      () => _clearUntypedBox('trip_driving_routes'),
      OfflineFileStore.clearAll,
      ExportFileStore.clearAll,
    ];
    for (final step in steps) {
      try {
        await step();
      } catch (e) {
        debugPrint('[Auth] Local data wipe step failed: $e');
      }
    }
    try {
      if (Hive.isBoxOpen('prefs')) {
        final prefs = Hive.box<dynamic>('prefs');
        await prefs.deleteAll(<dynamic>[
          _localDataOwnerKey,
          lastSuccessfulSyncAtPrefsKey,
          lifetimeSyncedCountPrefsKey,
          // Super Admin company filter: legacy key and every per-user key.
          ...prefs.keys.where(
            (k) => k is String && k.startsWith(platformCompanyFilterHiveKey),
          ),
        ]);
      }
    } catch (_) {}
  }

  static Future<void> _clearUntypedBox(String name) async {
    if (Hive.isBoxOpen(name)) {
      await Hive.box<dynamic>(name).clear();
    } else {
      await Hive.deleteBoxFromDisk(name);
    }
  }

  Future<void> _persist(FleetSession session, {bool persistTokens = true}) async {
    if (persistTokens) {
      await _storage.write(key: _accessTokenKey, value: session.accessToken);
      await _storage.write(key: _refreshTokenKey, value: session.refreshToken);
    }
    final remember = await _storage.read(key: _rememberMeKey);
    if (remember == 'true') {
      await _storage.write(
        key: _sessionKey,
        value: jsonEncode(session.toJson()),
      );
    } else {
      await _storage.delete(key: _sessionKey);
    }
    AuthHeaderCache.invalidate();
  }

  Future<void> _clearEphemeralAuth() async {
    await _storage.delete(key: _sessionKey);
    await _storage.delete(key: _accessTokenKey);
    await _storage.delete(key: _refreshTokenKey);
    AuthHeaderCache.invalidate();
    AuthHeaderCache.setCrossTenantAllowed(false);
    _session = null;
  }

  Future<void> _clear() async {
    await _storage.deleteAll();
    AuthHeaderCache.invalidate();
  }

  @override
  void dispose() {
    _sessionInvalidation.removeListener(_onSessionInvalidated);
    super.dispose();
  }
}
