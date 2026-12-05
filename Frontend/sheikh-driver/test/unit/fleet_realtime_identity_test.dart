import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';
import 'package:sheikh_go_driver/features/fleet/services/fleet_realtime_service.dart';

/// The dispatcher socket belongs to one account: another account never
/// reuses it, and sign-out forgets who it was for.
void main() {
  final service = FleetRealtimeService.instance;

  setUp(() {
    // No token: connect records who it is for but never opens a socket.
    FlutterSecureStorage.setMockInitialValues({});
    AuthHeaderCache.invalidate();
  });

  tearDown(service.disconnect);

  test('connect remembers the account it connects for', () async {
    await service.connect(identity: '1:10');
    expect(service.identity, '1:10');
    expect(service.wantsConnection, isTrue);
    expect(service.currentStatus, 'no_token');
  });

  test('another account tears the old connection down first', () async {
    await service.connect(identity: '1:10');
    final statuses = <String>[];
    final sub = service.connectionStatus.listen(statuses.add);
    await service.connect(identity: '2:20');
    await Future<void>.delayed(Duration.zero);
    await sub.cancel();

    expect(service.identity, '2:20');
    expect(service.wantsConnection, isTrue);
    // The implicit disconnect ran before the new attempt.
    expect(statuses.first, 'disconnected');
  });

  test('same account again keeps the connection', () async {
    await service.connect(identity: '1:10');
    final statuses = <String>[];
    final sub = service.connectionStatus.listen(statuses.add);
    await service.connect(identity: '1:10');
    await Future<void>.delayed(Duration.zero);
    await sub.cancel();

    expect(service.identity, '1:10');
    expect(statuses, isNot(contains('disconnected')));
  });

  test('disconnect forgets the account and its live state', () async {
    await service.connect(identity: '1:10');
    await service.disconnect();

    expect(service.identity, isNull);
    expect(service.wantsConnection, isFalse);
    expect(service.lastLocationAt, isNull);
    expect(service.currentStatus, 'disconnected');
  });

  test('a connect still starting when sign-out happens stops itself', () async {
    final connecting = service.connect(identity: '1:10');
    await service.disconnect();
    await connecting;

    expect(service.identity, isNull);
    expect(service.wantsConnection, isFalse);
    // The stale attempt did not overwrite the signed-out status.
    expect(service.currentStatus, 'disconnected');
  });
}
