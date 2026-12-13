import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/alerts_screen.dart';

void main() {
  test('Active alerts: unacknowledged first, acknowledged after, order kept',
      () {
    final r = splitByAcknowledged<(int, bool)>(
      [(1, false), (2, true), (3, false), (4, true)],
      (a) => a.$2,
    );
    expect(r.needs.map((a) => a.$1), [1, 3]);
    expect(r.done.map((a) => a.$1), [2, 4]);
  });

  test('nothing acknowledged → everything needs attention', () {
    final r = splitByAcknowledged<int>([1, 2], (_) => false);
    expect(r.needs, [1, 2]);
    expect(r.done, isEmpty);
  });
}
