import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/api/trip_action_request.dart';
import 'package:sheikh_go_driver/core/offline/offline_models.dart';
import 'package:sheikh_go_driver/features/attendance/domain/pending_attendance.dart';
import 'package:sheikh_go_driver/core/offline/attendance_cache.dart';
import 'package:sheikh_go_driver/features/attendance/domain/attendance_model.dart';
import 'package:sheikh_go_driver/features/trips/domain/pending_trip_actions.dart';
import 'package:sheikh_go_driver/features/trips/domain/trip_model.dart';

/// Mobile audit M030 / M035 / M040 / M041 / M043 / M046 and the Reject High.
Trip _trip({
  required int id,
  int? tripId,
  int? bookingId,
  int lifecycle = 3,
  List<String> next = const ['Accept', 'Reject'],
}) =>
    Trip.fromJson({
      'id': id,
      'bookingNumber': 'BK-$id',
      'customerName': 'C',
      'routeName': 'R',
      'pickupTime': '2026-12-01T08:00:00Z',
      'status': 2,
      'statusName': 'Confirmed',
      'totalAmount': 1000,
      'tripId': tripId,
      'bookingId': bookingId,
      'source': tripId == null ? 'Booking' : 'Trip',
      'lifecycleStatus': lifecycle,
      'nextActions': next,
    });

OfflineOperation _op(
  OfflineOpType type,
  Map<String, dynamic> payload, {
  int minute = 0,
  OfflineOpStatus status = OfflineOpStatus.pending,
}) =>
    OfflineOperation(
      id: 'op$minute',
      type: type,
      payload: payload,
      createdAt: DateTime.utc(2026, 12, 1, 9, minute),
      status: status,
    );

void main() {
  group('trip action request', () {
    test('carries the id kind so trip 45 and booking 45 are never mixed', () {
      final r = tripActionRequest(id: 45, action: 'Accept', kind: 'booking');
      expect(r.path, '/driver-app/trips/45/accept?kind=booking');
      expect(r.body, isNull);
    });

    test('Reject sends its reason as a JSON string', () {
      final r = tripActionRequest(id: 7, action: 'Reject', note: ' Car broke ');
      expect(r.body, '"Car broke"');
      expect(jsonDecode(r.body!), 'Car broke');
    });

    test('Complete sends remarks only when there are some', () {
      expect(
        tripActionRequest(id: 7, action: 'Complete', note: 'Toll 200').body,
        '"Toll 200"',
      );
      expect(tripActionRequest(id: 7, action: 'Complete', note: '  ').body,
          isNull);
    });

    test('older queued items without a kind keep the old path', () {
      expect(tripActionRequest(id: 7, action: 'Arrived').path,
          '/driver-app/trips/7/arrived');
    });
  });

  group('route ids', () {
    final tripRow = _trip(id: 45, tripId: 45, bookingId: 12);
    final bookingRow = _trip(id: 12, bookingId: 12);
    final otherBooking = _trip(id: 45, bookingId: 45);

    test('a trip route matches only that trip, not booking 45', () {
      expect(tripRow.matchesRoute(45, booking: false), isTrue);
      expect(otherBooking.matchesRoute(45, booking: false), isFalse);
    });

    test('a booking route matches the booking and the trip made from it', () {
      expect(otherBooking.matchesRoute(45, booking: true), isTrue);
      expect(tripRow.matchesRoute(45, booking: true), isFalse);
      expect(tripRow.matchesRoute(12, booking: true), isTrue);
      expect(bookingRow.matchesRoute(12, booking: true), isTrue);
    });

    test('booking rows link with ?kind=booking and act with kind booking', () {
      expect(bookingRow.routePath(), '/trips/12?kind=booking');
      expect(
          bookingRow.routePath('/navigate'), '/trips/12/navigate?kind=booking');
      expect(bookingRow.actionIdKind, 'booking');
      expect(tripRow.routePath(), '/trips/45');
      expect(tripRow.actionIdKind, 'trip');
    });
  });

  group('one trip at a time', () {
    test('started, at pickup and enroute trips are in progress', () {
      for (final s in [5, 6, 7]) {
        expect(_trip(id: 1, tripId: 1, lifecycle: s, next: []).isInProgress,
            isTrue);
      }
    });

    test('a delayed trip is in progress only once accepted', () {
      expect(
        _trip(id: 1, tripId: 1, lifecycle: 8, next: ['Accept', 'Reject'])
            .isInProgress,
        isFalse,
      );
      expect(
        _trip(id: 1, tripId: 1, lifecycle: 8, next: ['Arrived', 'Complete'])
            .isInProgress,
        isTrue,
      );
    });
  });

  group('queued trip actions', () {
    final trips = [
      _trip(id: 45, tripId: 45),
      _trip(id: 12, bookingId: 12),
    ];

    test('a queued Accept shows the trip as driving to pickup, pending', () {
      final out = applyPendingTripActions(trips, [
        _op(OfflineOpType.tripAdvance,
            {'tripId': 45, 'action': 'Accept', 'kind': 'trip'}),
      ]);
      final t = out.firstWhere((t) => t.id == 45);
      expect(t.lifecycleStatus, 5);
      expect(t.canAccept, isFalse);
      expect(t.canArrive, isTrue);
      expect(t.isPendingSync, isTrue);
      expect(out.firstWhere((t) => t.id == 12).isPendingSync, isFalse);
    });

    test('steps apply in order and Complete takes the trip off the list', () {
      final out = applyPendingTripActions(trips, [
        _op(OfflineOpType.tripAdvance,
            {'tripId': 12, 'action': 'Onboard', 'kind': 'booking'},
            minute: 2),
        _op(OfflineOpType.tripAdvance,
            {'tripId': 12, 'action': 'Accept', 'kind': 'booking'},
            minute: 1),
      ]);
      expect(out.firstWhere((t) => t.id == 12).nextActions, ['Complete']);

      final done = applyPendingTripActions(trips, [
        _op(OfflineOpType.tripAdvance,
            {'tripId': 45, 'action': 'Complete', 'kind': 'trip'}),
      ]);
      expect(done.map((t) => t.id), [12]);
    });

    test('a refused (conflict) action is not shown as done', () {
      final out = applyPendingTripActions(trips, [
        _op(OfflineOpType.tripAdvance,
            {'tripId': 45, 'action': 'Accept', 'kind': 'trip'},
            status: OfflineOpStatus.conflict),
      ]);
      expect(out.firstWhere((t) => t.id == 45).canAccept, isTrue);
    });
  });

  group('attendance offline', () {
    test('a queued check-in shows as the latest record', () {
      final history = [
        AttendanceRecord(
          id: 1,
          attendanceType: 'CheckOut',
          recordedAt: DateTime.utc(2026, 12, 1, 8),
        ),
      ];
      final out = withPendingAttendance(history, [
        _op(OfflineOpType.attendanceCheckIn, {'latitude': 31.5}, minute: 5),
        _op(OfflineOpType.tripAdvance, {'tripId': 1, 'action': 'Accept'}),
      ]);
      expect(out, hasLength(2));
      expect(out.first.isCheckIn, isTrue);
      expect(out.first.notes, pendingAttendanceNote);
    });

    test('the cache never writes where the driver clocked in', () {
      final saved = AttendanceCache.sanitizeForDisk({
        'id': 1,
        'attendanceType': 'CheckIn',
        'latitude': 31.52,
        'Longitude': 74.35,
      });
      expect(saved.keys, unorderedEquals(['id', 'attendanceType']));
    });
  });
}
