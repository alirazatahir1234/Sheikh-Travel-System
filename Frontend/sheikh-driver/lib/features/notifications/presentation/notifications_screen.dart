import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../../trips/presentation/trips_notifier.dart';
import '../domain/notification_models.dart';
import '../services/notification_deep_link.dart';
import 'notifications_notifier.dart';

enum _AlertTab { all, unread, trips, safety, compliance }

/// Tab buckets match the dispatch categories drivers are briefed on.
/// A notification is matched on both `category` (backend module) and `type`
/// so alerts still land in the right tab when the module field is absent.
bool _isTrip(AppNotification n) {
  final s = '${n.category} ${n.type}'.toLowerCase();
  return s.contains('trip') || s.contains('booking') || s.contains('dispatch');
}

bool _isSafety(AppNotification n) {
  final s = '${n.category} ${n.type}'.toLowerCase();
  return s.contains('sos') ||
      s.contains('safety') ||
      s.contains('fatigue') ||
      s.contains('accident') ||
      s.contains('panic') ||
      s.contains('speed') ||
      s.contains('alert');
}

bool _isCompliance(AppNotification n) {
  final s = '${n.category} ${n.type}'.toLowerCase();
  return s.contains('compliance') ||
      s.contains('document') ||
      s.contains('inspection') ||
      s.contains('licen') ||
      s.contains('permit') ||
      s.contains('expir');
}

class NotificationsScreen extends ConsumerStatefulWidget {
  const NotificationsScreen({super.key});

  @override
  ConsumerState<NotificationsScreen> createState() =>
      _NotificationsScreenState();
}

class _NotificationsScreenState extends ConsumerState<NotificationsScreen> {
  _AlertTab _tab = _AlertTab.all;

  List<AppNotification> _applyTab(List<AppNotification> items) {
    switch (_tab) {
      case _AlertTab.all:
        return items;
      case _AlertTab.unread:
        return items.where((n) => !n.isRead).toList();
      case _AlertTab.trips:
        return items.where(_isTrip).toList();
      case _AlertTab.safety:
        return items.where(_isSafety).toList();
      case _AlertTab.compliance:
        return items.where(_isCompliance).toList();
    }
  }

  @override
  Widget build(BuildContext context) {
    final filter = ref.watch(notificationsFilterProvider);
    final async = ref.watch(notificationsListProvider);
    final actions = ref.read(notificationsActionsProvider);
    final unreadCount =
        ref.watch(unreadNotificationsCountProvider).valueOrNull ?? 0;

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: const Text('Notifications'),
        actions: [
          if (filter.mailbox == NotificationMailbox.inbox)
            TextButton(
              onPressed: () async {
                await actions.markAllRead();
                if (context.mounted) {
                  ScaffoldMessenger.of(context).showSnackBar(
                    const SnackBar(content: Text('Marked all as read')),
                  );
                }
              },
              child: const Text('Mark all read'),
            ),
        ],
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
            child: SingleChildScrollView(
              scrollDirection: Axis.horizontal,
              child: Row(
                children: [
                  _TabChip(
                    label: 'All',
                    selected: _tab == _AlertTab.all,
                    onTap: () => setState(() => _tab = _AlertTab.all),
                  ),
                  const SizedBox(width: 8),
                  _TabChip(
                    label: unreadCount > 0 ? 'Unread ($unreadCount)' : 'Unread',
                    selected: _tab == _AlertTab.unread,
                    onTap: () => setState(() => _tab = _AlertTab.unread),
                  ),
                  const SizedBox(width: 8),
                  _TabChip(
                    label: 'Trips',
                    selected: _tab == _AlertTab.trips,
                    onTap: () => setState(() => _tab = _AlertTab.trips),
                  ),
                  const SizedBox(width: 8),
                  _TabChip(
                    label: 'Safety',
                    selected: _tab == _AlertTab.safety,
                    onTap: () => setState(() => _tab = _AlertTab.safety),
                  ),
                  const SizedBox(width: 8),
                  _TabChip(
                    label: 'Compliance',
                    selected: _tab == _AlertTab.compliance,
                    onTap: () => setState(() => _tab = _AlertTab.compliance),
                  ),
                ],
              ),
            ),
          ),
          const SizedBox(height: 8),
          Expanded(
            child: async.when(
              loading: () => const Center(child: SgBrandLoader()),
              error: (e, _) => SgErrorView(
                message: '$e',
                onRetry: () => ref.invalidate(notificationsListProvider),
              ),
              data: (items) {
                final filtered = _applyTab(items);
                if (filtered.isEmpty) {
                  return SgEmptyState(
                    icon: Icons.notifications_none_rounded,
                    title: _tab == _AlertTab.all
                        ? 'No notifications'
                        : 'Nothing in ${_tabLabel(_tab)}',
                    subtitle: 'You are all caught up.',
                  );
                }
                return RefreshIndicator(
                  color: AppColors.primary,
                  onRefresh: () async =>
                      ref.invalidate(notificationsListProvider),
                  child: ListView.separated(
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                    itemCount: filtered.length,
                    separatorBuilder: (_, __) => const SizedBox(height: 8),
                    itemBuilder: (_, i) => _AlertCard(
                      notification: filtered[i],
                      archived: filter.mailbox == NotificationMailbox.archived,
                    ),
                  ),
                );
              },
            ),
          ),
        ],
      ),
    );
  }
}

