import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/startup/store_recovery.dart';

void main() {
  test('a store that opens first time reports nothing', () async {
    var opens = 0;
    final errors = <Object>[];
    await openStoreWithRecovery(
      'box',
      () async => opens++,
      onError: (e, _) => errors.add(e),
      deleteBox: (_) async => fail('must not delete a healthy box'),
    );
    expect(opens, 1);
    expect(errors, isEmpty);
  });

  test('a store that fails once is retried, not deleted', () async {
    var opens = 0;
    final errors = <Object>[];
    await openStoreWithRecovery(
      'box',
      () async {
        opens++;
        if (opens == 1) throw StateError('locked');
      },
      onError: (e, _) => errors.add(e),
      deleteBox: (_) async => fail('must not delete after a good retry'),
    );
    expect(opens, 2);
    expect(errors, hasLength(1));
  });

  test('a store that keeps failing is deleted and recreated', () async {
    var opens = 0;
    final deleted = <String>[];
    final errors = <Object>[];
    await openStoreWithRecovery(
      'gps_queue',
      () async {
        opens++;
        if (deleted.isEmpty) throw StateError('corrupt');
      },
      onError: (e, _) => errors.add(e),
      deleteBox: (name) async => deleted.add(name),
    );
    expect(deleted, ['gps_queue']);
    expect(opens, 3);
    expect(errors, hasLength(1), reason: 'the first failure is reported');
  });

  test('startup never throws even when recreating fails', () async {
    final errors = <Object>[];
    await openStoreWithRecovery(
      'box',
      () async => throw StateError('disk full'),
      onError: (e, _) => errors.add(e),
      deleteBox: (_) async {},
    );
    expect(errors, hasLength(2));
  });
}
