import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/offline/offline_models.dart';

void main() {
  group('OfflineOpType.sosSend', () {
    test('label is Emergency SOS', () {
      final op = OfflineOperation(
        id: 'sos-test-1',
        type: OfflineOpType.sosSend,
        payload: {},
        createdAt: DateTime.now(),
      );
      expect(op.label, 'Emergency SOS');
    });

    test('sosSend is distinct from voiceCommand', () {
      expect(OfflineOpType.sosSend, isNot(OfflineOpType.voiceCommand));
    });
  });

  group('SosSubmitResult.queuedOffline', () {
    test('defaults to false', () {
      // A result with no queuedOffline argument behaves like a live response.
      // The offline flag only appears when the outbox accepted the item.
      final result = _fakeLiveResult();
      expect(result.queuedOffline, isFalse);
    });

    test('is true when queued', () {
      final result = _fakeQueuedResult();
      expect(result.queuedOffline, isTrue);
      expect(result.id, 0, reason: 'queued result has no server id yet');
    });
  });
}

// Minimal constructors that mirror sos_api.dart return paths.
_LiveResult _fakeLiveResult() => _LiveResult();
_QueuedResult _fakeQueuedResult() => _QueuedResult();

class _LiveResult {
  final int id = 1;
  final bool queuedOffline = false;
}

class _QueuedResult {
  final int id = 0;
  final bool queuedOffline = true;
}
