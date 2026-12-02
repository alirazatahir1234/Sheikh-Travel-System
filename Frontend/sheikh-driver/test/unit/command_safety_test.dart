import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/command_safety.dart';
import 'package:sheikh_go_driver/features/notifications/domain/notification_models.dart';
import 'package:sheikh_go_driver/features/notifications/services/notification_deep_link.dart';

void main() {
  group('commandStatusLabel', () {
    test('plain names for the Command Center states', () {
      expect(commandStatusLabel('PendingApproval'), 'Awaiting approval');
      expect(commandStatusLabel('armed'), 'Armed');
      expect(commandStatusLabel('expired'), 'Expired');
      expect(commandStatusLabel('acknowledged'), 'Confirmed');
      expect(commandStatusLabel('not_configured'), 'Not delivered');
      expect(commandStatusLabel('somethingNew'), 'somethingNew');
    });
  });

  group('immobilise confirmation', () {
    test('plate match ignores case and spaces', () {
      expect(plateMatches('lea 1234', 'LEA-1234'), isFalse);
      expect(plateMatches('lea1234', 'LEA 1234'), isTrue);
      expect(plateMatches('', ''), isFalse);
    });

    test('needs a reason, a note for Other and the typed plate', () {
      String? p(String? reason, String note, String typed) => immobiliseProblem(
            reason: reason,
            note: note,
            typedPlate: typed,
            plate: 'LEA 1234',
          );
      expect(p(null, '', 'LEA 1234'), 'Choose a reason.');
      expect(p('Other', ' ', 'LEA 1234'), contains('note'));
      expect(p('Unpaid rental', '', 'LEB 1234'), contains('LEA 1234'));
      expect(p('Unpaid rental', '', 'lea 1234'), isNull);
      expect(p('Other', 'Customer called', 'LEA1234'), isNull);
    });
  });

  group('willBeArmed', () {
    final now = DateTime.utc(2026, 11, 30, 12);
    test('moving, unknown or stale position is armed', () {
      expect(willBeArmed(speedKmh: 40, lastFix: now, now: now), isTrue);
      expect(willBeArmed(speedKmh: 10, lastFix: now, now: now), isTrue);
      expect(willBeArmed(speedKmh: null, lastFix: null, now: now), isTrue);
      expect(
        willBeArmed(
          speedKmh: 0,
          lastFix: now.subtract(const Duration(minutes: 11)),
          now: now,
        ),
        isTrue,
      );
    });
    test('stopped with a fresh position is sent now', () {
      expect(willBeArmed(speedKmh: 3, lastFix: now, now: now), isFalse);
    });
  });

  group('engineControlState', () {
    final t = DateTime.utc(2026, 11, 30, 10);
    ({String type, String status, DateTime requestedAt}) c(
      String type,
      String status,
      int minutes,
    ) =>
        (type: type, status: status, requestedAt: t.add(Duration(minutes: minutes)));

    test('newest engine command decides', () {
      expect(engineControlState(const []), EngineControlState.normal);
      expect(
        engineControlState([c('engineStop', 'acknowledged', 1)]),
        EngineControlState.immobilised,
      );
      expect(
        engineControlState([
          c('engineStop', 'acknowledged', 1),
          c('engineResume', 'acknowledged', 2),
        ]),
        EngineControlState.normal,
      );
      expect(
        engineControlState([c('engineStop', 'armed', 1), c('status', 'sent', 3)]),
        EngineControlState.armed,
      );
      expect(
        engineControlState([c('engineStop', 'PendingApproval', 1)]),
        EngineControlState.awaitingApproval,
      );
    });

    test('a failed Restore leaves the vehicle immobilised', () {
      expect(
        engineControlState([
          c('engineStop', 'acknowledged', 1),
          c('engineResume', 'failed', 2),
        ]),
        EngineControlState.immobilised,
      );
    });
  });

  group('Command Center push routing', () {
    test('approval opens the inbox, other notices open the hub', () {
      expect(
        NotificationDeepLink.fromData({
          'module': 'gps-commands',
          'type': 'gps.command.approval',
          'referenceId': '12',
        }),
        '/gps/command-approvals',
      );
      expect(
        NotificationDeepLink.fromData({
          'module': 'gps-commands',
          'type': 'gps.command.failed',
          'referenceId': '12',
        }),
        '/gps/commands',
      );
    });

    test('drivers only get the notice', () {
      expect(
        NotificationDeepLink.fromData(
          {'module': 'gps-commands', 'type': 'gps.command.driver_notice'},
          forDriver: true,
        ),
        '/notifications',
      );
    });

    test('bell notification uses the template key', () {
      final n = AppNotification.fromJson({
        'id': 1,
        'title': 'Approval needed',
        'message': 'Immobilise LEA 1234',
        'type': 'System',
        'isRead': false,
        'createdAt': '2026-11-30T12:00:00Z',
        'module': 'gps-commands',
        'referenceId': 12,
        'templateKey': 'gps.command.approval',
      });
      expect(NotificationDeepLink.fromNotification(n), '/gps/command-approvals');
      // A de-duplicated inbox row keeps the template key.
      expect(
        NotificationDeepLink.fromNotification(n.withGroup([1, 2])),
        '/gps/command-approvals',
      );
    });

    test('server push: type is the notification type, templateKey says which',
        () {
      expect(
        NotificationDeepLink.fromData({
          'notificationId': '5',
          'type': 'EngineCommandSent',
          'module': 'gps-commands',
          'referenceId': '12',
          'templateKey': 'gps.command.approval',
        }),
        '/gps/command-approvals',
      );
      expect(
        NotificationDeepLink.fromData({
          'type': 'EngineCommandSent',
          'module': 'gps-commands',
          'templateKey': 'gps.command.failed',
        }),
        '/gps/commands',
      );
    });
  });
}
