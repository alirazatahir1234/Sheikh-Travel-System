import 'package:flutter/material.dart' show Color;
import 'package:intl/intl.dart';

import '../domain/fleet_models.dart';

/// Minimum distance to treat a GPS segment as a moving trip (matches backend).
const minMovingTripDistanceKm = 0.2;

/// Motion vs idle segments — not the same as Completed/Active lifecycle status.
enum TripListFilter { moving, stops, all }

bool isMovingTrip(GpsTrip t) => t.distanceKm >= minMovingTripDistanceKm;

bool isStopTrip(GpsTrip t) =>
    t.distanceKm < minMovingTripDistanceKm ||
    (t.status ?? '').toLowerCase() == 'stop';

List<GpsTrip> filterTrips(List<GpsTrip> trips, TripListFilter filter) {
  switch (filter) {
    case TripListFilter.moving:
      return trips.where(isMovingTrip).toList();
    case TripListFilter.stops:
      return trips.where(isStopTrip).toList();
    case TripListFilter.all:
      return trips;
  }
}

String tripFilterCountLabel({
  required int visible,
  required int total,
  required TripListFilter filter,
}) {
  final kind = switch (filter) {
    TripListFilter.moving => 'motion trips',
    TripListFilter.stops => 'stops',
    TripListFilter.all => 'trips',
  };
  if (filter == TripListFilter.all || visible == total) {
    return '$total $kind';
  }
  return 'Showing $visible of $total ($kind)';
}

/// Plain-language helper under Motion | Stops | All (driver-friendly).
String tripFilterHelperText(TripListFilter filter) {
  switch (filter) {
    case TripListFilter.moving:
      return 'Trips where the vehicle moved. “Driven” means finished — not the same as this filter.';
    case TripListFilter.stops:
      return 'Parked or idle segments with little or no movement.';
    case TripListFilter.all:
      return 'All moving trips and stops in this date range.';
  }
}

String tripFilterTooltip(TripListFilter filter) {
  switch (filter) {
    case TripListFilter.moving:
      return 'Motion: distance ≥ 0.2 km. Status “Driven” only means the trip ended.';
    case TripListFilter.stops:
      return 'Stops: idle / near-zero distance segments.';
    case TripListFilter.all:
      return 'Show every trip and stop in the selected range.';
  }
}

/// Compact range KPIs for the trip list header.
String tripRangeSummaryLabel(List<GpsTrip> trips) {
  if (trips.isEmpty) return '';
  final moving = filterTrips(trips, TripListFilter.moving);
  final stops = filterTrips(trips, TripListFilter.stops);
  final km = moving.fold<double>(0, (s, t) => s + t.distanceKm);
  final parts = <String>[
    '${moving.length} motion',
    '${stops.length} ${stops.length == 1 ? 'stop' : 'stops'}',
    if (km > 0) '${km.toStringAsFixed(1)} km',
  ];
  return parts.join(' · ');
}

/// Short place label from a reverse-geocoded address (first meaningful segment).
String shortPlaceLabel(String? address, {String fallback = ''}) {
  final raw = (address ?? '').trim();
  if (raw.isEmpty) return fallback;
  // A bare "32.25581, 74.66" from the geocoder is not a place name.
  if (RegExp(r'^-?\d+(\.\d+)?(\s*,\s*-?\d+(\.\d+)?)?$').hasMatch(raw)) {
    return fallback;
  }
  final parts =
      raw.split(',').map((e) => e.trim()).where((e) => e.isNotEmpty).toList();
  if (parts.isEmpty) return fallback;
  if (parts.length >= 2 && parts.first.length <= 3) {
    return parts[1];
  }
  return parts.first;
}

String _coordLabel(double? lat, double? lng) {
  if (lat == null || lng == null || (lat == 0 && lng == 0)) return '';
  return '${lat.toStringAsFixed(5)}, ${lng.toStringAsFixed(5)}';
}

/// List-card route line: place names, round-trip, or GPS coords — never bare "Unknown".
({String primary, String? secondary, bool addressMissing}) formatTripRoute(
    GpsTrip t) {
  final startName = shortPlaceLabel(t.startAddress);
  final endName = shortPlaceLabel(t.endAddress);
  final startCoord = _coordLabel(t.startLatitude, t.startLongitude);
  final endCoord = _coordLabel(t.endLatitude, t.endLongitude);

  // No place name: say so, instead of printing raw coordinates on the card
  // (they are still on the detail page).
  final start = startName.isNotEmpty
      ? startName
      : (startCoord.isNotEmpty ? 'Unnamed location' : '');
  final end = endName.isNotEmpty
      ? endName
      : (endCoord.isNotEmpty ? 'Unnamed location' : '');

  final addressMissing = startName.isEmpty || endName.isEmpty;

  if (start.isEmpty && end.isEmpty) {
    return (
      primary: 'Location unavailable',
      secondary: t.hasStartCoords || t.hasEndCoords
          ? 'GPS coordinates available'
          : 'No GPS position for this trip',
      addressMissing: true,
    );
  }

  if (isStopTrip(t)) {
    return (
      primary: start.isNotEmpty ? start : end,
      secondary:
          addressMissing && startCoord.isNotEmpty ? 'GPS: $startCoord' : null,
      addressMissing: addressMissing,
    );
  }

  // Same road / same label → round trip
  if (start.isNotEmpty &&
      end.isNotEmpty &&
      start.toLowerCase() == end.toLowerCase()) {
    return (
      primary: start,
      secondary: addressMissing && startCoord.isNotEmpty
          ? '↻ Round trip · GPS: $startCoord'
          : '↻ Round trip',
      addressMissing: addressMissing,
    );
  }

  if (start.isEmpty) {
    return (
      primary: '→ $end',
      secondary: addressMissing
          ? (startCoord.isNotEmpty
              ? 'Start GPS: $startCoord'
              : 'Start address unavailable')
          : null,
      addressMissing: addressMissing,
    );
  }

  if (end.isEmpty) {
    return (
      primary: '$start →',
      secondary: addressMissing
          ? (endCoord.isNotEmpty
              ? 'End GPS: $endCoord'
              : 'End address unavailable')
          : null,
      addressMissing: addressMissing,
    );
  }

  return (
    primary: '$start → $end',
    secondary: addressMissing && (startCoord.isNotEmpty || endCoord.isNotEmpty)
        ? 'Address lookup incomplete'
        : null,
    addressMissing: addressMissing,
  );
}

