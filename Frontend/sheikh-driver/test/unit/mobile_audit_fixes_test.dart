// Regression tests for the Nov 2026 mobile audit fixes (C2, C3, C4, H5,
// H8, H14, M5). Pure logic only — no platform channels.
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/api/dio_client.dart';
import 'package:sheikh_go_driver/core/errors/error_handler.dart';
import 'package:sheikh_go_driver/core/subscription/company_account_pause.dart';
import 'package:sheikh_go_driver/core/offline/offline_models.dart';
import 'package:sheikh_go_driver/core/offline/trips_cache.dart';
import 'package:sheikh_go_driver/core/providers/locale_provider.dart';
import 'package:sheikh_go_driver/features/gps/services/location_queue.dart';

void main() {
  group('QueuedLocation.toApiJson (C2: fix time is sent)', () {
    final fixAt = DateTime.utc(2026, 11, 27, 8, 15, 30);

    QueuedLocation loc({double? heading}) => QueuedLocation(
          vehicleId: 7,
          lat: 31.5204,
          lng: 74.3587,
          speed: 42,
          ts: fixAt.millisecondsSinceEpoch,
          bookingId: 99,
          heading: heading,
          accuracy: 8,
        );

    test('includes recordedAtUtc as UTC ISO-8601', () {
      final json = loc().toApiJson();
      expect(json['recordedAtUtc'], '2026-11-27T08:15:30.000Z');
      expect(json['vehicleId'], 7);
      expect(json['latitude'], 31.5204);
      expect(json['bookingId'], 99);
      expect(json['accuracy'], 8);
    });

    test('drops a negative (unknown) heading', () {
      expect(loc(heading: -1).toApiJson().containsKey('heading'), isFalse);
      expect(loc(heading: 90).toApiJson()['heading'], 90);
    });

    test('drops the heading when stopped or crawling (Low #11)', () {
      QueuedLocation at(double speedKmh) => QueuedLocation(
            vehicleId: 7,
            lat: 31.5204,
            lng: 74.3587,
            speed: speedKmh,
            ts: fixAt.millisecondsSinceEpoch,
            // Android turns "no bearing" into 0.0, which reads as north.
            heading: 0,
          );
      expect(at(0).toApiJson().containsKey('heading'), isFalse);
      expect(at(3.5).toApiJson().containsKey('heading'), isFalse);
      expect(at(3.6).toApiJson()['heading'], 0);
      expect(at(40).toApiJson()['heading'], 0);
    });

    test('reads rows queued by older builds (no heading/accuracy)', () {
      final old = QueuedLocation.fromMap({
        'vehicleId': 3,
        'lat': 1.0,
        'lng': 2.0,
        'speed': 0,
        'ts': fixAt.millisecondsSinceEpoch,
      });
      expect(old.heading, isNull);
      expect(old.toApiJson()['recordedAtUtc'], '2026-11-27T08:15:30.000Z');
    });
  });

  group('OfflineOperation ownership (C3)', () {
    OfflineOperation op({int? user, int? tenant}) => OfflineOperation(
          id: 'x',
          type: OfflineOpType.attendanceCheckIn,
          payload: const {},
          createdAt: DateTime.utc(2026, 11, 27),
          ownerUserId: user,
          ownerTenantId: tenant,
        );

    test('only the same user and tenant may send it', () {
      final mine = op(user: 10, tenant: 2);
      expect(mine.belongsTo(userId: 10, tenantId: 2), isTrue);
      expect(mine.belongsTo(userId: 11, tenantId: 2), isFalse);
      expect(mine.belongsTo(userId: 10, tenantId: 3), isFalse);
      expect(mine.belongsTo(userId: null, tenantId: null), isFalse);
    });

    test('legacy items without an owner are treated as the current user', () {
      expect(op().belongsTo(userId: 10, tenantId: 2), isTrue);
    });

    test('owner survives toMap/fromMap', () {
      final back = OfflineOperation.fromMap(op(user: 5, tenant: 1).toMap());
      expect(back.ownerUserId, 5);
      expect(back.ownerTenantId, 1);
    });
  });

  group('HTTP client rules (C4, H5)', () {
    RequestOptions req(String method, {Map<String, dynamic>? headers}) =>
        RequestOptions(path: '/x', method: method, headers: headers);

    test('only idempotent or keyed requests are retried', () {
      expect(isSafeToRetry(req('GET')), isTrue);
      expect(isSafeToRetry(req('POST')), isFalse);
      expect(isSafeToRetry(req('PUT')), isFalse);
      expect(
        isSafeToRetry(req('POST', headers: {'Idempotency-Key': 'abc'})),
        isTrue,
      );
      final opted = req('POST')..extra['retryable'] = true;
      expect(isSafeToRetry(opted), isTrue);
    });

    DioException withStatus(int? status, DioExceptionType type) {
      final options = RequestOptions(path: '/auth/refresh-token');
      return DioException(
        requestOptions: options,
        type: type,
        response: status == null
            ? null
            : Response(requestOptions: options, statusCode: status),
      );
    }

    test('refresh is "rejected" only on 400/401/403', () {
      expect(isRefreshRejection(withStatus(401, DioExceptionType.badResponse)),
          isTrue);
      expect(isRefreshRejection(withStatus(400, DioExceptionType.badResponse)),
          isTrue);
      expect(isRefreshRejection(withStatus(403, DioExceptionType.badResponse)),
          isTrue);
    });

    test('network trouble during refresh keeps the session', () {
      expect(
          isRefreshRejection(withStatus(null, DioExceptionType.connectionError)),
          isFalse);
      expect(
          isRefreshRejection(
              withStatus(null, DioExceptionType.receiveTimeout)),
          isFalse);
      expect(isRefreshRejection(withStatus(502, DioExceptionType.badResponse)),
          isFalse);
      expect(isRefreshRejection(StateError('x')), isFalse);
    });

    test('tenant slug is read from session JSON', () {
      expect(
        sessionTenantSlugFromJson('{"companyContext":{"slug":"chand"}}'),
        'chand',
      );
      expect(sessionTenantSlugFromJson('{"slug":"top"}'), 'top');
      expect(sessionTenantSlugFromJson('not json'), isNull);
      expect(sessionTenantSlugFromJson(null), isNull);
    });
  });

  group('refreshPauseBlock (M003: paused company keeps the session)', () {
    DioException refreshError(int? status, Object? body) {
      final options = RequestOptions(path: '/auth/refresh-token');
      return DioException(
        requestOptions: options,
        type: DioExceptionType.badResponse,
        response: status == null
            ? null
            : Response(
                requestOptions: options,
                statusCode: status,
                data: body,
              ),
      );
    }

    Map<String, dynamic> problem(String code) => {
          'status': 402,
          'code': code,
          'detail': 'Unpaid invoice.',
        };

    test('a 402 "suspended" refresh is a pause, not a dead session', () {
      final block = refreshPauseBlock(
        refreshError(402, problem(SubscriptionBlockCodes.suspended)),
      );
      expect(block, isNotNull);
      expect(block!.code, SubscriptionBlockCodes.suspended);
      // The same error must NOT be treated as a refresh rejection.
      expect(
        isRefreshRejection(
          refreshError(402, problem(SubscriptionBlockCodes.suspended)),
        ),
        isFalse,
      );
    });

    test('billing-scope-only also pauses the company', () {
      expect(
        refreshPauseBlock(
          refreshError(402, problem(SubscriptionBlockCodes.billingScopeOnly)),
        ),
        isNotNull,
      );
    });

    test('read-only / limits are not a company pause', () {
      expect(
        refreshPauseBlock(
          refreshError(402, problem(SubscriptionBlockCodes.readOnly)),
        ),
        isNull,
      );
      expect(
        refreshPauseBlock(
          refreshError(402, problem(SubscriptionBlockCodes.limitReached)),
        ),
        isNull,
      );
    });

    test('ordinary refresh failures are not a pause', () {
      expect(refreshPauseBlock(refreshError(401, null)), isNull);
      expect(refreshPauseBlock(refreshError(403, {'code': 'x'})), isNull);
      expect(refreshPauseBlock(StateError('x')), isNull);
    });
  });

  group('TripsCache.sanitizeForDisk (H14)', () {
    test('rounds coordinates and drops CNIC', () {
      final out = TripsCache.sanitizeForDisk({
        'id': 1,
        'customerName': 'Ali',
        'pickupLatitude': 31.520412,
        'pickupLongitude': 74.358731,
        'customerCnic': '35202-1234567-1',
        'stops': {'dropLat': 31.4488, 'dropLng': 74.2688},
      });
      expect(out['pickupLatitude'], 31.52);
      expect(out['pickupLongitude'], 74.359);
      expect(out.containsKey('customerCnic'), isFalse);
      expect((out['stops'] as Map)['dropLat'], 31.449);
      expect(out['customerName'], 'Ali');
      expect(out['id'], 1);
    });

    test('drops maps/directions URLs that embed the exact coordinates (M027)',
        () {
      final out = TripsCache.sanitizeForDisk({
        'id': 2,
        'googleMapsUrl':
            'https://maps.google.com/?q=31.520412,74.358731',
        'googleDirectionsUrl':
            'https://maps.google.com/dir/?destination=31.520412,74.358731',
        'pickupLatitude': 31.520412,
      });
      expect(out.containsKey('googleMapsUrl'), isFalse);
      expect(out.containsKey('googleDirectionsUrl'), isFalse);
      // The rounded coordinate still survives for an offline area view.
      expect(out['pickupLatitude'], 31.52);
    });
  });

  group('ErrorHandler.message (M5)', () {
    test('strips the Dart "Exception: " prefix', () {
      expect(ErrorHandler.message(Exception('Link expired')), 'Link expired');
    });

    test('hides programming errors from users', () {
      expect(
        ErrorHandler.message(StateError('Bad state: no element')),
        'Something went wrong. Please try again.',
      );
    });
  });

  test('Arabic is off unless ENABLE_ARABIC is defined (H8)', () {
    expect(kArabicEnabled, isFalse);
    expect(normalizeLocaleCode('ar'), 'en');
    expect(normalizeLocaleCode('en'), 'en');
    expect(normalizeLocaleCode(null), 'en');
  });
}
