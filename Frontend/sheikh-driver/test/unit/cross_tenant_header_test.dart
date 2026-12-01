import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';

/// Records the headers of each request and answers 200.
class _CapturingAdapter implements HttpClientAdapter {
  final headers = <Map<String, dynamic>>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    headers.add(Map<String, dynamic>.from(options.headers));
    return ResponseBody.fromString(
      jsonEncode({'success': true, 'data': <String, dynamic>{}}),
      200,
      headers: {
        Headers.contentTypeHeader: ['application/json'],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

/// X-Tenant-Id (the Super Admin company filter) is only ever sent for a
/// session allowed to cross tenants, whatever is left in secure storage.
void main() {
  late ProviderContainer container;
  late _CapturingAdapter adapter;

  setUp(() {
    FlutterSecureStorage.setMockInitialValues({
      'fleet_access_token': 't',
      platformCompanyFilterStorageKey: '7',
    });
    AuthHeaderCache.invalidate();
    adapter = _CapturingAdapter();
    container = ProviderContainer();
    container.read(dioProvider).httpClientAdapter = adapter;
  });

  tearDown(() {
    AuthHeaderCache.setCrossTenantAllowed(false);
    container.dispose();
  });

  test('no X-Tenant-Id for a session that may not cross tenants', () async {
    AuthHeaderCache.setCrossTenantAllowed(false);
    await container.read(dioProvider).get<dynamic>('/vehicles');

    expect(adapter.headers.single.containsKey('X-Tenant-Id'), isFalse);
    expect(adapter.headers.single['Authorization'], 'Bearer t');
  });

  test('X-Tenant-Id carries the filter for a cross-tenant session', () async {
    AuthHeaderCache.setCrossTenantAllowed(true);
    await container.read(dioProvider).get<dynamic>('/vehicles');

    expect(adapter.headers.single['X-Tenant-Id'], '7');
  });

  test('the flag survives invalidate (set per session, not per read)',
      () async {
    AuthHeaderCache.setCrossTenantAllowed(true);
    AuthHeaderCache.invalidate();
    expect(
      await AuthHeaderCache.companyFilterId(const FlutterSecureStorage()),
      7,
    );
    AuthHeaderCache.setCrossTenantAllowed(false);
    expect(
      await AuthHeaderCache.companyFilterId(const FlutterSecureStorage()),
      isNull,
    );
  });
}
