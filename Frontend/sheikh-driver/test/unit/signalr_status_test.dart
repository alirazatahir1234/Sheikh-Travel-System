import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/gps/services/signalr_service.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  test('currentStatus starts disconnected and follows the status stream',
      () async {
    final service = SignalRService.instance;
    expect(service.currentStatus, 'disconnected');

    final seen = <String>[];
    final sub = service.statusStream.listen(seen.add);
    await service.disconnect();
    await Future<void>.delayed(Duration.zero);
    await sub.cancel();

    expect(seen, ['disconnected']);
    expect(service.currentStatus, 'disconnected');
    expect(service.joinedVehicleId, isNull);
  });

  test('SOS alerts never go out on the connection status stream', () {
    // The Live screen printed "Live link sos" when an SOS overwrote the
    // link state; SOS now has its own stream.
    final src = File('lib/features/gps/services/signalr_service.dart')
        .readAsStringSync();
    expect(src, isNot(contains("_emitStatus('sos')")));
    expect(src, isNot(contains("_statusController.add('sos')")));
    expect(src, contains('_sosController.add('));
  });
}
