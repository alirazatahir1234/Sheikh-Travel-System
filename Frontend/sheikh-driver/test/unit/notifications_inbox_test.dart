import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/notifications/domain/notification_models.dart';
import 'package:sheikh_go_driver/features/notifications/presentation/notifications_notifier.dart';

AppNotification _n(
  int id, {
  int? referenceId,
  String type = 'TripAssigned',
  String title = 'Trip',
  String channel = 'InApp',
  DateTime? at,
}) =>
    AppNotification(
      id: id,
      title: title,
      message: 'm',
      type: type,
      isRead: false,
      createdAt: at ?? DateTime.utc(2026, 1, 1, 12),
      referenceId: referenceId,
      channel: channel,
    );

void main() {
  group('AppNotification channel (M054)', () {
    test('only InApp/Browser/Push are inbox channels', () {
      expect(_n(1, channel: 'InApp').isInboxChannel, isTrue);
      expect(_n(1, channel: 'Browser').isInboxChannel, isTrue);
      expect(_n(1, channel: 'Push').isInboxChannel, isTrue);
      expect(_n(1, channel: 'Email').isInboxChannel, isFalse);
      expect(_n(1, channel: 'Sms').isInboxChannel, isFalse);
      expect(_n(1, channel: 'WhatsApp').isInboxChannel, isFalse);
    });

    test('a missing channel defaults to InApp', () {
      expect(
          AppNotification.fromJson({'id': 1, 'title': 't'}).channel, 'InApp');
      expect(
        AppNotification.fromJson({'id': 1, 'channel': '  '}).channel,
        'InApp',
      );
    });
  });

  group('dedupeNotificationsForInbox (M054)', () {
    test('drops Email/SMS rows the badge never counts', () {
      final out = dedupeNotificationsForInbox([
        _n(1, referenceId: 10, channel: 'InApp'),
        _n(2, referenceId: 11, channel: 'Email'),
        _n(3, referenceId: 12, channel: 'Sms'),
      ]);
      expect(out.map((n) => n.id), [1]);
    });

    test('collapsed row carries every id in its group', () {
      final out = dedupeNotificationsForInbox([
        _n(1, referenceId: 10, at: DateTime.utc(2026, 1, 1, 10)),
        _n(2, referenceId: 10, at: DateTime.utc(2026, 1, 1, 12)),
        _n(3, referenceId: 10, at: DateTime.utc(2026, 1, 1, 11)),
      ]);
      expect(out.length, 1);
      // Newest survives as the shown row...
      expect(out.single.id, 2);
      // ...but marking it read must clear all three.
      expect(out.single.allIds.toSet(), {1, 2, 3});
    });

    test('rows without a referenceId are each their own id', () {
      final out = dedupeNotificationsForInbox([_n(5)]);
      expect(out.single.allIds, [5]);
    });
  });
}
