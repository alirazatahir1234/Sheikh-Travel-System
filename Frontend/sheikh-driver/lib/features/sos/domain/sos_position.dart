import 'package:geolocator/geolocator.dart';

/// A last-known fix older than this is not sent as an SOS location.
const sosMaxLastKnownAge = Duration(minutes: 2);

/// Picks the position to send with an SOS: a [live] fix when there is one,
/// else [lastKnown] only when it is recent. An hours-old cached position would
/// send help to the wrong place, so it is dropped (the SOS goes without one).
Position? chooseSosPosition({
  Position? live,
  Position? lastKnown,
  required DateTime now,
}) {
  if (live != null) return live;
  if (lastKnown == null) return null;
  final age = now.difference(lastKnown.timestamp);
  return age <= sosMaxLastKnownAge ? lastKnown : null;
}

/// Gets a fresh fix for an SOS (at most [timeout]), falling back to a recent
/// last-known position. Never asks for permission; returns null without one.
Future<Position?> currentSosPosition({
  Duration timeout = const Duration(seconds: 5),
}) async {
  try {
    final perm = await Geolocator.checkPermission();
    if (perm != LocationPermission.always &&
        perm != LocationPermission.whileInUse) {
      return null;
    }
    Position? lastKnown;
    try {
      lastKnown = await Geolocator.getLastKnownPosition();
    } catch (_) {}
    Position? live;
    try {
      live = await Geolocator.getCurrentPosition(
        desiredAccuracy: LocationAccuracy.high,
        timeLimit: timeout,
      );
    } catch (_) {}
    return chooseSosPosition(
      live: live,
      lastKnown: lastKnown,
      now: DateTime.now(),
    );
  } catch (_) {
    return null;
  }
}
