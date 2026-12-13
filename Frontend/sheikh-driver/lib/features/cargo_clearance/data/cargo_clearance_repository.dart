import 'dart:async';

import 'package:connectivity_plus/connectivity_plus.dart';
import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/offline/connectivity_provider.dart';
import '../../auth/data/auth_repository.dart';
import '../models/cargo_clearance_models.dart';
import 'cargo_offline_queue.dart';

final cargoOfflineQueueProvider = Provider<CargoOfflineQueue>(
  (_) => CargoOfflineQueue(),
);

final cargoOfflineQueueRevisionProvider = StateProvider<int>((_) => 0);

final cargoOfflineQueueSummaryProvider =
    FutureProvider<CargoOfflineQueueSummary>((ref) {
  ref.watch(cargoOfflineQueueRevisionProvider);
  return ref.read(cargoOfflineQueueProvider).summary();
});

final cargoOfflineSyncErrorProvider = StateProvider<String?>((_) => null);

final cargoClearanceRepositoryProvider = Provider<CargoClearanceRepository>(
  (ref) => CargoClearanceRepository(
    ref.read(dioProvider),
    ref.read(cargoOfflineQueueProvider),
    ref.watch(authRepositoryProvider),
    () => ref.read(cargoOfflineQueueRevisionProvider.notifier).state++,
  ),
);

final cargoOfflineSyncServiceProvider =
    Provider<CargoOfflineSyncService>((ref) {
  final service = CargoOfflineSyncService(
    ref.read(cargoClearanceRepositoryProvider),
    onError: (error) => ref.read(cargoOfflineSyncErrorProvider.notifier).state =
        error.toString(),
    onSuccess: () =>
        ref.read(cargoOfflineSyncErrorProvider.notifier).state = null,
  );
  ref.onDispose(service.dispose);
  return service;
});

class CargoClearanceRepository {
  CargoClearanceRepository(
    this._dio,
    this._offlineQueue,
    this._auth,
    this._onQueueChanged,
  );

  final Dio _dio;
  final CargoOfflineQueue _offlineQueue;
  final AuthRepository _auth;
  final void Function() _onQueueChanged;
  bool _syncing = false;