String formatTripAvgSpeed(GpsTrip t) {
  if (!isMovingTrip(t)) return '—';
  return '${displayAvgSpeedKmh(t).toStringAsFixed(0)} km/h';
}

String formatTripMaxSpeed(GpsTrip t) {
  if (!isMovingTrip(t)) return '—';
  return '${displayMaxSpeedKmh(t).toStringAsFixed(0)} km/h';
}

double displayAvgSpeedKmh(GpsTrip t) {
  if (!isMovingTrip(t)) return 0;
  final hours = t.durationMinutes <= 0 ? 1 / 60.0 : t.durationMinutes / 60.0;
  final computed = t.distanceKm / hours;
  if (computed > 0) return computed;
  return t.avgSpeedKmh;
}

double displayMaxSpeedKmh(GpsTrip t) {
  if (!isMovingTrip(t)) return 0;
  final avg = displayAvgSpeedKmh(t);
  final max = t.maxSpeedKmh;
  return max >= avg ? max : avg;
}

String tripStatusLabel(GpsTrip t) {
  if (isStopTrip(t)) return 'Stop';
  final s = (t.status ?? '').trim().toLowerCase();
  // Prefer "Driven" over "Completed" so drivers don't confuse lifecycle
  // status with the Motion filter chip.
  if (s.isEmpty || s == 'completed' || s == 'done') return 'Driven';
  if (s == 'active' ||
      s == 'inprogress' ||
      s == 'in progress' ||
      s == 'ongoing') {
    return 'In progress';
  }
  return (t.status ?? '').trim();
}

/// Badge colour that matches what the label says: a stop is amber, a trip
/// still running is blue, a finished one green.
Color tripStatusColor(GpsTrip t) {
  if (isStopTrip(t)) return const Color(0xFFF59E0B);
  final s = (t.status ?? '').trim().toLowerCase();
  if (s == 'active' ||
      s == 'inprogress' ||
      s == 'in progress' ||
      s == 'ongoing') {
    return const Color(0xFF2563EB);
  }
  return const Color(0xFF16A34A);
}

/// Day header for the trip list: Today / Yesterday, else the date.
String tripDayLabel(DateTime localDay, {DateTime? now}) {
  final today = now ?? DateTime.now();
  final d = DateTime(localDay.year, localDay.month, localDay.day);
  final t = DateTime(today.year, today.month, today.day);
  final diff = t.difference(d).inDays;
  if (diff == 0) return 'Today';
  if (diff == 1) return 'Yesterday';
  return DateFormat(d.year == t.year ? 'EEE, d MMM' : 'EEE, d MMM yyyy')
      .format(d);
}

/// One day's worth of trips, newest day first, as the list renders them.
class TripDayGroup {
  const TripDayGroup({required this.day, required this.trips});

  final DateTime day;
  final List<GpsTrip> trips;

  double get distanceKm =>
      trips.fold<double>(0, (sum, t) => sum + t.distanceKm);

  int get movingCount => trips.where((t) => !isStopTrip(t)).length;
}

/// Groups by the day each trip STARTED, in the tenant's zone, so a trip that
/// runs past midnight stays under the day the driver began it.
List<TripDayGroup> groupTripsByDay(
  List<GpsTrip> trips,
  DateTime Function(DateTime) toLocal,
) {
  final order = <DateTime>[];
  final byDay = <DateTime, List<GpsTrip>>{};
  for (final t in trips) {
    final local = toLocal(t.startTime);
    final day = DateTime(local.year, local.month, local.day);
    final bucket = byDay.putIfAbsent(day, () {
      order.add(day);
      return <GpsTrip>[];
    });
    bucket.add(t);
  }
  return [
    for (final day in order) TripDayGroup(day: day, trips: byDay[day]!),
  ];
}

/// Human-readable trip id for cards — hide opaque / base64 tokens (e.g. MDAwMDBa).
String tripIdLabel(GpsTrip t) {
  final key = (t.tripKey ?? '').trim();
  if (key.isEmpty) return '';
  final parts = key.split(RegExp(r'[:|_-]'));
  final tail = parts.isNotEmpty ? parts.last : key;
  if (!_isHumanReadableTripId(tail)) return '';
  if (tail.length <= 10) return 'Trip $tail';
  return 'Trip ${tail.substring(tail.length - 8)}';
}

bool _isHumanReadableTripId(String s) {
  if (s.isEmpty || s.length > 12) return false;
  // Numeric ids (Traccar / internal) are fine to show.
  if (RegExp(r'^\d+$').hasMatch(s)) return true;
  // Short codes that include a digit (e.g. T1024) — reject pure letter blobs.
  return RegExp(r'^[A-Za-z0-9-]+$').hasMatch(s) && RegExp(r'\d').hasMatch(s);
}
