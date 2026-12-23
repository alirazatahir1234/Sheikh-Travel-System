import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/notifications/domain/notification_models.dart';
import 'package:sheikh_go_driver/features/notifications/services/notification_deep_link.dart';

void main() {
  group('NotificationDeepLink.resolve', () {
    test('maps fuel module to /fuel', () {
      expect(NotificationDeepLink.resolve(module: 'Fuel'), '/fuel');
    });

    test('maps trip with reference to /trips/:id', () {
      expect(
        NotificationDeepLink.resolve(type: 'TripStarted', referenceId: 42),
        '/trips/42',
      );
    });

    test('sos opens the SOS screen; its id is not a GPS alert id', () {
      expect(
        NotificationDeepLink.resolve(
            type: 'Sos', module: 'Fleet', referenceId: 9),
        '/alerts/sos',
      );
    });

    test('anomaly, maintenance and accident risk open screens that exist', () {
      expect(
        NotificationDeepLink.resolve(type: 'DrivingAnomaly', referenceId: 4),
        '/alerts/anomalies',
      );
      expect(
        NotificationDeepLink.resolve(
            type: 'MaintenanceScheduled', referenceId: 4),
        '/fleet/maintenance',
      );
      expect(
        NotificationDeepLink.resolve(
            type: 'MaintenanceDue', referenceId: 4, forDriver: true),
        '/more/maintenance/upcoming',
      );
      // A SmartAlerts id: /alerts/4 would show another vehicle's alert.
      expect(
        NotificationDeepLink.resolve(
            type: 'AccidentRisk', module: 'Fleet', referenceId: 4),
        '/notifications',
      );
      expect(
        NotificationDeepLink.resolve(type: 'PowerCut', referenceId: 4),
        '/alerts/4',
      );
    });

    test('maps sos to notifications for drivers', () {
      expect(
        NotificationDeepLink.resolve(type: 'Sos', forDriver: true),
        '/notifications',
      );
    });

    test('maps payment to earnings', () {
      expect(
        NotificationDeepLink.resolve(type: 'PaymentReceived'),
        '/earnings',
      );
    });

    test('maps gps / fleet to fleet map for staff', () {
      expect(
        NotificationDeepLink.resolve(type: 'VehicleOffline'),
        '/fleet/map',
      );
    });

    test('maps gps / fleet to live for drivers', () {
      expect(
        NotificationDeepLink.resolve(type: 'VehicleOffline', forDriver: true),
        '/live',
      );
    });

    test('maps driver module to drivers list', () {
      expect(NotificationDeepLink.resolve(module: 'Drivers'), '/more/drivers');
    });
  });

  group('NotificationDeepLink.fromData', () {
    test('prefers explicit route', () {
      expect(
        NotificationDeepLink.fromData({'route': '/documents'}),
        '/documents',
      );
    });

    test('adapts staff alert route for drivers', () {
      expect(
        NotificationDeepLink.fromData(
          {'route': '/alerts/7'},
          forDriver: true,
        ),
        '/notifications',
      );
    });

    test('uses tripId', () {
      expect(
        NotificationDeepLink.fromData({'tripId': '15'}),
        '/trips/15',
      );
    });

    test('uses alertId', () {
      expect(
        NotificationDeepLink.fromData({'alertId': '7'}),
        '/alerts/7',
      );
    });

    test('maps alertId to notifications for drivers', () {
      expect(
        NotificationDeepLink.fromData({'alertId': '7'}, forDriver: true),
        '/notifications',
      );
    });
  });

  group('AppNotification.fromJson', () {
    test('maps numeric type enum', () {
      final n = AppNotification.fromJson({
        'id': 1,
        'title': 'Trip',
        'message': 'Assigned',
        'type': 7,
        'isRead': false,
        'createdAt': '2026-07-01T12:00:00Z',
        'module': 'Trips',
        'referenceId': 9,
      });
      expect(n.type, 'TripDriverAssigned');
      expect(n.category, 'Trips');
      expect(
        NotificationDeepLink.fromNotification(n),
        '/trips/9',
      );
    });
  });
}
