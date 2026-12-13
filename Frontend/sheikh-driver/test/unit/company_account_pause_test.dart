import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/subscription/company_account_pause.dart';

/// Answers every request with one fixed status and JSON body.
class _FixedAdapter implements HttpClientAdapter {
  _FixedAdapter(this.status, this.body);

  final int status;
  final Map<String, dynamic> body;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    return ResponseBody.fromString(
      jsonEncode(body),
      status,
      headers: {
        Headers.contentTypeHeader: ['application/problem+json'],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

Map<String, dynamic> _problem(String code, {String? detail}) => {
      'type': 'https://sheikhgo.com/errors/x',
      'title': 'Company account paused',
      'status': 402,
      'detail': detail,
      'code': code,
      'subscriptionStatus': 'Suspended',
      'success': false,
      'message': detail ?? 'Company account paused',
    };

void main() {
  group('readSubscriptionBlock', () {
    test('reads a suspended company by its code', () {
      final block = readSubscriptionBlock(
        402,
        _problem(SubscriptionBlockCodes.suspended, detail: 'Unpaid invoice.'),
      );

      expect(block, isNotNull);
      expect(block!.code, SubscriptionBlockCodes.suspended);
      expect(block.message, 'Unpaid invoice.');
      expect(block.pausesTheCompany, isTrue);
    });

    test('billing-only scope pauses the company too', () {
      final block = readSubscriptionBlock(
        402,
        _problem(SubscriptionBlockCodes.billingScopeOnly),
      );

      expect(block!.pausesTheCompany, isTrue);
      expect(block.message, 'Company account paused');
    });

    test('read-only, limits and modules are not a paused company', () {
      for (final code in [
        SubscriptionBlockCodes.readOnly,
        SubscriptionBlockCodes.limitReached,
        SubscriptionBlockCodes.moduleNotLicensed,
        SubscriptionBlockCodes.deviceLicenceSuspended,
      ]) {
        expect(
          readSubscriptionBlock(402, _problem(code))!.pausesTheCompany,
          isFalse,
          reason: code,
        );
      }
    });

    test('ignores other statuses, unknown codes and non-JSON bodies', () {
      expect(
        readSubscriptionBlock(403, _problem(SubscriptionBlockCodes.suspended)),
        isNull,
      );
      expect(readSubscriptionBlock(402, _problem('SOMETHING_ELSE')), isNull);
      expect(readSubscriptionBlock(402, 'Payment Required'), isNull);
      expect(readSubscriptionBlock(null, null), isNull);
    });
  });

  group('pausedRedirect', () {
    test('sends every ordinary page to the notice while paused', () {
      for (final location in [
        '/dashboard',
        '/trips',
        '/trips/7',
        '/bookings'
      ]) {
        expect(
          pausedRedirect(isPaused: true, isLoggedIn: true, location: location),
          accountPausedRoute,
          reason: location,
        );
      }
    });

    test('SOS stays reachable while paused', () {
      expect(
        pausedRedirect(isPaused: true, isLoggedIn: true, location: '/sos'),
        isNull,
      );
      expect(isOpenWhilePaused('/sos'), isTrue);
      expect(isOpenWhilePaused('/sos/12'), isTrue);
      expect(isOpenWhilePaused('/sossy'), isFalse);
    });

    test('the notice itself stays, and is left once the company is active', () {
      expect(
        pausedRedirect(
          isPaused: true,
          isLoggedIn: true,
          location: accountPausedRoute,
        ),
        isNull,
      );
      expect(
        pausedRedirect(
          isPaused: false,
          isLoggedIn: true,
          location: accountPausedRoute,
        ),
        '/dashboard',
      );
    });

    test('says nothing for a signed-out user or an active company', () {
      expect(
        pausedRedirect(isPaused: true, isLoggedIn: false, location: '/login'),
        isNull,
      );
      expect(
        pausedRedirect(isPaused: false, isLoggedIn: true, location: '/trips'),
        isNull,
      );
    });
  });

  group('CompanyAccountPauseNotifier', () {
    const suspended = SubscriptionBlock(
      code: SubscriptionBlockCodes.suspended,
      message: 'Unpaid invoice.',
    );

    test('raises the notice once, however many calls are refused', () {
      final notifier = CompanyAccountPauseNotifier();
      var notified = 0;
      notifier.addListener(() => notified++);

      notifier.pause(suspended);
      notifier.pause(suspended);

      expect(notifier.isPaused, isTrue);
      expect(notifier.block!.message, 'Unpaid invoice.');
      expect(notified, 1);
    });

    test('a read-only answer does not pause the app', () {
      final notifier = CompanyAccountPauseNotifier();

      notifier.pause(const SubscriptionBlock(
        code: SubscriptionBlockCodes.readOnly,
        message: 'Read-only.',
      ));

      expect(notifier.isPaused, isFalse);
    });

    test('resume clears the notice and tells the router once', () {
      final notifier = CompanyAccountPauseNotifier()..pause(suspended);
      var notified = 0;
      notifier.addListener(() => notified++);

      notifier.resume();
      notifier.resume();

      expect(notifier.isPaused, isFalse);
      expect(notified, 1);
    });
  });

  group('SubscriptionPauseInterceptor', () {
    Dio dioAnswering(
      int status,
      Map<String, dynamic> body,
      CompanyAccountPauseNotifier notifier,
    ) {
      final dio = Dio(BaseOptions(baseUrl: 'https://api.example.test/api'));
      dio.httpClientAdapter = _FixedAdapter(status, body);
      dio.interceptors.add(SubscriptionPauseInterceptor(notifier));
      return dio;
    }

    test('a 402 "suspended" pauses the app and still fails the call', () async {
      final notifier = CompanyAccountPauseNotifier();
      final dio = dioAnswering(
        402,
        _problem(SubscriptionBlockCodes.suspended, detail: 'Unpaid invoice.'),
        notifier,
      );

      await expectLater(
        dio.get<dynamic>('/driver-app/trips'),
        throwsA(isA<DioException>().having(
          (e) => e.response?.statusCode,
          'status',
          402,
        )),
      );
      expect(notifier.isPaused, isTrue);
      expect(notifier.block!.code, SubscriptionBlockCodes.suspended);
    });

    test('a 402 "read-only" fails the call without pausing the app', () async {
      final notifier = CompanyAccountPauseNotifier();
      final dio = dioAnswering(
        402,
        _problem(SubscriptionBlockCodes.readOnly),
        notifier,
      );

      await expectLater(
        dio.post<dynamic>('/driver-app/trips/7/start'),
        throwsA(isA<DioException>()),
      );
      expect(notifier.isPaused, isFalse);
    });

    test('other failures leave the app alone', () async {
      final notifier = CompanyAccountPauseNotifier();
      final dio = dioAnswering(500, {'message': 'boom'}, notifier);

      await expectLater(
        dio.get<dynamic>('/driver-app/trips'),
        throwsA(isA<DioException>()),
      );
      expect(notifier.isPaused, isFalse);
    });
  });
}
