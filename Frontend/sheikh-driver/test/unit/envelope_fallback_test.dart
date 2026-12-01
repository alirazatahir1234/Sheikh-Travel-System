import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/errors/app_exception.dart';
import 'package:sheikh_go_driver/features/fatigue/data/fatigue_api.dart';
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
}
