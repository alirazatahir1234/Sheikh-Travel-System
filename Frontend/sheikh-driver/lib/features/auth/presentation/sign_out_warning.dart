import '../../../core/offline/offline_outbox.dart';
import '../../gps/services/location_queue.dart';

/// Extra line for the sign-out dialog when this phone still holds unsynced
/// work. Sign-out deletes it (shared-phone safety), so the driver gets a
/// chance to reconnect first. Returns null when nothing is pending.
String? unsyncedSignOutWarning() {
  final ops = OfflineOutbox.length;
  final points = LocationQueue.length;
  if (ops == 0 && points == 0) return null;
  final parts = <String>[
    if (ops > 0) '$ops queued ${ops == 1 ? 'action' : 'actions'}',
    if (points > 0) '$points GPS ${points == 1 ? 'point' : 'points'}',
  ];
  final verb = (ops + points) == 1 ? 'has' : 'have';
  return '${parts.join(' and ')} $verb not synced yet. Signing out deletes '
      'them from this phone. Go online and wait for sync to keep them.';
}
