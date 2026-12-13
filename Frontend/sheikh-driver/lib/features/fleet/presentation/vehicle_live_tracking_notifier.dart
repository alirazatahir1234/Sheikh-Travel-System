import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../../core/time/tenant_time.dart';
import '../../auth/data/session_scope.dart';
import '../data/fleet_api.dart';
import '../domain/fleet_models.dart';
import '../domain/gps_freshness.dart';

/// Most points drawn for today's trail; longer days are thinned evenly.
const kMaxTrailPoints = 1500;

/// Today's GPS trail for one vehicle (company midnight → now), oldest first.
/// Invalid fixes are dropped. Failure (e.g. no GPS.View) surfaces as an
/// error so the screen can show the map without a trail.
final vehicleTodayTrailProvider = FutureProvider.autoDispose
    .family<List<LatLng>, int>((ref, vehicleId) async {
  if (ref.keepAliveForSessionFor(const Duration(minutes: 1)) == null) {
    throw StateError('Not signed in');
  }
  final now = DateTime.now();
  final (from, _) = TenantTime.dayBoundsUtc(now);
  final points = await ref
      .read(fleetApiProvider)
      .getHistory(vehicleId, from: from, to: now);
  return trailFromPositions(points);
});

/// Today's distance / stops / drive time for the trip summary row.
final vehicleTodaySummaryProvider = FutureProvider.autoDispose
    .family<TripAnalyticsSummary, int>((ref, vehicleId) async {
  if (ref.keepAliveForSessionFor(const Duration(minutes: 2)) == null) {
    throw StateError('Not signed in');
  }
  final now = DateTime.now();
  final (from, _) = TenantTime.dayBoundsUtc(now);
  final bundle = await ref
      .read(fleetApiProvider)
      .getTripAnalytics(vehicleId, from: from, to: now);
  return bundle.summary;
});

/// Sorted, valid, thinned trail points.
List<LatLng> trailFromPositions(List<GpsPosition> positions) {
  final valid = positions
      .where(
          (p) => p.isGpsValid && hasValidFleetCoords(p.latitude, p.longitude))
      .toList()
    ..sort((a, b) => a.timestamp.compareTo(b.timestamp));
  if (valid.length <= kMaxTrailPoints) {
    return [for (final p in valid) LatLng(p.latitude, p.longitude)];
  }
  final step = valid.length / kMaxTrailPoints;
  final out = <LatLng>[];
  for (var i = 0.0; i < valid.length; i += step) {
    final p = valid[i.floor()];
    out.add(LatLng(p.latitude, p.longitude));
  }
  final last = valid.last;
  out.add(LatLng(last.latitude, last.longitude));
  return out;
}

/// Appends the live position to the trail when it has moved on from the
/// last recorded point (≈ 5 m), so the line reaches the marker.
List<LatLng> trailWithLivePoint(List<LatLng> trail, LatLng? live) {
  if (live == null) return trail;
  if (trail.isEmpty) return trail;
  final last = trail.last;
  final dLat = (last.latitude - live.latitude).abs();
  final dLng = (last.longitude - live.longitude).abs();
  if (dLat < 0.00005 && dLng < 0.00005) return trail;
  return [...trail, live];
}

/// "5h 20m", "45m", "0m".
String formatDriveMinutes(int minutes) {
  if (minutes <= 0) return '0m';
  final h = minutes ~/ 60;
  final m = minutes % 60;
  if (h == 0) return '${m}m';
  return m == 0 ? '${h}h' : '${h}h ${m}m';
}

/// "142 km", "8.4 km".
String formatTripKm(double km) {
  if (km <= 0) return '0 km';
  return km < 10
      ? '${km.toStringAsFixed(1)} km'
      : '${km.toStringAsFixed(0)} km';
}
