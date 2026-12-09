import '../../lib/features/guardian_ai/data/guardian_offline_theft_queue.dart';

void main() {
  final t0 = DateTime.utc(2026, 12, 8, 10, 0, 0);
  final first = PendingTheftReport(
    vehicleId: 12,
    plateNumber: 'LEA-123',
    queuedAtUtc: t0,
    notes: 'Queued offline',
  );
  final duplicate = PendingTheftReport(
    vehicleId: 12,
    plateNumber: 'LEA-123',
    queuedAtUtc: t0.add(const Duration(minutes: 1)),
    notes: 'Updated note',
  );
  final second = PendingTheftReport(
    vehicleId: 19,
    plateNumber: 'BWY-217',
    queuedAtUtc: t0.add(const Duration(minutes: 2)),
  );

  var queue = GuardianOfflineTheftQueue.enqueue(const [], first);
  queue = GuardianOfflineTheftQueue.enqueue(queue, duplicate);
  queue = GuardianOfflineTheftQueue.enqueue(queue, second);

  if (queue.length != 2) {
    throw StateError('Expected 2 deduplicated reports, got ${queue.length}');
  }

  final encoded = GuardianOfflineTheftQueue.encode(queue);
  final decoded = GuardianOfflineTheftQueue.decode(encoded);
  if (decoded.length != 2 || decoded.first.notes != 'Updated note') {
    throw StateError('Round-trip encode/decode mismatch');
  }

  final afterRemove = GuardianOfflineTheftQueue.removeVehicle(decoded, 12);
  if (afterRemove.length != 1 || afterRemove.single.vehicleId != 19) {
    throw StateError('Expected only vehicle 19 after removal');
  }

  if (GuardianOfflineTheftQueue.decode('not-valid-json').isNotEmpty) {
    throw StateError('Corrupt JSON should decode safely to empty list');
  }

  print('GuardianOfflineTheftQueue tests passed.');
}
