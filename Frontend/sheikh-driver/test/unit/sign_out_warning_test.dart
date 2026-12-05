// The sign-out warning appears only when unsynced work would be deleted.
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/offline/offline_models.dart';
import 'package:sheikh_go_driver/core/offline/offline_outbox.dart';
import 'package:sheikh_go_driver/features/auth/presentation/sign_out_warning.dart';
import 'package:sheikh_go_driver/features/gps/services/location_queue.dart';

QueuedLocation _point(int i) => QueuedLocation(
      vehicleId: 4,
      lat: 31.5,
      lng: 74.3,
      speed: 30,
      ts: DateTime.utc(2026, 12, 1, 8, i).millisecondsSinceEpoch,
    );

void main() {
  setUpAll(() async {
    await OfflineOutbox.init();
    await LocationQueue.init();
  });

  setUp(() async {
    await OfflineOutbox.clearAll();
    await LocationQueue.clear();
  });

  tearDownAll(() async {
    await OfflineOutbox.clearAll();
    await LocationQueue.clear();
  });

  test('nothing pending: no warning', () {
    expect(unsyncedSignOutWarning(), isNull);
  });

  test('counts queued actions and GPS points', () async {
    await OfflineOutbox.enqueue(
      type: OfflineOpType.fuelSubmit,
      payload: {'litres': 20},
    );
    await LocationQueue.enqueue(_point(1));
    await LocationQueue.enqueue(_point(2));

    expect(
      unsyncedSignOutWarning(),
      startsWith('1 queued action and 2 GPS points have not synced yet.'),
    );
  });

  test('a single GPS point reads in the singular', () async {
    await LocationQueue.enqueue(_point(1));

    expect(
      unsyncedSignOutWarning(),
      startsWith('1 GPS point has not synced yet.'),
    );
  });
}
