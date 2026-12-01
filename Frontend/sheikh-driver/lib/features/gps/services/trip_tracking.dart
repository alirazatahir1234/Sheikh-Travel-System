import 'package:dio/dio.dart';

import '../../trips/domain/trip_model.dart';
import 'background_gps_tracker.dart';
import 'gps_session_store.dart';

/// Trip actions after which the trip is running and must be tracked.
bool tripActionStartsTracking(String action) =>
    action == 'Accept' || action == 'Start';

/// Trip actions after which the trip is over and tracking must stop.
bool tripActionEndsTracking(String action) =>
    action == 'Complete' || action == 'Reject';

/// Starts live tracking for [trip] when it has a vehicle. Does nothing when
/// the tracker already follows that vehicle. Returns a message to show when
/// tracking could not start (permission denied, location off).
Future<String?> startTripTracking({
  required BackgroundGpsTracker tracker,
  required Trip trip,
  required Dio dio,
  Future<bool> Function()? onBackgroundLocationDisclosure,
}) async {
  final vehicleId = trip.vehicleId;
  if (vehicleId == null) return null;
  if (tracker.isTracking && GpsSessionStore.vehicleId == vehicleId) {
    return null;
  }
  return tracker.start(
    vehicleId: vehicleId,
    bookingId: trip.bookingId ?? trip.id,
    dio: dio,
    onBackgroundLocationDisclosure: onBackgroundLocationDisclosure,
  );
}

/// Tracking follows the trip: starts after Accept / Start, stops after
/// Complete / Reject (also when the action was queued offline). Returns a
/// message when tracking should have started but could not.
Future<String?> syncTripTracking({
  required String action,
  required BackgroundGpsTracker tracker,
  required Trip trip,
  required Dio dio,
  Future<bool> Function()? onBackgroundLocationDisclosure,
}) async {
  if (tripActionEndsTracking(action)) {
    await stopTripTracking(tracker: tracker, trip: trip);
    return null;
  }
  if (!tripActionStartsTracking(action)) return null;
  return startTripTracking(
    tracker: tracker,
    trip: trip,
    dio: dio,
    onBackgroundLocationDisclosure: onBackgroundLocationDisclosure,
  );
}

/// Stops tracking when it follows [trip]'s vehicle (another trip's tracking
/// is left alone).
Future<void> stopTripTracking({
  required BackgroundGpsTracker tracker,
  required Trip trip,
}) async {
  if (!tracker.isTracking) return;
  final tracked = GpsSessionStore.vehicleId;
  if (tracked != null && trip.vehicleId != null && tracked != trip.vehicleId) {
    return;
  }
  await tracker.stop();
}
