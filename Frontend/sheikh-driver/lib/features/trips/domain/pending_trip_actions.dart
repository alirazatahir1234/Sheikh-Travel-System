import '../../../core/offline/offline_models.dart';
import 'trip_model.dart';

/// Overlays trip actions saved on the phone (offline outbox) onto the trip
/// list, so a queued Accept shows "Driving to pickup" instead of offering
/// Accept again, and a queued Complete / Reject takes the trip off the list.
/// Refused items (conflicts) are not applied.
List<Trip> applyPendingTripActions(
  List<Trip> trips,
  Iterable<OfflineOperation> ops,
) {
  var result = List<Trip>.of(trips);
  final tripOps = ops
      .where((o) =>
          o.type == OfflineOpType.tripAdvance &&
          o.status != OfflineOpStatus.conflict)
      .toList()
    ..sort((a, b) => a.createdAt.compareTo(b.createdAt));

  for (final op in tripOps) {
    final id = (op.payload['tripId'] as num?)?.toInt();
    final action = op.payload['action']?.toString();
    if (id == null || action == null) continue;
    final kind = op.payload['kind']?.toString();

    bool matches(Trip t) => switch (kind) {
          'booking' => t.matchesRoute(id, booking: true),
          'trip' => t.matchesRoute(id, booking: false),
          // Items queued by builds before the id kind was sent.
          _ => t.actionId == id,
        };

    if (action == 'Complete' || action == 'Reject') {
      result = result.where((t) => !matches(t)).toList();
      continue;
    }
    final step = _localStep(action);
    if (step == null) continue;
    result = [
      for (final t in result)
        if (matches(t))
          t.withPendingAction(
            action,
            lifecycleStatus: step.status,
            lifecycleStatusName: step.name,
            nextActions: step.next,
          )
        else
          t,
    ];
  }
  return result;
}

({int status, String name, List<String> next})? _localStep(String action) =>
    switch (action) {
      'Accept' || 'Start' => (
          status: 5,
          name: 'Driving to pickup',
          next: ['Arrived', 'Onboard']
        ),
      'Arrived' => (status: 6, name: 'Arrived at pickup', next: ['Onboard']),
      'Onboard' => (status: 7, name: 'Enroute', next: ['Complete']),
      _ => null,
    };
