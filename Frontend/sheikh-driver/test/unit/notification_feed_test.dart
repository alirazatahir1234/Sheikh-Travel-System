import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/notifications/domain/notification_feed.dart';
import 'package:sheikh_go_driver/features/notifications/domain/notification_models.dart';

AppNotification _n(
  int id, {
  String title = 'Trip #1042 completed',
  String message = 'Driver Imran · 46 km',
  String type = 'TripCompleted',
  String? module,
  bool isRead = false,
  int? referenceId,
  required DateTime at,
}) =>
    AppNotification(
      id: id,
      title: title,
      message: message,
      type: type,
      isRead: isRead,
      createdAt: at,
      module: module,
      referenceId: referenceId,
    );

final _t0 = DateTime.utc(2026, 12, 13, 9);

AppNotification _ignition(int id, bool on, DateTime at,
        {String plate = 'BWY 217'}) =>
    _n(
      id,
      title: on ? 'Ignition ON' : 'Ignition OFF',
      message: 'Vehicle $plate: ignition / ACC turned ${on ? 'ON' : 'OFF'}.',
      type: 'System',
      at: at,
    );

void main() {
  group('alert vs notification classification', () {
    test('escalations, offline and SOS are alert-type and critical', () {
      final esc = _n(
        1,
        title: 'Escalation L2: vehicle_offline',
        message: 'No acknowledgement for vehicle_offline (ref #50).',
        type: 'Sos',
        at: _t0,
      );
      final offline = _n(
        2,
        title: 'Vehicle offline alert',
        message: 'Vehicle #50 has not reported GPS for 30+ minutes.',
        type: 'VehicleOffline',
        at: _t0,
      );
      expect(esc.isAlertType, isTrue);
      expect(esc.severity, NotificationSeverity.critical);
      expect(offline.isAlertType, isTrue);
      expect(offline.severity, NotificationSeverity.critical);
    });

    test('fleet anomaly is an alert of warning severity', () {
      final a = _n(
        3,
        title: 'Fleet anomaly: sudden speed drop',
        message: 'Vehicle BWY 217: Speed dropped from 40 to 4 km/h.',
        type: 'System',
        at: _t0,
      );
      expect(a.isAlertType, isTrue);
      expect(a.severity, NotificationSeverity.warning);
      // An anomaly mentioning a vehicle is not an ignition event.
      expect(a.isIgnitionEvent, isFalse);
    });

    test('harsh braking is an Alert (warning), not a trip notification', () {
      // The real bug: it showed in BOTH the Alerts screen and the inbox.
      final hb = _n(
        9,
        title: 'Harsh braking',
        message: 'Vehicle BWY 217: harsh braking / hard stop detected.',
        type: 'System',
        at: _t0,
      );
      expect(hb.isAlertType, isTrue);
      expect(hb.severity, NotificationSeverity.warning);
      expect(hb.isIgnitionEvent, isFalse);
    });

    test('overspeed, geofence, tamper and power cut are alerts', () {
      for (final m in [
        'Vehicle LEB-8825: overspeed 95 km/h',
        'Vehicle LEB-8825 exited geofence Depot',
        'Device tamper detected on LEB-8825',
        'Main power disconnected on LEB-8825',
      ]) {
        expect(
            _n(1, title: 'Fleet event', message: m, type: 'System', at: _t0)
                .isAlertType,
            isTrue,
            reason: m);
      }
      // Power cut and tamper are critical; overspeed/geofence are warnings.
      expect(
        _n(1,
                title: 'Power cut',
                message: 'Main power disconnected',
                type: 'System',
                at: _t0)
            .severity,
        NotificationSeverity.critical,
      );
    });

    test('trips and ignition are plain notifications', () {
      expect(_n(4, at: _t0).isAlertType, isFalse);
      final ig = _ignition(5, true, _t0);
      expect(ig.isAlertType, isFalse);
      expect(ig.isIgnitionEvent, isTrue);
      expect(ig.ignitionOn, isTrue);
      expect(_ignition(6, false, _t0).ignitionOn, isFalse);
      expect(ig.vehicleLabel, 'BWY 217');
    });
  });

  group('buildNotificationFeed', () {
    final inbox = [
      _n(1, title: 'Escalation L1: vehicle_offline', type: 'Sos', at: _t0),
      _ignition(2, true, _t0.subtract(const Duration(minutes: 12))),
      _ignition(3, false, _t0.subtract(const Duration(minutes: 1))),
      _n(4, at: _t0.subtract(const Duration(minutes: 30))),
      _n(5,
          title: 'Harsh braking',
          message: 'Vehicle BWY 217: harsh braking / hard stop detected.',
          type: 'System',
          at: _t0.subtract(const Duration(minutes: 5))),
    ];

    test('staff with Alerts: alert rows move out of the list, never mixed', () {
      final feed = buildNotificationFeed(inbox, splitAlerts: true);
      // Both the escalation and the harsh-braking move to Alerts.
      expect(feed.alertMirrors.map((n) => n.id).toSet(), {1, 5});
      expect(
        feed.items.expand((i) => i.members).any((n) => n.isAlertType),
        isFalse,
      );
      expect(feed.unreadAlertMirrors.length, 2);
    });

    test('driver-only: alert rows stay inline (no Alerts screen to go to)', () {
      final feed = buildNotificationFeed(inbox, splitAlerts: false);
      expect(feed.alertMirrors, isEmpty);
      expect(feed.items.first.lead.id, 1);
    });

    test('ignition ON → OFF of one vehicle is one row carrying both ids', () {
      final feed = buildNotificationFeed(inbox, splitAlerts: true);
      expect(feed.items.length, 2);
      final group = feed.items.first;
      expect(group.isGroup, isTrue);
      expect(group.lead.id, 3);
      expect(group.allIds.toSet(), {2, 3});
      expect(group.ignitionSequence, [true, false]);
      // Newest first overall.
      expect(feed.items.last.lead.id, 4);
    });

    test('ignition events far apart or of other vehicles are not grouped', () {
      final feed = buildNotificationFeed([
        _ignition(1, true, _t0),
        _ignition(2, false, _t0.subtract(const Duration(hours: 3))),
        _ignition(3, true, _t0.subtract(const Duration(minutes: 5)),
            plate: 'LEA 1234'),
      ], splitAlerts: true);
      expect(feed.items.length, 3);
      expect(feed.items.every((i) => !i.isGroup), isTrue);
    });

    test('a group is read only when every member is read', () {
      final feed = buildNotificationFeed([
        _ignition(1, true, _t0),
        _n(
          2,
          title: 'Ignition OFF',
          message: 'Vehicle BWY 217: ignition / ACC turned OFF.',
          type: 'System',
          isRead: true,
          at: _t0.subtract(const Duration(minutes: 2)),
        ),
      ], splitAlerts: true);
      expect(feed.items.single.isRead, isFalse);
      expect(feed.unreadCount, 1);
    });

    test('collapsed duplicates inside a member are marked read too', () {
      final dup = _ignition(7, true, _t0).withGroup([5, 6, 7]);
      final feed = buildNotificationFeed([
        dup,
        _ignition(8, false, _t0.add(const Duration(minutes: 3))),
      ], splitAlerts: true);
      expect(feed.items.single.allIds.toSet(), {5, 6, 7, 8});
    });
  });

  group('sections and kinds', () {
    final now = DateTime(2026, 12, 13, 10);

    test('today / yesterday / earlier by local day', () {
      expect(sectionFor(DateTime(2026, 12, 13, 0, 5), now: now),
          NotificationSection.today);
      expect(sectionFor(DateTime(2026, 12, 12, 23, 59), now: now),
          NotificationSection.yesterday);
      expect(sectionFor(DateTime(2026, 12, 10), now: now),
          NotificationSection.earlier);
    });

    test('kind chips', () {
      expect(kindOf(_n(1, at: _t0)), NotificationKind.trip);
      expect(kindOf(_ignition(2, true, _t0)), NotificationKind.vehicle);
      expect(
        kindOf(_n(
          3,
          title: 'Maintenance due — Vehicle #42',
          message: 'Oil service in 500 km',
          type: 'System',
          at: _t0,
        )),
        NotificationKind.vehicle,
      );
      expect(
        kindOf(_n(
          4,
          title: 'Weekly report ready',
          message: 'Your report is ready',
          type: 'System',
          at: _t0,
        )),
        NotificationKind.system,
      );
    });
  });
}
