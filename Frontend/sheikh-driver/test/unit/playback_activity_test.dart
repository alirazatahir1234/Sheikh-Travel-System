import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/playback/playback_activity.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/playback/playback_helpers.dart';

void main() {
  final t0 = DateTime.utc(2026, 12, 11, 7);
  HistoryReplayPoint p(int min, double kmh, {bool? ign = true}) =>
      HistoryReplayPoint(
        timestamp: t0.add(Duration(minutes: min)),
        latitude: 32.26 + min * 0.001,
        longitude: 74.66,
        speedKmh: kmh,
        ignition: ign,
      );

  group('classifyActivity', () {
    test('bands by speed, standing split by ignition', () {
      expect(classifyActivity(p(0, 95), overspeedKmh: 90),
          PlaybackActivity.overspeed);
      expect(classifyActivity(p(0, 40), overspeedKmh: 90),
          PlaybackActivity.moving);
      expect(
          classifyActivity(p(0, 10), overspeedKmh: 90), PlaybackActivity.slow);
      expect(
          classifyActivity(p(0, 0), overspeedKmh: 90), PlaybackActivity.idle);
      expect(classifyActivity(p(0, 0, ign: false), overspeedKmh: 90),
          PlaybackActivity.stopped);
    });

    test('uses the vehicle limit, not the default', () {
      expect(classifyActivity(p(0, 45), overspeedKmh: 40),
          PlaybackActivity.overspeed);
    });
  });

  test('spans are positioned by time and cover the whole trip', () {
    // 0–6 min moving, 6–10 idle.
    final pts = [p(0, 40), p(6, 0), p(10, 0)];
    final spans = buildActivitySpans(pts, overspeedKmh: 90);
    expect(spans.map((s) => s.activity),
        [PlaybackActivity.moving, PlaybackActivity.idle]);
    expect(spans.first.startFraction, 0);
    expect(spans.first.endFraction, closeTo(0.6, 1e-9));
    expect(spans.last.endFraction, 1);
  });

  test('idle pins only for idling of at least two minutes', () {
    final pts = [p(0, 40), p(1, 0), p(2, 30), p(3, 0), p(7, 0), p(8, 30)];
    final idle = buildIdleSpans(pts, overspeedKmh: 90);
    expect(idle, hasLength(1));
    expect(idle.single.minutes, 5);
    expect(idle.single.startIndex, 3);
  });

  test('harsh events filter and are not counted as overspeed', () {
    final events = [
      TripEvent(time: t0, type: 'harsh_acceleration'),
      TripEvent(time: t0, type: 'alarm', label: 'Harsh braking'),
      TripEvent(time: t0, type: 'deviceOverspeed'),
    ];
    expect(filterEvents(events, TripEventFilter.harsh), hasLength(2));
    expect(filterEvents(events, TripEventFilter.overspeed).single.type,
        'deviceOverspeed');
  });

  test('overspeed threshold comes from the vehicle when set', () {
    expect(resolveOverspeedKmh(null), defaultOverspeedKmh);
    const bundle = HistoryReplayBundle(
      route: [],
      playback: [],
      vehicle: TripDeviceContext(vehicleId: 1, speedLimitKmh: 60),
    );
    expect(resolveOverspeedKmh(bundle), 60);
  });
}
