import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/offline/offline_models.dart';

void main() {
  group('OfflineOpType.sos', () {
    test('label is Emergency SOS', () {
      final op = OfflineOperation(
        id: 'sos-test-1',
        type: OfflineOpType.sos,
        payload: {},
        createdAt: DateTime.now(),
      );
      expect(op.label, 'Emergency SOS');
    });

    test('sos is distinct from voiceCommand', () {
      expect(OfflineOpType.sos, isNot(OfflineOpType.voiceCommand));
    });
  });
}
