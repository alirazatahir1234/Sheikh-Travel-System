import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../dashboard/presentation/dashboard_notifier.dart';
import '../data/notifications_api.dart';
import '../domain/notification_models.dart';
import '../services/notifications_realtime_service.dart';
import '../../auth/data/auth_repository.dart';

enum NotificationMailbox { inbox, archived }

class NotificationsFilter {
  const NotificationsFilter({
    this.mailbox = NotificationMailbox.inbox,
    this.category,
  });

  final NotificationMailbox mailbox;
  final String? category;

  NotificationsFilter copyWith({
    NotificationMailbox? mailbox,
    String? category,
    bool clearCategory = false,
  }) =>
      NotificationsFilter(
        mailbox: mailbox ?? this.mailbox,
        category: clearCategory ? null : (category ?? this.category),
      );
}

final notificationsFilterProvider =
    StateProvider.autoDispose<NotificationsFilter>(
  (ref) => const NotificationsFilter(),
);

final notificationsListProvider =
    FutureProvider.autoDispose<List<AppNotification>>((ref) async {
  final filter = ref.watch(notificationsFilterProvider);
  final items = await ref.read(notificationsApiProvider).list(
        archived: filter.mailbox == NotificationMailbox.archived,
      );
  // Email / SMS / WhatsApp are delivery records, not inbox items. The unread
  // badge already counts only InApp/Browser/Push, so filter the list to match.
  final inbox = items.where((n) => n.isInboxChannel).toList();
  final deduped = _dedupeByReferenceAndType(inbox);
  final cat = filter.category;
  if (cat == null || cat.isEmpty) return deduped;
  return deduped.where((n) => n.category == cat).toList();
});

/// Keep the newest alert per trip/event so Accept retries don't spam Alerts.
@visibleForTesting
List<AppNotification> dedupeNotificationsForInbox(List<AppNotification> items) =>
    _dedupeByReferenceAndType(items.where((n) => n.isInboxChannel).toList());

List<AppNotification> _dedupeByReferenceAndType(List<AppNotification> items) {
  final best = <String, AppNotification>{};
  final groupIds = <String, List<int>>{};
  final passthrough = <AppNotification>[];
  for (final n in items) {
    if (n.referenceId == null) {
      passthrough.add(n);
      continue;
    }
    final key = '${n.referenceId}|${n.type}|${n.title}';
    (groupIds[key] ??= <int>[]).add(n.id);
    final existing = best[key];
    if (existing == null || n.createdAt.isAfter(existing.createdAt)) {
      best[key] = n;
    }
  }
  // Carry every collapsed id on the surviving row so marking it read clears
  // the whole group and the unread badge stays in step with the list.
  final merged = [
    for (final e in best.entries) e.value.withGroup(groupIds[e.key]!),
    ...passthrough,
  ]..sort((a, b) => b.createdAt.compareTo(a.createdAt));
  return merged;
}

final unreadNotificationsCountProvider =
    FutureProvider.autoDispose<int>((ref) async {
  // Keep badge alive with the shell; refresh via invalidate() after mark-read / FCM.
  return ref.read(notificationsApiProvider).unreadCount();
});

/// Starts [NotificationsRealtimeService] for the signed-in session and
/// invalidates the notifications list + unread badge on every `ReceiveNotification`
/// push. Watch this once from the app shell so a new row shows up without
/// waiting for FCM round-trip (push stays, as a backup / background delivery).
final notificationsRealtimeProvider = Provider<void>((ref) {
  final scope = ref.watch(sessionScopeKeyProvider);
  final service = NotificationsRealtimeService.instance;
  if (scope == null) {
    unawaited(service.disconnect());
    return;
  }
  unawaited(service.connect(identity: scope));
  final sub = service.updates.listen((_) {
    ref.invalidate(notificationsListProvider);
    ref.invalidate(unreadNotificationsCountProvider);
    ref.invalidate(dashboardProvider);
  });
  ref.onDispose(sub.cancel);
});

final foregroundBannerProvider =
    StateNotifierProvider<ForegroundBannerNotifier, ForegroundBannerEvent?>(
  (ref) {
    // A new notifier (no banner) when the account signs out or changes.
    ref.watch(sessionScopeKeyProvider);
    return ForegroundBannerNotifier();
  },
);

class ForegroundBannerNotifier extends StateNotifier<ForegroundBannerEvent?> {
  ForegroundBannerNotifier() : super(null);

  Timer? _timer;

  void show(ForegroundBannerEvent event) {
    _timer?.cancel();
    state = event;
    _timer = Timer(const Duration(seconds: 5), dismiss);
  }

  void dismiss() {
    _timer?.cancel();
    state = null;
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }
}

class NotificationsActions {
  NotificationsActions(this._ref);
  final Ref _ref;

  NotificationsApi get _api => _ref.read(notificationsApiProvider);

  void _refresh() {
    _ref.invalidate(notificationsListProvider);
    _ref.invalidate(unreadNotificationsCountProvider);
    // Dashboard "Alerts" KPI is a separate snapshot; refresh it too.
    _ref.invalidate(dashboardProvider);
  }

  Future<void> markRead(int id) async {
    await _api.markRead([id]);
    _refresh();
  }

  /// Marks every id collapsed into a de-duplicated row read, so the badge does
  /// not keep counting the hidden duplicates after the row is opened.
  Future<void> markReadGroup(AppNotification shown) async {
    await _api.markRead(shown.allIds);
    _refresh();
  }

  Future<void> markAllRead() async {
    // Empty list = mark all on the API (null body can fail model binding).
    await _api.markRead(const []);
    _refresh();
  }

  Future<void> archive(int id) async {
    await _api.archive([id]);
    _refresh();
  }

  Future<void> restore(int id) async {
    await _api.restore([id]);
    _refresh();
  }

  Future<void> delete(int id) async {
    await _api.delete(id);
    _refresh();
  }
}

final notificationsActionsProvider = Provider<NotificationsActions>(
  (ref) => NotificationsActions(ref),
);
