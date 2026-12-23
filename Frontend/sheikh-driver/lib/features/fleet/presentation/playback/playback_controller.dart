import 'dart:async';
import 'dart:developer' as developer;

import 'package:flutter/foundation.dart';
import 'package:flutter/scheduler.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../domain/fleet_models.dart';
import 'playback_helpers.dart';

class PlaybackController {
  PlaybackController({required TickerProvider vsync}) {
    _ticker = vsync.createTicker(_onTick);
  }

  late final Ticker _ticker;
  List<HistoryReplayPoint> _points = const [];
  bool _playing = false;
  // Default to 60× so a full trip replays in a usable time; 1× is still
  // reachable from the speed cycle for frame-by-frame review.
  double _speed = 60;
  int _index = 0;

  /// When set, playback stops at this index (inclusive) instead of trip end.
  int? _playUntilIndex;
  DateTime? _virtualTime;
  Duration? _lastElapsed;
  LatLng? _displayPosition;
  double? _displayHeading;

  /// When on, long stationary gaps (a parked vehicle) are fast-forwarded
  /// instead of played through in virtual real time, so a 30‑minute stop does
  /// not cost minutes of staring at a still marker even at the speed cap.
  bool _skipStops = true;

  /// A time gap longer than this between two fixes is treated as a stop.
  static const _stopGapThreshold = Duration(seconds: 90);

  /// How long the playback dwells inside a skipped stop before jumping on.
  static const _stopDwell = Duration(milliseconds: 2500);

  bool get playing => _playing;
  bool get skipStops => _skipStops;
  double get speed => _speed;
  int get index => _index;
  int? get playUntilIndex => _playUntilIndex;
  DateTime? get virtualTime => _virtualTime;
  LatLng? get displayPosition => _displayPosition;
  double? get displayHeading => _displayHeading;
  List<HistoryReplayPoint> get points => _points;

  void Function()? onChanged;
  void Function()? onFinished;

  void setPoints(List<HistoryReplayPoint> points) {
    _points = points;
    _index = 0;
    _playUntilIndex = null;
    _virtualTime = points.isEmpty ? null : points.first.timestamp;
    _displayPosition = points.isEmpty
        ? null
        : LatLng(points.first.latitude, points.first.longitude);
    _displayHeading = points.isEmpty ? null : points.first.heading;
    _emitChanged();
  }

  /// Restrict upcoming play to `[current … untilIndex]` (inclusive). Null = full trip.
  void setPlayUntilIndex(int? untilIndex) {
    if (untilIndex == null || _points.isEmpty) {
      _playUntilIndex = null;
      return;
    }
    _playUntilIndex = untilIndex.clamp(0, _points.length - 1);
  }

  void clearPlayUntil() => _playUntilIndex = null;

  void setSpeed(double speed) {
    _speed = speed;
    developer.log('playback_speed_change', name: 'playback', error: '$speed');
    _emitChanged();
  }

  void setSkipStops(bool value) {
    if (_skipStops == value) return;
    _skipStops = value;
    _emitChanged();
  }

  /// Fast-forwards the virtual clock out of a long stationary gap once it has
  /// dwelt there briefly, so parked time is shown but not played in full.
  DateTime _compressStops(DateTime t) {
    if (!_skipStops || _points.length < 2) return t;
    final right = lowerBoundPlaybackIndex(_points, t);
    if (right <= 0 || right >= _points.length) return t;
    final from = _points[right - 1];
    final to = _points[right];
    final gap = to.timestamp.difference(from.timestamp);
    if (gap <= _stopGapThreshold) return t;
    // Inside a stop: allow a short dwell, then jump to the end of the gap.
    if (t.difference(from.timestamp) <= _stopDwell) return t;
    return to.timestamp;
  }

  @visibleForTesting
  DateTime compressStopsForTest(DateTime t) => _compressStops(t);

  void togglePlayPause() {
    if (_playing) {
      pause();
      return;
    }
    play();
  }

  /// Starts the ticker. Returns false when there are fewer than 2 points.
  /// Pass [untilIndex] to play a segment that ends at that index (inclusive).
  bool play({int? untilIndex}) {
    if (_points.length < 2) {
      developer.log(
        'playback_start_rejected',
        name: 'playback',
        error: 'need_at_least_2_points',
      );
      return false;
    }
    if (untilIndex != null) {
      setPlayUntilIndex(untilIndex);
    }
    final endBound = _effectiveEndIndex();
    if (_index >= endBound) {
      if (_playUntilIndex != null) {
        // Segment already at/past end — do not restart full trip.
        return false;
      }
      seekToIndex(0);
    }
    _playing = true;
    _lastElapsed = null;
    unawaited(_ticker.start());
    developer.log(
      'playback_start',
      name: 'playback',
      error: _playUntilIndex == null ? 'full' : 'until_$_playUntilIndex',
    );
    _emitChanged();
    return true;
  }

