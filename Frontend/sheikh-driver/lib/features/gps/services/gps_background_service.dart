import 'dart:io' show Platform;
import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:geolocator/geolocator.dart';
import 'package:hive_flutter/hive_flutter.dart';
import 'package:workmanager/workmanager.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/dio_client.dart' show applyTransportSecurity;
import '../../../core/config/app_config.dart';
import 'gps_session_store.dart';
import 'location_queue.dart';
import 'gps_upload_result.dart';
import 'tracker_liveness.dart';

const _accessTokenKey = 'fleet_access_token';
const _legacyAccessTokenKey = 'driver_access_token';
const _refreshTokenKey = 'fleet_refresh_token';
const _legacyRefreshTokenKey = 'driver_refresh_token';

const _drainTaskName = 'gps_queue_drain';
const _drainTaskTag = 'gps_drain';
const _heartbeatTaskName = 'gps_heartbeat';
const _heartbeatTaskTag = 'gps_heartbeat';

// Called from Workmanager's isolate — must be a top-level function.
@pragma('vm:entry-point')
void callbackDispatcher() {
  Workmanager().executeTask((task, inputData) async {
    if (task == _drainTaskName || task == _heartbeatTaskName) {
      await _backgroundGpsMaintenance(captureFix: task == _heartbeatTaskName);
    }
    return true;
  });
}

Future<void> _backgroundGpsMaintenance({required bool captureFix}) async {
  const storage = FlutterSecureStorage();
  // `fleet_access_token` is the current key; `driver_access_token` is only
  // present on installs that have not run the session migration yet.
  var token = await storage.read(key: _accessTokenKey) ??
      await storage.read(key: _legacyAccessTokenKey);
  if (token == null || token.isEmpty) return;

  // No fixed Authorization header: the token is passed per request so it can
  // be swapped after a background refresh (keeps the 15-min fallback working
  // past the ~1 h access-token lifetime instead of silently dying).
  final dio = Dio(BaseOptions(
    baseUrl: AppConfig.resolvedBaseUrl,
    headers: {
      // JWT tenant_id is authoritative; avoid hardcoding Sheikh's `default` slug.
      if (AppConfig.hasExplicitTenantSlug)
        'X-Tenant-Slug': AppConfig.tenantSlug,
      'Content-Type': 'application/json',
    },
    connectTimeout: const Duration(seconds: 10),
    receiveTimeout: const Duration(seconds: 10),
  ));
  // Same TLS pinning as the foreground client (no unpinned path to the API).
  applyTransportSecurity(dio);

  Options auth() => Options(headers: {'Authorization': 'Bearer $token'});

  // The 60-minute JWT usually expires before a backgrounded phone next runs
  // this task. Refresh once per run, on the first 401, so the heartbeat and
  // the backlog go through instead of being retried forever with a dead token.
  var refreshed = false;

  /// POST with the current token; on the first 401 of this run refresh once
  /// and retry. Returns the response, or null when the call could not be
  /// completed (session gone / network), so the caller leaves the backlog
  /// queued.
  Future<Response<dynamic>?> authedPost(String path, {Object? data}) async {
    try {
      return await dio.post<dynamic>(path, data: data, options: auth());
    } on DioException catch (e) {
      if (e.response?.statusCode != 401 || refreshed) return null;
      refreshed = true;
      final fresh = await _refreshAccessToken(dio, storage);
      if (fresh == null) return null;
      token = fresh;
      try {
        return await dio.post<dynamic>(path, data: data, options: auth());
      } catch (_) {
        return null;
      }
    } catch (_) {
      return null;
    }
  }

  // The foreground tracker and this isolate must never open `gps_queue` at the
  // same time. While the foreground beat is fresh the app owns the queue and
  // sends its own heartbeat every 60 s, so this task does nothing at all — in
  // particular it never rotates the refresh token while the foreground client
  // may be doing the same. It takes over once the app is swiped away / killed.
  if (await TrackerLiveness.foregroundAlive()) return;

  // Presence heartbeat keeps dispatcher “mobile online”.
  await authedPost(ApiEndpoints.mobileHeartbeat);

  await Hive.initFlutter();
  await LocationQueue.init();
  await GpsSessionStore.init();

  if (captureFix && GpsSessionStore.isActive) {
    final vehicleId = GpsSessionStore.vehicleId;
    if (vehicleId != null) {
      try {
        final pos = await Geolocator.getCurrentPosition(
          desiredAccuracy: LocationAccuracy.medium,
          timeLimit: const Duration(seconds: 15),
        );
        if (pos.accuracy <= 100) {
          await LocationQueue.enqueue(QueuedLocation(
            vehicleId: vehicleId,
            lat: pos.latitude,
            lng: pos.longitude,
            speed: pos.speed < 0 ? 0 : pos.speed * 3.6,
            ts: pos.timestamp.toUtc().millisecondsSinceEpoch,
            bookingId: GpsSessionStore.bookingId,
            heading: pos.heading,
            accuracy: pos.accuracy,
            isMocked: pos.isMocked,
          ));
        }
      } catch (_) {}
    }
  }

  if (LocationQueue.isEmpty) return;

  // Batches of kLocationBatchSize; delete only what each request carried.
  for (var round = 0; round < 25; round++) {
    final batch = LocationQueue.peek(kLocationBatchSize);
    if (batch.isEmpty) break;
    final res = await authedPost(ApiEndpoints.tripLocationBatch, data: {
      'positions': batch.map((e) => e.location.toApiJson()).toList(),
    });
    // Leave the rest queued on any failure, or when the server refused the
    // batch as a whole (success:false) — retried next task run / resume.
    if (res == null || !locationBatchStored(res.data)) break;
    await LocationQueue.removeKeys(batch.map((e) => e.key));
  }
}

