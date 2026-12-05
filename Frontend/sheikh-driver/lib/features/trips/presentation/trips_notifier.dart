import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/offline/offline_models.dart';
import '../../../core/offline/offline_outbox.dart';
import '../../auth/data/auth_repository.dart';
import '../data/trips_api.dart';
import '../domain/pending_trip_actions.dart';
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

  /// Server list (or offline cache) with actions still waiting in the
  /// outbox applied on top, so a queued step shows as done.
  Future<List<Trip>> _fetch() async {
    final trips = await ref.read(tripsApiProvider).getTrips();
    final mine = OfflineOutbox.pending().where(
      (o) => o.belongsTo(
        userId: OfflineOutbox.ownerUserId,
        tenantId: OfflineOutbox.ownerTenantId,
      ),
    );
    return applyPendingTripActions(trips, mine);
  }

  Future<void> refresh() async {
    state = const AsyncLoading();
    state = await AsyncValue.guard(_fetch);
  }

  /// Returns an offline queue message when the action was saved locally.
  Future<String?> advance(
    int id,
    String action, {
    String? reason,
    String? kind,
  }) async {
    try {
      await ref
          .read(tripsApiProvider)
          .advance(id, action, reason: reason, kind: kind);
      await _reloadQuietly();
      return null;
    } on OfflineQueuedException catch (e) {
      await _reloadQuietly();
      return e.message;
    }
  }

  /// Reload without a loading state, so the open trip screen stays mounted
  /// (it still has to stop tracking / open payment after the action).
  Future<void> _reloadQuietly() async {
    try {
      state = AsyncData(await _fetch());
    } catch (_) {}
  }

  Future<String?> startTrip(int id) => advance(id, 'Start');
  Future<String?> completeTrip(int id) => advance(id, 'Complete');
  Future<String?> rejectTrip(int id, String reason) =>
      advance(id, 'Reject', reason: reason);
}
