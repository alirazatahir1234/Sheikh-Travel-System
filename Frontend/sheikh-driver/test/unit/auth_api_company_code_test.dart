import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/api/api_endpoints.dart';
import 'package:sheikh_go_driver/core/errors/app_exception.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_api.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';

/// Answers every request with one fixed JSON body and records what was sent.
class _RecordingAdapter implements HttpClientAdapter {
  _RecordingAdapter(this.body);

  final Map<String, dynamic> body;
  final List<RequestOptions> requests = [];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    return ResponseBody.fromString(
      jsonEncode(body),
      200,
      headers: {
        Headers.contentTypeHeader: ['application/json'],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

Map<String, dynamic> _sentBody(RequestOptions options) {
  final data = options.data;
  if (data is Map) return Map<String, dynamic>.from(data);
  return jsonDecode(data as String) as Map<String, dynamic>;
}

const _companyCodeRequired = {
  'success': false,
  'code': 'COMPANY_CODE_REQUIRED',
  'message': 'Enter your company code.',
  'data': null,
};

const _invalidLogin = {
  'success': false,
  'message': 'Invalid phone or password.',
  'data': null,
};

void main() {
  group('LoginRequest.toDriverJson', () {
    test('leaves companyCode out by default', () {
      const req = LoginRequest(identifier: ' 03001234567 ', password: 'pw');
      expect(req.toDriverJson(), {'phone': '03001234567', 'password': 'pw'});
    });

    test('leaves a blank companyCode out', () {
      const req = LoginRequest(
        identifier: '03001234567',
        password: 'pw',
        companyCode: '   ',
      );
      expect(req.toDriverJson().containsKey('companyCode'), isFalse);
    });

    test('sends companyCode trimmed and lowercased when set', () {
      const req = LoginRequest(
        identifier: '03001234567',
        password: 'pw',
        companyCode: '  Acme-Fleet ',
      );
      expect(req.toDriverJson()['companyCode'], 'acme-fleet');
    });

    test('staff JSON never carries companyCode', () {
      const req = LoginRequest(
        identifier: 'Owner@Example.com',
        password: 'pw',
        companyCode: 'acme',
      );
      expect(req.toStaffJson(), {
        'email': 'owner@example.com',
        'password': 'pw',
      });
    });
  });

  group('AuthApi driver login', () {
    late Dio dio;

    AuthApi apiAnswering(_RecordingAdapter adapter) {
      dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = adapter;
      return AuthApi(dio);
    }

    test('throws CompanyCodeRequiredException on COMPANY_CODE_REQUIRED',
        () async {
      final adapter = _RecordingAdapter(_companyCodeRequired);
      final api = apiAnswering(adapter);

      await expectLater(
        api.login(
          const LoginRequest(identifier: '03001234567', password: 'pw'),
        ),
        throwsA(
          isA<CompanyCodeRequiredException>().having(
            (e) => e.message,
            'message',
            'Enter your company code.',
          ),
        ),
      );
      expect(adapter.requests.single.path, ApiEndpoints.driverLogin);
    });

    test('other failures stay a ValidationException', () async {
      final api = apiAnswering(_RecordingAdapter(_invalidLogin));

      await expectLater(
        api.login(
          const LoginRequest(identifier: '03001234567', password: 'pw'),
        ),
        throwsA(
          isA<ValidationException>().having(
            (e) => e.message,
            'message',
            'Invalid phone or password.',
          ),
        ),
      );
    });

    test('request body has no companyCode unless one is set', () async {
      final adapter = _RecordingAdapter(_companyCodeRequired);
      final api = apiAnswering(adapter);

      await expectLater(
        api.login(
          const LoginRequest(identifier: '03001234567', password: 'pw'),
        ),
        throwsA(isA<CompanyCodeRequiredException>()),
      );
      await expectLater(
        api.login(
          const LoginRequest(
            identifier: '03001234567',
            password: 'pw',
            companyCode: 'ACME',
          ),
        ),
        throwsA(isA<CompanyCodeRequiredException>()),
      );

      expect(
          _sentBody(adapter.requests[0]).containsKey('companyCode'), isFalse);
      expect(_sentBody(adapter.requests[1])['companyCode'], 'acme');
      // The code travels in the body only, never as a tenant header.
      for (final r in adapter.requests) {
        expect(r.headers.containsKey('X-Tenant-Slug'), isFalse);
      }
    });
  });
}