/// Exchanges the stored refresh token for a new access token and persists both,
/// mirroring the foreground client's refresh. Returns the new access token, or
/// null when there is no usable refresh credential or the server rejects it.
/// Only reached past the liveness gate, so the foreground tracker is not
/// rotating the token in parallel.
Future<String?> _refreshAccessToken(
    Dio dio, FlutterSecureStorage storage) async {
  final refresh = await storage.read(key: _refreshTokenKey) ??
      await storage.read(key: _legacyRefreshTokenKey);
  if (refresh == null || refresh.isEmpty) return null;
  try {
    final res = await dio.post<Map<String, dynamic>>(
      ApiEndpoints.refreshToken,
      data: {'refreshToken': refresh},
      options: Options(headers: {'Authorization': null}),
    );
    final data = res.data?['data'] as Map<String, dynamic>?;
    final newToken = data?['accessToken'] as String?;
    final newRefresh = data?['refreshToken'] as String?;
    if (newToken == null || newToken.isEmpty) return null;
    await storage.write(key: _accessTokenKey, value: newToken);
    if (newRefresh != null && newRefresh.isNotEmpty) {
      await storage.write(key: _refreshTokenKey, value: newRefresh);
    }
    return newToken;
  } catch (_) {
    return null;
  }
}

class GpsBackgroundService {
  /// Workmanager only ships Android/iOS implementations.
  static bool get _supported {
    if (kIsWeb) return false;
    try {
      return Platform.isAndroid || Platform.isIOS;
    } catch (_) {
      return false;
    }
  }

  static Future<void> initialize() async {
    if (!_supported) {
      debugPrint('[GPS] Workmanager skipped on this platform');
      return;
    }
    try {
      await Workmanager().initialize(callbackDispatcher);
    } catch (e) {
      debugPrint('[GPS] Workmanager init skipped: $e');
    }
  }

  /// Register periodic drain + heartbeat tasks (Android ~15 min minimum).
  static Future<void> registerDrainTask() async {
    if (!_supported || Platform.isIOS) return;
    try {
      await Workmanager().registerPeriodicTask(
        _drainTaskTag,
        _drainTaskName,
        frequency: const Duration(minutes: 15),
        constraints: Constraints(networkType: NetworkType.connected),
        existingWorkPolicy: ExistingPeriodicWorkPolicy.keep,
      );
      await Workmanager().registerPeriodicTask(
        _heartbeatTaskTag,
        _heartbeatTaskName,
        frequency: const Duration(minutes: 15),
        constraints: Constraints(networkType: NetworkType.connected),
        existingWorkPolicy: ExistingPeriodicWorkPolicy.keep,
      );
    } catch (e) {
      debugPrint('[GPS] Workmanager register skipped: $e');
    }
  }

  static Future<void> cancelDrainTask() async {
    if (!_supported) return;
    try {
      await Workmanager().cancelByTag(_drainTaskTag);
      await Workmanager().cancelByTag(_heartbeatTaskTag);
    } catch (_) {}
  }
}