String _tabLabel(_AlertTab tab) => switch (tab) {
      _AlertTab.all => 'All',
      _AlertTab.unread => 'Unread',
      _AlertTab.trips => 'Trips',
      _AlertTab.safety => 'Safety',
      _AlertTab.compliance => 'Compliance',
    };

class _TabChip extends StatelessWidget {
  const _TabChip({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      onTap: onTap,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 8),
        decoration: BoxDecoration(
          color: selected ? AppColors.primary : Colors.white,
          borderRadius: BorderRadius.circular(AppRadii.pill),
          border: Border.all(
            color: selected ? AppColors.primary : context.sg.border,
          ),
          boxShadow: selected ? null : AppShadows.card,
        ),
        child: Text(
          label,
          style: TextStyle(
            fontSize: 13,
            fontWeight: FontWeight.w600,
            color: selected ? Colors.white : context.sg.textSecondary,
          ),
        ),
      ),
    );
  }
}

class _AlertCard extends ConsumerWidget {
  const _AlertCard({
    required this.notification,
    required this.archived,
  });

  final AppNotification notification;
  final bool archived;

  String _timeAgo(DateTime dt) {
    final d = DateTime.now().difference(dt);
    if (d.inMinutes < 1) return 'Just now';
    if (d.inMinutes < 60) return '${d.inMinutes}m ago';
    if (d.inHours < 24) return '${d.inHours}h ago';
    return DateFormat('dd MMM').format(dt);
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final actions = ref.read(notificationsActionsProvider);
    final color =
        notification.isRead ? context.sg.textSecondary : AppColors.primary;
    final display = notification.title.isNotEmpty
        ? notification.title
        : notification.message;

    Future<void> open() async {
      if (!notification.isRead && !archived) {
        await actions.markRead(notification.id);
      }
      final session = ref.read(authRepositoryProvider).session;
      final forDriver = session != null &&
          (session.isDriverOnly || session.authMode == AuthMode.driver);
      final route = NotificationDeepLink.fromNotification(
        notification,
        forDriver: forDriver,
      );
      if (route != null && context.mounted) {
        context.push(route);
      }
    }

    return SgCard(
      onTap: open,
      padding: const EdgeInsets.all(14),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Container(
            width: 40,
            height: 40,
            decoration: BoxDecoration(
              color: color.withValues(alpha: 0.12),
              borderRadius: BorderRadius.circular(AppRadii.sm),
            ),
            child: Icon(_iconFor(notification), color: color, size: 20),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  display,
                  style: TextStyle(
                    color: context.sg.textPrimary,
                    fontWeight:
                        notification.isRead ? FontWeight.w500 : FontWeight.w700,
                    fontSize: 14,
                  ),
                ),
                if (notification.title.isNotEmpty &&
                    notification.message.isNotEmpty) ...[
                  const SizedBox(height: 4),
                  Text(
                    notification.message,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      color: context.sg.textSecondary,
                      fontSize: 12,
                    ),
                  ),
                ],
                const SizedBox(height: 6),
                Text(
                  _timeAgo(notification.createdAt.toLocal()),
                  style: TextStyle(
                    color: context.sg.textMuted,
                    fontSize: 11,
                  ),
                ),
                if (!archived &&
                    notification.referenceId != null &&
                    notification.type.toLowerCase().contains('driverassigned'))
                  _DispatchActions(notification: notification),
              ],
            ),
          ),
          if (!notification.isRead && !archived)
            Container(
              width: 8,
              height: 8,
              margin: const EdgeInsetsDirectional.only(start: 6, top: 6),
              decoration: const BoxDecoration(
                color: AppColors.primary,
                shape: BoxShape.circle,
              ),
            ),
        ],
      ),
    );
  }

  IconData _iconFor(AppNotification n) {
    final t = n.type.toLowerCase();
    final c = n.category.toLowerCase();
    if (t.contains('sos') || c.contains('sos')) return Icons.sos_outlined;
    if (t.contains('cancel')) return Icons.cancel_outlined;
    if (c.contains('inspection')) return Icons.fact_check_outlined;
    if (t.contains('booking') || t.contains('trip') || c.contains('trip')) {
      return Icons.directions_car_outlined;
    }
    return Icons.notifications_outlined;
  }
}