  void pause() {
    _playing = false;
    _ticker.stop();
    _lastElapsed = null;
    developer.log('playback_pause', name: 'playback');
    _snapToNearestPoint();
    _emitChanged();
  }

  void stop() {
    _playing = false;
    _ticker.stop();
    _lastElapsed = null;
    _playUntilIndex = null;
    developer.log('playback_stop', name: 'playback');
    seekToIndex(0);
  }

  int _effectiveEndIndex() {
    final until = _playUntilIndex;
    if (until == null) return _points.length - 1;
    return until.clamp(0, _points.length - 1);
  }

  void _finishAtBound(int endIndex) {
    final p = _points[endIndex];
    _virtualTime = p.timestamp;
    _index = endIndex;
    _displayPosition = LatLng(p.latitude, p.longitude);
    _displayHeading = p.heading;
    _playing = false;
    _ticker.stop();
    _lastElapsed = null;
    onFinished?.call();
  }

  void seekToIndex(int index) {
    if (_points.isEmpty) return;
    _index = index.clamp(0, _points.length - 1);
    final p = _points[_index];
    _virtualTime = p.timestamp;
    _displayPosition = LatLng(p.latitude, p.longitude);
    _displayHeading = p.heading;
    _emitChanged();
  }

  void seekToTimestamp(DateTime time) {
    if (_points.isEmpty) return;
    _virtualTime = time;
    _applyVirtualTimeState();
    _emitChanged();
  }

  void dispose() {
    _ticker.dispose();
  }

  void _onTick(Duration elapsed) {
    if (!_playing || _points.length < 2) return;
    final prevElapsed = _lastElapsed;
    _lastElapsed = elapsed;
    if (prevElapsed == null) return;

    final delta = elapsed - prevElapsed;
    if (delta <= Duration.zero) return;
    final baseTime = _virtualTime ?? _points[_index].timestamp;
    final advanced = baseTime.add(
      Duration(
        microseconds: (delta.inMicroseconds * _speed).round(),
      ),
    );
    _virtualTime = _compressStops(advanced);
    _applyVirtualTimeState();
    _emitChanged();
  }

  void _applyVirtualTimeState() {
    if (_points.isEmpty || _virtualTime == null) return;
    final first = _points.first.timestamp;
    final endIndex = _effectiveEndIndex();
    final last = _points[endIndex].timestamp;
    if (_virtualTime!.isBefore(first)) {
      _virtualTime = first;
      _index = 0;
      _displayPosition =
          LatLng(_points.first.latitude, _points.first.longitude);
      _displayHeading = _points.first.heading;
      return;
    }
    if (_virtualTime!.isAtSameMomentAs(last) || _virtualTime!.isAfter(last)) {
      _finishAtBound(endIndex);
      return;
    }

    final right =
        lowerBoundPlaybackIndex(_points, _virtualTime!).clamp(0, endIndex);
    final left = (right - 1).clamp(0, endIndex);
    final from = _points[left];
    final to = _points[right];
    final totalUs = to.timestamp.difference(from.timestamp).inMicroseconds;
    final partUs = _virtualTime!.difference(from.timestamp).inMicroseconds;
    final t = totalUs <= 0 ? 0.0 : (partUs / totalUs).clamp(0.0, 1.0);

    final lat = from.latitude + (to.latitude - from.latitude) * t;
    final lng = from.longitude + (to.longitude - from.longitude) * t;
    final heading =
        _lerpHeading(from.heading ?? 0, to.heading ?? from.heading ?? 0, t);

    _index = left;
    _displayPosition = LatLng(lat, lng);
    _displayHeading = heading;
  }

  double _lerpHeading(double from, double to, double t) {
    var delta = to - from;
    while (delta > 180) {
      delta -= 360;
    }
    while (delta < -180) {
      delta += 360;
    }
    return from + delta * t;
  }

  void _snapToNearestPoint() {
    if (_points.isEmpty || _virtualTime == null) return;
    _index = indexForTimestamp(_points, _virtualTime!);
    final p = _points[_index];
    _virtualTime = p.timestamp;
    _displayPosition = LatLng(p.latitude, p.longitude);
    _displayHeading = p.heading;
  }

  void _emitChanged() {
    onChanged?.call();
  }
}
