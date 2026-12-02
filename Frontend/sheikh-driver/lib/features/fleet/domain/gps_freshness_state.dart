import 'fleet_status.dart';

/// SG-04: one Live / Stale / Offline value for every GPS position model, with
/// the same thresholds as the ERP and [resolveFleetStatus].
enum GpsFreshness { live, stale, offline }

/// A fix this recent is shown as live (`liveWindowMs`, 5 minutes).
const kLiveGpsWindow = Duration(milliseconds: liveWindowMs);

/// Live up to 5 minutes, stale up to `offlineStaleMs` (30 minutes), then
/// offline. No timestamp means offline: a cached value is never "live".
GpsFreshness gpsFreshnessOf(DateTime? lastUpdated, {DateTime? now}) {
  if (lastUpdated == null) return GpsFreshness.offline;
  var age = (now ?? DateTime.now()).difference(lastUpdated);
  if (age.isNegative) age = Duration.zero;
  if (age <= kLiveGpsWindow) return GpsFreshness.live;
  if (age.inMilliseconds <= offlineStaleMs) return GpsFreshness.stale;
  return GpsFreshness.offline;
}
