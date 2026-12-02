import '../../fleet/domain/gps_freshness_state.dart';

enum TrackingLevel { ok, warning, error, idle }

/// What the driver's own GPS screens say about location sharing (M018).
class TrackingStatusView {
  const TrackingStatusView(this.label, this.level);
  final String label;
  final TrackingLevel level;
}

/// Built from what actually happened — the last point the server accepted,
/// the upload backlog, GPS stream errors — instead of "tracking is on" and
/// the heartbeat time (or "now"), which said "Sharing" while nothing arrived.
TrackingStatusView describeTracking({
  required bool tracking,
  required bool online,
  DateTime? lastSentAt,
  int queued = 0,
  String? streamError,
  DateTime? now,
}) {
  if (!tracking) {
    return const TrackingStatusView('Not sharing', TrackingLevel.idle);
  }
  if (streamError != null) {
    return const TrackingStatusView(
      'Location error: check GPS',
      TrackingLevel.error,
    );
  }
  if (!online) {
    return TrackingStatusView(
      queued > 0 ? 'Saving offline · $queued waiting' : 'Saving offline',
      TrackingLevel.warning,
    );
  }
  if (queued > 0) {
    return TrackingStatusView(
      'Sending saved points · $queued waiting',
      TrackingLevel.warning,
    );
  }
  if (lastSentAt == null) {
    return const TrackingStatusView(
      'Waiting for first GPS fix',
      TrackingLevel.warning,
    );
  }
  if (gpsFreshnessOf(lastSentAt, now: now) == GpsFreshness.live) {
    return const TrackingStatusView('Sharing location', TrackingLevel.ok);
  }
  final minutes = (now ?? DateTime.now()).difference(lastSentAt).inMinutes;
  // A phone standing still gets no new fixes (distance filter), so this is
  // a warning, not an error.
  return TrackingStatusView(
    'Sharing · nothing sent for $minutes min',
    TrackingLevel.warning,
  );
}
