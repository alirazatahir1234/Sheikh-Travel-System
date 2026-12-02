import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_status.dart';
import 'package:sheikh_go_driver/features/fleet/domain/gps_freshness.dart';
import 'package:sheikh_go_driver/features/fleet/domain/gps_freshness_state.dart';
import 'package:sheikh_go_driver/features/gps/domain/tracking_status.dart';
import 'package:sheikh_go_driver/features/navigation/utils/gps_geo.dart' as nav;

/// SG-04 / M018 / M034 / M057: one Live / Stale / Offline rule, statuses that
/// age while no report arrives, and no old speed shown as current.
void main() {
  final now = DateTime.utc(2026, 12, 1, 12);
  DateTime ago(int minutes) => now.subtract(Duration(minutes: minutes));

  group('one freshness rule', () {
    test('Live under 5 min, Stale to 30 min, Offline after', () {
      expect(gpsFreshnessOf(ago(4), now: now), GpsFreshness.live);
      expect(gpsFreshnessOf(ago(6), now: now), GpsFreshness.stale);
      expect(gpsFreshnessOf(ago(29), now: now), GpsFreshness.stale);
      expect(gpsFreshnessOf(ago(31), now: now), GpsFreshness.offline);
      expect(gpsFreshnessOf(null, now: now), GpsFreshness.offline);
    });

    test('the fleet line names the tier', () {
      String line(int m) => formatGpsFreshness(
            latitude: 31.5,
            longitude: 74.3,
            lastUpdated: ago(m),
            now: now,
          );
      expect(line(1), startsWith('Live GPS'));
      expect(line(12), startsWith('Stale GPS'));
      expect(line(300), startsWith('Offline'));
    });
  });

  group('vehicle status', () {
    test('a 5-hour-old report is Offline, not Moving (the BWY 217 case)', () {
      expect(
        resolveFleetStatus(
            speed: 15, ignition: true, lastUpdated: ago(300), now: now),
        FleetTrackStatus.offline,
      );
    });

    test('a stale moving speed is not shown as Moving', () {
      expect(
        resolveFleetStatus(
            speed: 40, ignition: true, lastUpdated: ago(8), now: now),
        FleetTrackStatus.unknown,
      );
      expect(
        resolveFleetStatus(
            speed: 40, ignition: true, lastUpdated: ago(2), now: now),
        FleetTrackStatus.moving,
      );
    });

    test('a parked vehicle stays Parked while stale', () {
      expect(
        resolveFleetStatus(
            speed: 0, ignition: false, lastUpdated: ago(20), now: now),
        FleetTrackStatus.parked,
      );
    });

    test('statuses age without a new report (SignalR connected, no poll)', () {
      final list = [
        FleetVehicleLocation(
          vehicleId: 1,
          vehicleName: 'A',
          registrationNumber: 'BWY 217',
          status: FleetTrackStatus.moving,
          latitude: 31.5,
          longitude: 74.3,
          lastUpdated: ago(45),
          speed: 15,
          hasGps: true,
          ignition: true,
        ),
        const FleetVehicleLocation(
          vehicleId: 2,
          vehicleName: 'B',
          registrationNumber: 'NEW',
          status: FleetTrackStatus.neverSeen,
          speed: 0,
          hasGps: true,
        ),
      ];
      final aged = reageFleetLocations(list, now: now);
      expect(aged[0].status, FleetTrackStatus.offline);
      expect(aged[1].status, FleetTrackStatus.neverSeen);
      expect(identical(reageFleetLocations(aged, now: now), aged), isTrue);
    });

    test('an old speed is labelled "Last known"', () {
      expect(
        formatDisplaySpeedLabel(
          speed: 15,
          ignition: true,
          status: FleetTrackStatus.unknown,
          latitude: 31.5,
          longitude: 74.3,
          lastUpdated: ago(10),
          now: now,
        ),
        'Speed unavailable',
      );
      expect(
        formatDisplaySpeedLabel(
          speed: 15,
          ignition: true,
          status: FleetTrackStatus.offline,
          latitude: 31.5,
          longitude: 74.3,
          lastUpdated: ago(300),
          now: now,
        ),
        'Last known 15 km/h',
      );
    });
  });

  group('driver tracking status', () {
    test('says nothing was sent instead of "Sharing"', () {
      expect(
        describeTracking(tracking: true, online: true, now: now).label,
        'Waiting for first GPS fix',
      );
      final quiet = describeTracking(
          tracking: true, online: true, lastSentAt: ago(12), now: now);
      expect(quiet.label, 'Sharing · nothing sent for 12 min');
      expect(quiet.level, TrackingLevel.warning);
      expect(
        describeTracking(
                tracking: true, online: true, lastSentAt: ago(1), now: now)
            .level,
        TrackingLevel.ok,
      );
    });

    test('backlog, offline and stream errors are shown', () {
      expect(
        describeTracking(tracking: true, online: false, queued: 4, now: now)
            .label,
        'Saving offline · 4 waiting',
      );
      expect(
        describeTracking(
          tracking: true,
          online: true,
          lastSentAt: ago(1),
          streamError: 'denied',
          now: now,
        ).level,
        TrackingLevel.error,
      );
    });
  });

  group('navigation speed', () {
    test('drops to 0 once the fix is older than 15 s', () {
      final t = DateTime.utc(2026, 12, 1, 12);
      expect(nav.navSpeedKmh(10, t, now: t.add(const Duration(seconds: 5))),
          closeTo(36, 0.01));
      expect(
          nav.navSpeedKmh(10, t, now: t.add(const Duration(seconds: 20))), 0);
    });
  });
}