  Future<CargoDashboardSummary> getDashboardSummary() async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.cargoDashboardSummary,
    );
    return CargoDashboardSummary.fromJson(res.data ?? const {});
  }

  Future<List<CargoShipmentItem>> getShipments({String? search}) async {
    final res = await _dio.get<List<dynamic>>(
      ApiEndpoints.cargoShipments,
      queryParameters: search != null && search.trim().isNotEmpty
          ? {'search': search.trim()}
          : null,
    );
    final list = res.data ?? const [];
    return list
        .whereType<Map<String, dynamic>>()
        .map(CargoShipmentItem.fromJson)
        .toList();
  }

  Future<CargoShipmentDetail> getShipmentById(int id) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.cargoShipmentById(id),
    );
    return CargoShipmentDetail.fromJson(res.data ?? const {});
  }

  /// Sends a tracking update immediately, or queues it only for network errors.
  /// Returns true if synced online, false if queued offline.
  Future<bool> addTrackingUpdate({
    required int shipmentId,
    required String newStatus,
    String? location,
    String? remarks,
  }) async {
    final payload = <String, dynamic>{
      'newStatus': newStatus,
      'location': location,
      'remarks': remarks,
      'source': 'Mobile',
    };

    try {
      await _dio.post<void>(
        ApiEndpoints.cargoShipmentTracking(shipmentId),
        data: payload,
      );
      return true;
    } on DioException catch (error) {
      if (!isOfflineDioError(error)) rethrow;
      final session = _auth.session;
      if (session == null || session.userId <= 0 || session.tenantId <= 0) {
        rethrow;
      }

      await _offlineQueue.enqueue(
        CargoOfflineAction(
          id: 'trk_${shipmentId}_${DateTime.now().microsecondsSinceEpoch}',
          actionType: 'tracking',
          targetId: shipmentId,
          payload: payload,
          queuedAtUtc: DateTime.now().toUtc().toIso8601String(),
          ownerUserId: session.userId,
          ownerTenantId: session.tenantId,
        ),
      );
      _onQueueChanged();
      return false;
    }
  }

  Future<int> syncPendingActions({bool retryFailed = false}) async {
    if (_syncing) return 0;
    final session = _auth.session;
    if (session == null || session.userId <= 0 || session.tenantId <= 0) {
      return 0;
    }

    _syncing = true;
    var synced = 0;
    try {
      var actions = await _offlineQueue.getAll();
      if (retryFailed) {
        for (final action in actions.where((item) => item.status == 'failed')) {
          await _offlineQueue.update(action.copyWith(status: 'pending'));
        }
        actions = await _offlineQueue.getAll();
      }
      for (final action in actions.where((item) => item.status == 'pending')) {
        if (!action.belongsTo(
          userId: session.userId,
          tenantId: session.tenantId,
        )) {
          await _offlineQueue.update(action.copyWith(
            status: 'conflict',
            lastError: 'Queued by another or unknown account. Not sent.',
          ));
          continue;
        }

        final attempt = action.copyWith(attempts: action.attempts + 1);
        await _offlineQueue.update(attempt);

        try {
          final options = Options(headers: {
            'Idempotency-Key': attempt.id,
            'X-Client-Op-Id': attempt.id,
          });
          switch (attempt.actionType) {
            case 'tracking':
              await _dio.post<void>(
                ApiEndpoints.cargoShipmentTracking(attempt.targetId),
                data: attempt.payload,
                options: options,
              );
            case 'pod':
              await _dio.post<void>(
                ApiEndpoints.cargoDeliveryComplete(attempt.targetId),
                data: attempt.payload,
                options: options,
              );
            default:
              throw StateError('Unsupported Cargo offline action.');
          }
          await _offlineQueue.remove(attempt.id);
          synced++;
        } on DioException catch (error) {
          final statusCode = error.response?.statusCode;
          final updated = isOfflineDioError(error)
              ? attempt.copyWith(
                  status: 'pending',
                  lastError: 'Waiting for a network connection.',
                )
              : attempt.copyWith(
                  status: statusCode != null &&
                          statusCode >= 400 &&
                          statusCode < 500
                      ? 'conflict'
                      : 'failed',
                  lastError: statusCode == null
                      ? 'The server could not process this update.'
                      : 'The server rejected this update (HTTP $statusCode).',
                );
          await _offlineQueue.update(updated);
          if (isOfflineDioError(error)) break;
        } catch (error) {
          await _offlineQueue.update(attempt.copyWith(
            status: 'failed',
            lastError: error.toString(),
          ));
        }
      }
      return synced;
    } finally {
      _syncing = false;
      _onQueueChanged();
    }
  }

  Future<int> pendingOfflineCount() => _offlineQueue.pendingCount();
}

class CargoOfflineSyncService {
  CargoOfflineSyncService(
    this._repository, {
    required void Function(Object error) onError,
    required void Function() onSuccess,
  })  : _onError = onError,
        _onSuccess = onSuccess {
    _connectivitySubscription =
        Connectivity().onConnectivityChanged.listen((results) {
      if (results.any((result) => result != ConnectivityResult.none)) {
        unawaited(_syncSafely());
      }
    });
    scheduleMicrotask(_syncIfOnline);
  }

  final CargoClearanceRepository _repository;
  final void Function(Object error) _onError;
  final void Function() _onSuccess;
  StreamSubscription<List<ConnectivityResult>>? _connectivitySubscription;
  bool _disposed = false;

  Future<void> _syncIfOnline() async {
    try {
      final results = await Connectivity().checkConnectivity();
      if (results.any((result) => result != ConnectivityResult.none)) {
        await _syncSafely();
      }
    } catch (error) {
      if (!_disposed) _onError(error);
    }
  }

  Future<void> _syncSafely() async {
    if (_disposed) return;
    try {
      await _repository.syncPendingActions();
      if (!_disposed) _onSuccess();
    } catch (error) {
      if (!_disposed) _onError(error);
    }
  }

  void dispose() {
    _disposed = true;
    _connectivitySubscription?.cancel();
  }
}
