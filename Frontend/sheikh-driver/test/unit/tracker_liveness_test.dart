import 'dart:io';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/gps/services/tracker_liveness.dart';

void main() {
  late Directory tmp;

  setUp(() async {
    tmp = await Directory.systemTemp.createTemp('tracker_liveness_test');
    TrackerLiveness.overrideDir = tmp;
  });

  tearDown(() async {
    TrackerLiveness.overrideDir = null;
    if (await tmp.exists()) await tmp.delete(recursive: true);
  });

  group('TrackerLiveness', () {
    test('touch() records a recent beat', () async {
      await TrackerLiveness.touch();
      final beat = await TrackerLiveness.lastBeatMs();
      expect(beat, isNotNull);
      final age = DateTime.now().toUtc().millisecondsSinceEpoch - beat!;
      expect(age, lessThan(5000));
    });

    test('foregroundAlive() is true right after touch', () async {
      await TrackerLiveness.touch();
      expect(await TrackerLiveness.foregroundAlive(), isTrue);
    });

    test('clear() removes the beat and foregroundAlive() goes false', () async {
      await TrackerLiveness.touch();
      await TrackerLiveness.clear();
      expect(await TrackerLiveness.lastBeatMs(), isNull);
      expect(await TrackerLiveness.foregroundAlive(), isFalse);
    });

    test('a stale beat reads as not alive', () async {
      // Write a timestamp well past the fresh window by hand.
      final old = DateTime.now().toUtc().millisecondsSinceEpoch -
          (TrackerLiveness.freshWindow.inMilliseconds + 60000);
      await File('${tmp.path}/gps_fg.lock').writeAsString(old.toString());
      expect(await TrackerLiveness.foregroundAlive(), isFalse);
      expect(await TrackerLiveness.lastBeatMs(), old);
    });

    test('no file means not alive', () async {
      expect(await TrackerLiveness.lastBeatMs(), isNull);
      expect(await TrackerLiveness.foregroundAlive(), isFalse);
    });
  });
}
