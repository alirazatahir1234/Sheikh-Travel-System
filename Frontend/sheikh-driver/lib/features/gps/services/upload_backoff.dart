import 'dart:math';

/// Exponential backoff with jitter for GPS uploads. After a failed upload the
/// tracker queues fixes instead of hitting a down server twice every ~8 s.
class UploadBackoff {
  UploadBackoff({
    this.base = const Duration(seconds: 10),
    this.max = const Duration(minutes: 5),
    Random? random,
    DateTime Function()? now,
  })  : _random = random ?? Random(),
        _now = now ?? DateTime.now;

  final Duration base;
  final Duration max;
  final Random _random;
  final DateTime Function() _now;

  int _failures = 0;
  DateTime? _until;

  int get failures => _failures;

  /// True while uploads should be skipped (fixes are queued instead).
  bool get isWaiting {
    final until = _until;
    return until != null && _now().isBefore(until);
  }

  /// Doubles the wait each failure (10 s, 20 s, 40 s … capped at [max]),
  /// then picks a random point in the upper half so phones don't retry in
  /// lock-step after an outage.
  Duration recordFailure() {
    _failures++;
    final exponent = min(_failures - 1, 20);
    final raw = base.inMilliseconds * pow(2, exponent);
    final capped = min(raw, max.inMilliseconds).toInt();
    final jittered = capped ~/ 2 + _random.nextInt(capped ~/ 2 + 1);
    final delay = Duration(milliseconds: jittered);
    _until = _now().add(delay);
    return delay;
  }

  void recordSuccess() {
    _failures = 0;
    _until = null;
  }
}
