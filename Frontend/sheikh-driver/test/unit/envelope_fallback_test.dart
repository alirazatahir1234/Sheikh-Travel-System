import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/errors/app_exception.dart';
import 'package:sheikh_go_driver/features/fatigue/data/fatigue_api.dart';
import 'package:sheikh_go_driver/features/notifications/data/notifications_api.dart';
import 'package:sheikh_go_driver/features/profile/data/profile_api.dart';

/// Answers every request with HTTP 200 and one fixed JSON body.
class _OkAdapter implements HttpClientAdapter {
  _OkAdapter(this.body);
  final Map<String, dynamic> body;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async =>
      ResponseBody.fromString(jsonEncode(body), 200, headers: {
        Headers.contentTypeHeader: ['application/json'],
      });

  @override
  void close({bool force = false}) {}
}

Dio _dio(Map<String, dynamic> body) =>
    Dio(BaseOptions(baseUrl: 'https://api.test'))
      ..httpClientAdapter = _OkAdapter(body);

const _failed = {'success': false, 'message': 'Driver not found'};

void main() {
  test('driver profile: success:false is an error, not an empty profile',
      () async {
    final api = ProfileApi(_dio(_failed), () => null);
    await expectLater(
      api.getProfile(),
      throwsA(isA<ValidationException>()
          .having((e) => e.message, 'message', 'Driver not found')),
    );
  });

  test('fatigue prompt: success:false is an error, not a prompt', () async {
    final api = FatigueApi(_dio(_failed));
    await expectLater(
      api.fetchActivePrompt(),
      throwsA(isA<ValidationException>()),
    );
  });

  test('fatigue prompt: no data means no prompt', () async {
    final api = FatigueApi(_dio({'success': true, 'data': null}));
    expect(await api.fetchActivePrompt(), isNull);
  });

  test('fatigue prompt: parses the data object', () async {
    final api = FatigueApi(_dio({
      'success': true,
      'data': {
        'id': 7,
        'status': 'AwaitingAck',
        'ackDeadlineUtc': '2026-12-01T10:00:00Z',
        'secondsRemaining': 30,
        'promptTitle': 'Are you awake?',
        'promptBody': 'Tap to confirm',
      },
    }));
    final prompt = await api.fetchActivePrompt();
    expect(prompt?.id, 7);
    expect(prompt?.promptTitle, 'Are you awake?');
  });

  test('no code falls back from `data` to the whole envelope', () {
    // `data ?? body` made failed replies look like success (see
    // ApiResponseParser.requireDataMap). Use ApiResponseParser instead.
    final pattern = RegExp(
      r'''\[['"][dD]ata['"]\][^;]*\?\?\s*(body|json|res\.data|response\.data|envelope|map|raw)\s*[;)]''',
    );
    final offenders = <String>[];
    for (final f in Directory('lib').listSync(recursive: true)) {
      if (f is! File || !f.path.endsWith('.dart')) continue;
      final lines = f.readAsLinesSync();
      for (var i = 0; i < lines.length; i++) {
        if (pattern.hasMatch(lines[i])) offenders.add('${f.path}:${i + 1}');
      }
    }
    expect(offenders, isEmpty);
  });

  test('notifications: a refused list is an error, not an empty inbox',
      () async {
    final api = NotificationsApi(_dio(_failed), () => true);
    await expectLater(api.list(), throwsA(isA<ValidationException>()));
  });

  test('notifications: paged and plain list replies both parse', () async {
    Map<String, dynamic> row(int id) =>
        {'id': id, 'title': 'T$id', 'createdAt': '2026-12-01T08:00:00Z'};
    final paged = NotificationsApi(
      _dio({
        'success': true,
        'data': {
          'items': [row(1), row(2)],
          'totalCount': 2
        },
      }),
      () => true,
    );
    expect((await paged.list()).length, 2);
    final plain = NotificationsApi(
      _dio({
        'success': true,
        'data': [row(3)]
      }),
      () => true,
    );
    expect((await plain.list()).single.id, 3);
  });

  test('notifications: unread count without data is 0', () async {
    final api = NotificationsApi(_dio({'success': true}), () => true);
    expect(await api.unreadCount(), 0);
  });

  test('replies are unwrapped by ApiResponseParser only (Low #4)', () {
    // Reading `data` by hand skipped the success:false check, so a refused
    // request showed up as an empty list or zeros.
    const allowed = <String, String>{
      'lib/core/api/api_response.dart': 'the parser itself',
      'lib/features/fatigue/data/fatigue_api.dart':
          'ensureSuccess first; no data means no active prompt',
      'lib/features/ai/data/ai_chat_api.dart':
          'reads data inside an AI tool payload, not the API envelope',
      'lib/features/ai/domain/ai_structured_payload.dart':
          'reads data inside an AI tool payload, not the API envelope',
      'lib/features/gps/services/gps_upload_result.dart':
          'isExplicitFailure guards; the data read counts per-point rejections',
      'lib/features/gps/services/gps_background_service.dart':
          'background isolate refresh envelope; cannot use the Riverpod parser',
    };
    // Changed on open High branches (fix/mobile-offline-rejections,
    // fix/mobile-tracking-trip-lifecycle, fix/mobile-gps-ingest,
    // fix/mobile-driver-phone-login): converted after they land. This list
    // may only shrink; the test fails when an entry no longer needs it.
    const pending = <String>{
      'lib/core/time/tenant_time.dart',
      'lib/core/api/dio_client.dart',
      'lib/features/fuel/data/fuel_api.dart',
      'lib/features/gps/presentation/live_map_screen.dart',
      'lib/features/payments/data/payments_api.dart',
      'lib/features/auth/data/auth_api.dart',
      'lib/features/subscription/presentation/account_paused_screen.dart',
      'lib/features/inspection/data/inspection_api.dart',
      'lib/features/documents/data/documents_api.dart',
    };
    final read = RegExp(r"""\[['"][dD]ata['"]\]""");
    final offenders = <String>[];
    final stale = <String>{...pending};
    for (final f in Directory('lib').listSync(recursive: true)) {
      if (f is! File || !f.path.endsWith('.dart')) continue;
      final path = f.path.replaceAll(r'\\', '/');
      if (path.contains('/l10n/') || allowed.containsKey(path)) continue;
      final hits = read.allMatches(f.readAsStringSync()).length;
      if (hits == 0) continue;
      if (pending.contains(path)) {
        stale.remove(path);
      } else {
        offenders.add(path);
      }
    }
    expect(offenders, isEmpty, reason: 'use ApiResponseParser');
    expect(stale, isEmpty, reason: 'remove these from the pending list');
  });
}
