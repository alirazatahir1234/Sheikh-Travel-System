import 'dart:math';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/gps/services/upload_backoff.dart';

/// Always picks the top of the jitter range, so delays are exact.
class _MaxRandom implements Random {
  @override
  int nextInt(int max) => max - 1;
  @override
  double nextDouble() => 1;
  @override
  bool nextBool() => true;
}

void main() {
  late DateTime now;
  UploadBackoff backoff() => UploadBackoff(
        random: _MaxRandom(),
        now: () => now,
      );

  setUp(() => now = DateTime.utc(2026, 12, 1, 9));

  test('no wait until something fails', () {
    expect(backoff().isWaiting, isFalse);
  });

  test('each failure doubles the wait, capped at 5 minutes', () {
    final b = backoff();
    final delays = [for (var i = 0; i < 8; i++) b.recordFailure().inSeconds];
    expect(delays, [10, 20, 40, 80, 160, 300, 300, 300]);
  });

  test('jitter keeps the wait in the upper half', () {
    final b = UploadBackoff(random: Random(1), now: () => now);
    for (var i = 0; i < 50; i++) {
      final d = b.recordFailure();
      final cap = min(10 * pow(2, min(i, 20)), 300) * 1000;
      expect(d.inMilliseconds, inInclusiveRange(cap ~/ 2, cap));
    }
  });

  test('uploads are skipped while waiting and resume after it', () {
    final b = backoff();
    b.recordFailure(); // 10 s
    expect(b.isWaiting, isTrue);
    now = now.add(const Duration(seconds: 9));
    expect(b.isWaiting, isTrue);
    now = now.add(const Duration(seconds: 2));
    expect(b.isWaiting, isFalse);
  });

  test('a success resets the backoff', () {
    final b = backoff();
    b
      ..recordFailure()
      ..recordFailure()
      ..recordSuccess();
    expect(b.isWaiting, isFalse);
    expect(b.failures, 0);
    expect(b.recordFailure().inSeconds, 10);
  });
}
