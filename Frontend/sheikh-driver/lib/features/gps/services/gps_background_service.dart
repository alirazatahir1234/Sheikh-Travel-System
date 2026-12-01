import 'dart:io' show Platform;
import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:geolocator/geolocator.dart';
import 'package:hive_flutter/hive_flutter.dart';
import 'package:workmanager/workmanager.dart';
import '../../../core/api/dio_client.dart' show applyTransportSecurity;
import '../../../core/config/app_config.dart';
import 'gps_session_store.dart';
import 'location_queue.dart';
import 'gps_upload_result.dart';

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
  await Hive.initFlutter();
  await LocationQueue.init();
  await GpsSessionStore.init();

  const storage = FlutterSecureStorage();
  // `fleet_access_token` is the current key; `driver_access_token` is only
  // present on installs that have not run the session migration yet.
  final token = await storage.read(key: 'fleet_access_token') ??
      await storage.read(key: 'driver_access_token');
  if (token == null || token.isEmpty) return;

  final dio = Dio(BaseOptions(
    baseUrl: AppConfig.resolvedBaseUrl,
    headers: {
      'Authorization': 'Bearer $token',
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

  // Presence heartbeat keeps dispatcher “mobile online”.
  try {
    await dio.post<dynamic>('/ai/presence/mobile-heartbeat');
  } catch (_) {}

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
          ));
        }
      } catch (_) {}
    }
  }

  // The foreground GPS tracker owns the queue while the session is active.
  // Opening the same Hive box from both isolates concurrently corrupts it, so
  // WorkManager only drains when the foreground is off (app backgrounded/killed).
  if (GpsSessionStore.isActive) return;

  if (LocationQueue.isEmpty) return;

  try {
    // Batches of kLocationBatchSize; delete only what each request carried.
    for (var round = 0; round < 25; round++) {
      final batch = LocationQueue.peek(kLocationBatchSize);
      if (batch.isEmpty) break;
      final res = await dio.post('/driver-app/location/batch', data: {
        'positions': batch.map((e) => e.location.toApiJson()).toList(),
      });
      if (!locationBatchStored(res.data)) break;
      await LocationQueue.removeKeys(batch.map((e) => e.key));
    }
  } catch (_) {
    // Leave the rest queued — retried on the next task run / app resume.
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
