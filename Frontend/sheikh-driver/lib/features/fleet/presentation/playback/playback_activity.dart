import 'package:flutter/material.dart';

import '../../domain/fleet_models.dart';
import 'playback_helpers.dart';

/// What the vehicle was doing over a stretch of the trip — drives the
/// coloured activity bar under the speed graph and the speed-coloured route.
enum PlaybackActivity { moving, slow, idle, stopped, overspeed }

/// Below this the vehicle is standing (GPS drift stays under it).
const playbackStandingKmh = 3.0;

/// Moving but under this reads as "slow" (traffic, town streets).
const playbackSlowKmh = 20.0;

/// Idle shorter than this is a traffic light, not worth a map pin.
const playbackIdleMinMinutes = 2;

Color playbackActivityColor(PlaybackActivity a) => switch (a) {
      PlaybackActivity.moving => const Color(0xFF16A34A),
      PlaybackActivity.slow => const Color(0xFFF59E0B),
      PlaybackActivity.idle => const Color(0xFFEA580C),
      PlaybackActivity.stopped => const Color(0xFF94A3B8),
      PlaybackActivity.overspeed => const Color(0xFFDC2626),
    };

String playbackActivityLabel(PlaybackActivity a) => switch (a) {
      PlaybackActivity.moving => 'Normal',
      PlaybackActivity.slow => 'Slow',
      PlaybackActivity.idle => 'Idle',
      PlaybackActivity.stopped => 'Stopped',
      PlaybackActivity.overspeed => 'Overspeed',
    };

PlaybackActivity classifyActivity(
  HistoryReplayPoint p, {
  required double overspeedKmh,
}) {
  final v = p.speedKmh;
  if (v >= overspeedKmh) return PlaybackActivity.overspeed;
  if (v >= playbackSlowKmh) return PlaybackActivity.moving;
  if (v >= playbackStandingKmh) return PlaybackActivity.slow;
  // Standing: engine on is idling, off (or unknown) is stopped.
  return p.ignition == true ? PlaybackActivity.idle : PlaybackActivity.stopped;
}

/// One run of the same activity, as fractions (0..1) of the trip's duration.
class PlaybackActivitySpan {
  const PlaybackActivitySpan({
    required this.activity,
    required this.startFraction,
    required this.endFraction,
    required this.startIndex,
    required this.endIndex,
  });

  final PlaybackActivity activity;
  final double startFraction;
  final double endFraction;
  final int startIndex;
  final int endIndex;
}

/// Collapses the playback points into runs of the same activity, positioned
/// by time (not point count), so a long stop is as wide as it lasted.
List<PlaybackActivitySpan> buildActivitySpans(
  List<HistoryReplayPoint> points, {
  required double overspeedKmh,
}) {
  if (points.length < 2) return const [];
  final t0 = points.first.timestamp;
  final totalMs = points.last.timestamp.difference(t0).inMilliseconds;
  if (totalMs <= 0) return const [];
  double frac(DateTime t) =>
      (t.difference(t0).inMilliseconds / totalMs).clamp(0.0, 1.0);

  final spans = <PlaybackActivitySpan>[];
  var start = 0;
  var kind = classifyActivity(points.first, overspeedKmh: overspeedKmh);
  for (var i = 1; i < points.length; i++) {
    final k = classifyActivity(points[i], overspeedKmh: overspeedKmh);
    if (k == kind) continue;
    spans.add(PlaybackActivitySpan(
      activity: kind,
      startFraction: frac(points[start].timestamp),
      endFraction: frac(points[i].timestamp),
      startIndex: start,
      endIndex: i,
    ));
    start = i;
    kind = k;
  }
  spans.add(PlaybackActivitySpan(
    activity: kind,
    startFraction: frac(points[start].timestamp),
    endFraction: 1,
    startIndex: start,
    endIndex: points.length - 1,
  ));
  return spans;
}

/// An idling stretch (engine on, standing) long enough to pin on the map.
class PlaybackIdleSpan {
  const PlaybackIdleSpan({
    required this.start,
    required this.end,
    required this.latitude,
    required this.longitude,
    required this.startIndex,
  });

  final DateTime start;
  final DateTime end;
  final double latitude;
  final double longitude;
  final int startIndex;

  int get minutes => end.difference(start).inMinutes;
}

List<PlaybackIdleSpan> buildIdleSpans(
  List<HistoryReplayPoint> points, {
  required double overspeedKmh,
  int minMinutes = playbackIdleMinMinutes,
}) {
  final out = <PlaybackIdleSpan>[];
  for (final s in buildActivitySpans(points, overspeedKmh: overspeedKmh)) {
    if (s.activity != PlaybackActivity.idle) continue;
    final a = points[s.startIndex];
    final b = points[s.endIndex];
    if (b.timestamp.difference(a.timestamp).inMinutes < minMinutes) continue;
    out.add(PlaybackIdleSpan(
      start: a.timestamp,
      end: b.timestamp,
      latitude: a.latitude,
      longitude: a.longitude,
      startIndex: s.startIndex,
    ));
  }
  return out;
}

/// Minutes spent in each activity — feeds the "Idle" KPI when the API has none.
Map<PlaybackActivity, int> activityMinutes(
  List<HistoryReplayPoint> points, {
  required double overspeedKmh,
}) {
  final out = {for (final a in PlaybackActivity.values) a: 0};
  if (points.length < 2) return out;
  final totalMs =
      points.last.timestamp.difference(points.first.timestamp).inMilliseconds;
  for (final s in buildActivitySpans(points, overspeedKmh: overspeedKmh)) {
    final ms = ((s.endFraction - s.startFraction) * totalMs).round();
    out[s.activity] = out[s.activity]! + ms ~/ 60000;
  }
  return out;
}

/// Event positions on the bar, as fractions of the trip.
List<({double fraction, Color color})> eventTicks(
  List<HistoryReplayPoint> points,
  List<TripEvent> events,
  List<TripStop> stops,
) {
  if (points.length < 2) return const [];
  final t0 = points.first.timestamp;
  final totalMs = points.last.timestamp.difference(t0).inMilliseconds;
  if (totalMs <= 0) return const [];
  double? frac(DateTime t) {
    final f = t.difference(t0).inMilliseconds / totalMs;
    return f < 0 || f > 1 ? null : f;
  }

  final ticks = <({double fraction, Color color})>[];
  for (final e in events) {
    final f = frac(e.time);
    if (f != null)
      ticks.add((fraction: f, color: eventTickColor(e.type, e.label)));
  }
  for (final s in stops) {
    final f = frac(s.startTime);
    if (f != null) ticks.add((fraction: f, color: const Color(0xFF0E4B52)));
  }
  return ticks;
}

Color eventTickColor(String type, String? label) {
  final t = '${type.toLowerCase()} ${(label ?? '').toLowerCase()}';
  if (t.contains('sos') || t.contains('panic') || t.contains('overspeed')) {
    return const Color(0xFFDC2626);
  }
  if (isHarshEventType(type, label)) return const Color(0xFFB45309);
  if (t.contains('geofence')) return const Color(0xFF7C3AED);
  if (t.contains('ignition')) return const Color(0xFF0F172A);
  return const Color(0xFF64748B);
}

/// Overspeed threshold: the vehicle's speed rule from the API, else the default.
double resolveOverspeedKmh(HistoryReplayBundle? bundle) {
  final limit = bundle?.vehicle?.speedLimitKmh;
  return limit != null && limit > 0 ? limit : defaultOverspeedKmh;
}
