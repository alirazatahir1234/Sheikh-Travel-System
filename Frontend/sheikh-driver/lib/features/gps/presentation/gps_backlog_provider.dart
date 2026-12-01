import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../services/background_gps_tracker.dart';
import '../services/location_queue.dart';

/// GPS points recorded on this phone but not uploaded yet. Recomputed
/// whenever the tracker reports a change (new fix, drain, stop).
final gpsBacklogCountProvider = Provider<int>((ref) {
  final tracker = BackgroundGpsTracker.instance;
  void onChange() => ref.invalidateSelf();
  tracker.addListener(onChange);
  ref.onDispose(() => tracker.removeListener(onChange));
  return LocationQueue.length;
});