/// Inline Accept / Decline for trip-dispatch notifications.
/// Only rendered while the trip can still be accepted, so stale alerts
/// never show an action the backend would refuse.
class _DispatchActions extends ConsumerStatefulWidget {
  const _DispatchActions({required this.notification});
  final AppNotification notification;

  @override
  ConsumerState<_DispatchActions> createState() => _DispatchActionsState();
}

class _DispatchActionsState extends ConsumerState<_DispatchActions> {
  bool _busy = false;

  Future<void> _run(int tripId, String action, {String? reason}) async {
    setState(() => _busy = true);
    try {
      final offlineMsg = await ref
          .read(tripsProvider.notifier)
          .advance(tripId, action, reason: reason);
      if (!widget.notification.isRead) {
        await ref
            .read(notificationsActionsProvider)
            .markRead(widget.notification.id);
      }
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(offlineMsg ??
              (action == 'Accept' ? 'Trip accepted.' : 'Trip declined.')),
          backgroundColor:
              offlineMsg != null ? AppColors.warning : AppColors.success,
        ),
      );
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(ErrorHandler.message(e)),
          backgroundColor: AppColors.error,
        ),
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _decline(int tripId) async {
    final reason = await showSgTextEntrySheet(
      context,
      title: 'Reason for rejection',
      hint: 'Why are you rejecting this trip?',
      textCapitalization: TextCapitalization.sentences,
      maxLines: 3,
    );
    if (reason != null && reason.isNotEmpty && mounted) {
      await _run(tripId, 'Reject', reason: reason);
    }
  }

  @override
  Widget build(BuildContext context) {
    final refId = widget.notification.referenceId!;
    final trip = ref
        .watch(tripsProvider)
        .valueOrNull
        ?.where((t) => t.matchesRouteId(refId))
        .firstOrNull;
    if (trip == null || !trip.canAccept) return const SizedBox.shrink();

    return Padding(
      padding: const EdgeInsets.only(top: 10),
      child: Row(
        children: [
          Expanded(
            child: FilledButton(
              onPressed: _busy ? null : () => _run(trip.routeId, 'Accept'),
              style: FilledButton.styleFrom(
                backgroundColor: AppColors.primary,
                minimumSize: const Size.fromHeight(40),
              ),
              child: const Text('Accept'),
            ),
          ),
          if (trip.canReject) ...[
            const SizedBox(width: 8),
            Expanded(
              child: OutlinedButton(
                onPressed: _busy ? null : () => _decline(trip.routeId),
                style: OutlinedButton.styleFrom(
                  foregroundColor: AppColors.error,
                  side: const BorderSide(color: AppColors.error),
                  minimumSize: const Size.fromHeight(40),
                ),
                child: const Text('Decline'),
              ),
            ),
          ],
        ],
      ),
    );
  }
}
