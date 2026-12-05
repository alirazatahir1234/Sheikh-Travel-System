// Sign-out runs fully and in order: device token unregistered and server
// session ended (with the Bearer, before credentials are cleared), then the
// shared-phone wipe. An expiry keeps the offline queue and calls no API.
import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/api/api_endpoints.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';
import 'package:sheikh_go_driver/core/offline/offline_models.dart';
import 'package:sheikh_go_driver/core/offline/offline_outbox.dart';
import 'package:sheikh_go_driver/core/offline/offline_sync_service.dart';
import 'package:sheikh_go_driver/core/offline/trips_cache.dart';
import 'package:sheikh_go_driver/core/time/tenant_time.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/data/crash_identity.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/gps/services/location_queue.dart';
import 'package:sheikh_go_driver/features/notifications/services/fcm_service.dart';

class _Call {
  _Call(this.method, this.path, this.headers, this.body);
  final String method;
  final String path;
  final Map<String, dynamic> headers;
  final Object? body;

  String? get authorization => headers['Authorization']?.toString();
}

/// Records every request; answers 200 unless [statusFor] says otherwise.
class _RecordingAdapter implements HttpClientAdapter {
  final calls = <_Call>[];
  int Function(RequestOptions options) statusFor = (_) => 200;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    calls.add(_Call(
      options.method,
      options.path,
      Map<String, dynamic>.from(options.headers),
      options.data,
    ));
    final status = statusFor(options);
    return ResponseBody.fromString(
      jsonEncode({'success': status < 400, 'data': <String, dynamic>{}}),
      status,
      headers: {
        Headers.contentTypeHeader: ['application/json'],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

/// Unsigned JWT: the restored session reads user and company from it.
/// Records what would be sent to Crashlytics (Low #8).
class _CrashSink implements CrashIdentitySink {
  String? userIdentifier;
  Map<String, Object> keys = {};
  int clears = 0;

  @override
  void set(String userIdentifier, Map<String, Object> keys) {
    this.userIdentifier = userIdentifier;
    this.keys = keys;
  }

  @override
  void clear() {
    clears++;
    userIdentifier = null;
    keys = {};
  }
}

String _jwt(Map<String, dynamic> claims) {
  String part(Map<String, dynamic> m) =>
      base64Url.encode(utf8.encode(jsonEncode(m))).replaceAll('=', '');
  return '${part({'alg': 'none'})}.${part(claims)}.sig';
}

final _accessToken = _jwt({'userId': 7, 'tenant_id': 3});

final _session = FleetSession(
  accessToken: _accessToken,
  refreshToken: 'R',
  userId: 7,
  tenantId: 3,
  displayName: 'Driver Seven',
  roles: [FleetRole.driver],
  permissions: FleetPermissions.driverDefaults,
  authMode: AuthMode.driver,
  driverId: 70,
  companyContext: const CompanyContext(
    companyId: 3,
    tenantId: 3,
    companyName: 'Company Three',
  ),
);

Future<void> _until(bool Function() condition) async {
  for (var i = 0; i < 200; i++) {
    if (condition()) return;
    await Future<void>.delayed(const Duration(milliseconds: 5));
  }
  fail('condition not reached');
}

void main() {
  late ProviderContainer container;
  late _RecordingAdapter adapter;
  late _CrashSink crash;
  late AuthRepository repo;

  setUpAll(() async {
    await OfflineOutbox.init();
    await TripsCache.init();
    await LocationQueue.init();
  });

  setUp(() async {
    FlutterSecureStorage.setMockInitialValues({
      'fleet_access_token': _accessToken,
      'fleet_refresh_token': 'R',
      'fleet_remember_me': 'true',
      'fleet_session_migrated': 'true',
      'fleet_session': jsonEncode(_session.toJson()),
    });
    AuthHeaderCache.invalidate();
    FcmService.instance.debugToken = 'fcm-1';

    await OfflineOutbox.clearAll();
    await TripsCache.clear();
    await LocationQueue.clear();
    final prefs = Hive.box<dynamic>('prefs');
    await prefs.put('local_data_owner', '3:7');
    await prefs.put(lastSuccessfulSyncAtPrefsKey, '2026-12-01T08:00:00Z');
    await prefs.put(lifetimeSyncedCountPrefsKey, 5);

    await OfflineOutbox.enqueue(
      type: OfflineOpType.fuelSubmit,
      payload: {'litres': 20},
    );
    await TripsCache.save([
      {'id': 1, 'status': 'Assigned'},
    ]);
    await LocationQueue.enqueue(QueuedLocation(
      vehicleId: 4,
      lat: 31.5,
      lng: 74.3,
      speed: 30,
      ts: DateTime.utc(2026, 12, 1).millisecondsSinceEpoch,
    ));

    crash = _CrashSink();
    CrashIdentity.sink = crash;
    adapter = _RecordingAdapter();
    container = ProviderContainer();
    container.read(dioProvider).httpClientAdapter = adapter;
    repo = container.read(authRepositoryProvider);
    await _until(() => !repo.isLoading);
    expect(repo.session, isNotNull);
    adapter.calls.clear(); // ignore restore-time requests
  });

  tearDown(() {
    container.dispose();
  });

  List<_Call> signOutCalls() => adapter.calls
      .where((c) =>
          c.path == ApiEndpoints.logout ||
          c.path == ApiEndpoints.deviceTokenUnregister)
      .toList();

  test('manual sign-out wipes the offline outbox, trips cache and GPS queue',
      () async {
    await repo.logout();

    expect(OfflineOutbox.all(), isEmpty);
    expect(TripsCache.load(), isEmpty);
    expect(LocationQueue.length, 0);
    final prefs = Hive.box<dynamic>('prefs');
    expect(prefs.get('local_data_owner'), isNull);
    expect(prefs.get(lastSuccessfulSyncAtPrefsKey), isNull);
    expect(prefs.get(lifetimeSyncedCountPrefsKey), isNull);
    expect(await const FlutterSecureStorage().readAll(), isEmpty);
    expect(repo.session, isNull);
    expect(repo.sessionExpired, isFalse);
    expect(container.read(sessionInvalidationProvider).isTerminating, isFalse);
    expect(FcmService.instance.token, isNull);
  });

  test('a restored session tags crash reports; sign-out clears them (Low #8)',
      () async {
    // Drivers are identified by their driver id, others by user id.
    expect(crash.userIdentifier, '${_session.driverId ?? 7}');
    expect(crash.keys['user_id'], 7);
    expect(crash.keys['tenant_id'], 3);

    await repo.logout();

    expect(crash.clears, 1);
    expect(crash.userIdentifier, isNull);
    expect(crash.keys, isEmpty);
  });

  test('logout is sent with the Bearer token', () async {
    await repo.logout();

    final logout =
        adapter.calls.where((c) => c.path == ApiEndpoints.logout).toList();
    expect(logout, hasLength(1));
    expect(logout.single.method, 'POST');
    expect(logout.single.authorization, 'Bearer $_accessToken');
  });

  test('device token is unregistered before /auth/logout, with the Bearer',
      () async {
    await repo.logout();

    final calls = signOutCalls();
    expect(calls.map((c) => c.path).toList(), [
      ApiEndpoints.deviceTokenUnregister,
      ApiEndpoints.logout,
    ]);
    final unregister = calls.first;
    expect(unregister.method, 'POST');
    expect(unregister.authorization, 'Bearer $_accessToken');
    expect(unregister.body, {'token': 'fcm-1'});
  });

  test('a double sign-out is safe: one call each', () async {
    await Future.wait([repo.logout(), repo.logout()]);

    final calls = signOutCalls();
    expect(
      calls.where((c) => c.path == ApiEndpoints.logout),
      hasLength(1),
    );
    expect(
      calls.where((c) => c.path == ApiEndpoints.deviceTokenUnregister),
      hasLength(1),
    );
    expect(repo.session, isNull);
    expect(container.read(sessionInvalidationProvider).isTerminating, isFalse);
  });

  test('a 401 after sign-out does not lead to /session-expired', () async {
    await repo.logout();
    adapter.statusFor = (_) => 401;

    await expectLater(
      container.read(dioProvider).get<dynamic>('/driver-app/trips'),
      throwsA(isA<DioException>()),
    );
    // No Bearer went out, so no refresh and no second termination.
    final late = adapter.calls.last;
    expect(late.authorization, isNull);
    expect(
      adapter.calls.where((c) => c.path == ApiEndpoints.refreshToken),
      isEmpty,
    );
    expect(repo.sessionExpired, isFalse);
    expect(container.read(sessionInvalidationProvider).isTerminating, isFalse);
  });

  test('an expiry keeps offline data and calls no API', () async {
    container
        .read(sessionInvalidationProvider)
        .requestTermination(SessionTerminationReason.refreshRejected);
    await _until(() => repo.session == null);
    await _until(
      () => !container.read(sessionInvalidationProvider).isTerminating,
    );

    expect(OfflineOutbox.all(), hasLength(1));
    expect(LocationQueue.length, 1);
    expect(TripsCache.load(), hasLength(1));
    expect(repo.sessionExpired, isTrue);
    expect(signOutCalls(), isEmpty);
    expect(FcmService.instance.token, isNull);
  });

  test('sign-out during an expiry still wipes, and makes no API call',
      () async {
    container
        .read(sessionInvalidationProvider)
        .requestTermination(SessionTerminationReason.refreshRejected);
    await repo.logout();

    expect(repo.session, isNull);
    expect(repo.sessionExpired, isFalse);
    expect(OfflineOutbox.all(), isEmpty);
    expect(LocationQueue.length, 0);
    expect(signOutCalls(), isEmpty);
  });

  test('sign-out drops the company filter, cross-tenant header and timezone',
      () async {
    final prefs = Hive.box<dynamic>('prefs');
    await prefs.put(platformCompanyFilterHiveKey, 4);
    await prefs.put('$platformCompanyFilterHiveKey:3:7', 9);
    AuthHeaderCache.setCrossTenantAllowed(true);
    TenantTime.setCompanyTimeZone('Asia/Dubai');

    await repo.logout();

    expect(
      prefs.keys.where(
        (k) => k is String && k.startsWith(platformCompanyFilterHiveKey),
      ),
      isEmpty,
    );
    FlutterSecureStorage.setMockInitialValues(
      {platformCompanyFilterStorageKey: '9'},
    );
    AuthHeaderCache.invalidate();
    expect(
      await AuthHeaderCache.companyFilterId(const FlutterSecureStorage()),
      isNull,
    );
    expect(TenantTime.companyTimeZone, kDefaultTimeZone);
  });
}
