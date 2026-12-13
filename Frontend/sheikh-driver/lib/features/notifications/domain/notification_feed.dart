import 'notification_models.dart';

/// One row of the Notification Center. Usually a single notification; for
/// routine ignition ON/OFF events of one vehicle it is a group of them.
class NotificationFeedItem {
  NotificationFeedItem(List<AppNotification> members)
      : assert(members.isNotEmpty),
        members = List<AppNotification>.unmodifiable(
          <AppNotification>[...members]
            ..sort((a, b) => b.createdAt.compareTo(a.createdAt)),
        );

  /// Newest first.
  final List<AppNotification> members;

  /// The newest notification — what the row opens and is styled after.
  AppNotification get lead => members.first;

  bool get isGroup => members.length > 1;

  /// Every server id behind this row, including duplicates already collapsed
  /// into a member by de-duplication. Marking the row read must clear all of
  /// them, or the unread badge stays ahead of the list.
  List<int> get allIds => [for (final m in members) ...m.allIds];

  bool get isRead => members.every((m) => m.isRead);

  DateTime get latestAt => lead.createdAt;
  DateTime get earliestAt => members.last.createdAt;

  /// Ignition states oldest → newest, e.g. [true, false] for ON → OFF.
  List<bool> get ignitionSequence => [
        for (final m in members.reversed)
          if (m.ignitionOn != null) m.ignitionOn!,
      ];
}

/// The Notification Center's notifications side, split from alerts.
class NotificationFeed {
  const NotificationFeed({
    required this.items,
    required this.alertMirrors,
  });

  /// Informational rows (plus, for users who have no Alerts screen, the
  /// alert-type rows too), newest first.
  final List<NotificationFeedItem> items;

  /// Alert-type notifications kept out of [items] because the user works them
  /// in the Alerts screen. Not hidden: their unread ones drive the
  /// "alerts need attention" banner.
  final List<AppNotification> alertMirrors;

  List<AppNotification> get unreadAlertMirrors =>
      alertMirrors.where((n) => !n.isRead).toList();

  int get unreadCount => items.where((i) => !i.isRead).length;

  static const empty = NotificationFeed(items: [], alertMirrors: []);
}

/// Consecutive ignition events of one vehicle closer than this are one row.
const ignitionGroupWindow = Duration(minutes: 60);

/// Builds the feed from the de-duplicated inbox list.
///
/// [splitAlerts] is true when the user has the Alerts screen (staff with GPS
/// view): alert-type rows then move to [NotificationFeed.alertMirrors] so
/// notifications and alerts are never mixed. Driver-only users keep them in
/// the list, where they are styled by severity.
NotificationFeed buildNotificationFeed(
  List<AppNotification> inbox, {
  required bool splitAlerts,
}) {
  final sorted = [...inbox]..sort((a, b) => b.createdAt.compareTo(a.createdAt));
  final mirrors = <AppNotification>[];
  final items = <NotificationFeedItem>[];

  // Open ignition group per vehicle key. A group keeps the slot of its
  // newest member, so the list stays in time order.
  final openGroups = <String, List<AppNotification>>{};
  final slots = <List<AppNotification>?>[];
  final singles = <int, AppNotification>{};

  for (final n in sorted) {
    if (splitAlerts && n.isAlertType) {
      mirrors.add(n);
      continue;
    }
    final key = _ignitionKey(n);
    if (key != null) {
      final open = openGroups[key];
      // Newest first: the gap to the previous (newer) member of the group.
      if (open != null &&
          open.last.createdAt.difference(n.createdAt) <= ignitionGroupWindow) {
        open.add(n);
        continue;
      }
      final group = <AppNotification>[n];
      openGroups[key] = group;
      slots.add(group);
      continue;
    }
    singles[slots.length] = n;
    slots.add(null);
  }

  for (var i = 0; i < slots.length; i++) {
    final g = slots[i];
    items.add(NotificationFeedItem(g ?? [singles[i]!]));
  }
  return NotificationFeed(items: items, alertMirrors: mirrors);
}

String? _ignitionKey(AppNotification n) {
  if (!n.isIgnitionEvent) return null;
  final v = n.vehicleLabel;
  if (v != null) return 'v:${v.toLowerCase()}';
  if (n.referenceId != null) return 'r:${n.referenceId}';
  return null;
}

/// Which date section a row falls in, by the device's local calendar day.
enum NotificationSection { today, yesterday, earlier }

NotificationSection sectionFor(DateTime at, {DateTime? now}) {
  final local = at.toLocal();
  final n = (now ?? DateTime.now()).toLocal();
  final today = DateTime(n.year, n.month, n.day);
  final day = DateTime(local.year, local.month, local.day);
  final diff = today.difference(day).inDays;
  if (diff <= 0) return NotificationSection.today;
  if (diff == 1) return NotificationSection.yesterday;
  return NotificationSection.earlier;
}

/// Category chip of the Notification Center.
enum NotificationKind { trip, vehicle, system }

NotificationKind kindOf(AppNotification n) {
  final c = n.category.toLowerCase();
  final t = n.type.toLowerCase();
  final m = (n.module ?? '').toLowerCase();
  if (c.contains('trip') ||
      t.contains('trip') ||
      t.contains('booking') ||
      m.contains('booking')) {
    return NotificationKind.trip;
  }
  final text = '${n.title} ${n.message}'.toLowerCase();
  if (n.isIgnitionEvent ||
      n.isAlertType ||
      c.contains('fleet') ||
      c.contains('fuel') ||
      m.contains('vehicle') ||
      m.contains('gps') ||
      m.contains('maintenance') ||
      t.contains('vehicle') ||
      text.contains('maintenance')) {
    return NotificationKind.vehicle;
  }
  return NotificationKind.system;
}
