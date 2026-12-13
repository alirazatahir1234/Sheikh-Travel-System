import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/trip_display.dart';

void main() {
  GpsTrip trip(DateTime start, {double km = 5, String? status}) => GpsTrip(
        vehicleId: 1,
        startTime: start,
        endTime: start.add(const Duration(minutes: 20)),
        distanceKm: km,
        avgSpeedKmh: 20,
        maxSpeedKmh: 50,
        durationMinutes: 20,
        status: status,
      );

  DateTime local(DateTime d) => d;

  group('tripDayLabel', () {
    final now = DateTime(2026, 12, 13, 10);

    test('names today and yesterday', () {
      expect(tripDayLabel(DateTime(2026, 12, 13), now: now), 'Today');
      expect(tripDayLabel(DateTime(2026, 12, 12), now: now), 'Yesterday');
    });

    test('older days read as a date', () {
      expect(tripDayLabel(DateTime(2026, 12, 10), now: now), 'Thu, 10 Dec');
      expect(
          tripDayLabel(DateTime(2025, 12, 10), now: now), 'Wed, 10 Dec 2025');
    });
  });

  group('groupTripsByDay', () {
    test('keeps list order and buckets by start day', () {
      final trips = [
        trip(DateTime(2026, 12, 13, 9)),
        trip(DateTime(2026, 12, 12, 18)),
        trip(DateTime(2026, 12, 12, 8)),
      ];
      final groups = groupTripsByDay(trips, local);

      expect(groups, hasLength(2));
      expect(groups.first.day, DateTime(2026, 12, 13));
      expect(groups.last.trips, hasLength(2));
    });

    test('a trip past midnight stays on the day it started', () {
      final groups = groupTripsByDay(
        [
          GpsTrip(
            vehicleId: 1,
            startTime: DateTime(2026, 12, 12, 23, 40),
            endTime: DateTime(2026, 12, 13, 0, 30),
            distanceKm: 9,
            avgSpeedKmh: 30,
            maxSpeedKmh: 60,
            durationMinutes: 50,
          ),
        ],
        local,
      );

      expect(groups.single.day, DateTime(2026, 12, 12));
    });

    test('day summary counts moving trips and sums distance', () {
      final groups = groupTripsByDay(
        [
          trip(DateTime(2026, 12, 12, 9), km: 12.5),
          trip(DateTime(2026, 12, 12, 11), km: 0.1), // under the moving floor
        ],
        local,
      );
      final day = groups.single;

      expect(day.movingCount, 1);
      expect(day.distanceKm, closeTo(12.6, 1e-9));
    });
  });

  group('tripStatusColor', () {
    test('stop, running and finished each get their own colour', () {
      final stop = trip(DateTime(2026, 12, 12, 9), km: 0.05);
      final running = trip(DateTime(2026, 12, 12, 9), status: 'Active');
      final done = trip(DateTime(2026, 12, 12, 9));

      expect(tripStatusColor(stop), isNot(tripStatusColor(done)));
      expect(tripStatusColor(running), isNot(tripStatusColor(done)));
      expect(tripStatusColor(running), isNot(tripStatusColor(stop)));
    });
  });
}
