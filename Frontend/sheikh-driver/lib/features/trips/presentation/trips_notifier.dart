import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/offline/offline_models.dart';
import '../../auth/data/auth_repository.dart';
import '../../gps/services/background_gps_tracker.dart';
import '../../gps/services/gps_session_store.dart';
import '../data/trips_api.dart';
import '../domain/trip_model.dart';

final tripsProvider =
    AsyncNotifierProvider.autoDispose<TripsNotifier, List<Trip>>(
  TripsNotifier.new,
);

class TripsNotifier extends AutoDisposeAsyncNotifier<List<Trip>> {
  @override
  Future<List<Trip>> build() {
    // Clear stale trips when the account changes (login / logout / switch).
    if (ref.watch(sessionScopeKeyProvider) == null) {
      return Future.value(const []);
    }
    return _fetch();
  }

  Future<List<Trip>> _fetch() => ref.read(tripsApiProvider).getTrips();

  Future<void> refresh() async {
    state = const AsyncLoading();
    state = await AsyncValue.guard(_fetch);
  }

  /// Returns an offline queue message when the action was saved locally.
  Future<String?> advance(int id, String action, {String? reason}) async {
    // Capture the trip before the advance so we have vehicleId/bookingId for
    // tracking start actions even when the advance goes into the offline queue.
    final trip = state.valueOrNull?.where((t) => t.actionId == id).firstOrNull;
    try {
      await ref.read(tripsApiProvider).advance(id, action, reason: reason);
      await refresh();
      await _applyTrackingHook(action, trip);
      return null;
    } on OfflineQueuedException catch (e) {
      try {
        state = AsyncData(await _fetch());
      } catch (_) {}
      await _applyTrackingHook(action, trip);
      return e.message;
    }
  }

  Future<void> _applyTrackingHook(String action, Trip? trip) async {
    switch (action) {
      case 'Onboard':
      case 'Start':
        final vehicleId = trip?.vehicleId;
        if (vehicleId != null) {
          final gps = BackgroundGpsTracker.instance;
          if (!gps.isTracking) {
            await gps.start(
              vehicleId: vehicleId,
              bookingId: trip?.bookingId ?? trip?.id,
              dio: ref.read(dioProvider),
              // No disclosure callback: when-in-use is accepted as a fallback
              // (M020). The Live Map screen shows the warning if needed.
            );
          }
        }
      case 'Complete':
      case 'Reject':
      case 'Cancel':
        await BackgroundGpsTracker.instance.stop();
    }
  }

  Future<String?> startTrip(int id) => advance(id, 'Start');
  Future<String?> completeTrip(int id) => advance(id, 'Complete');
  Future<String?> rejectTrip(int id, String reason) =>
      advance(id, 'Reject', reason: reason);
}
