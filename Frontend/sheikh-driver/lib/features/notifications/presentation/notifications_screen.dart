import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/format/format.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../alerts/presentation/alerts_notifier.dart';
import '../../alerts/presentation/owner_inbox_notifier.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../domain/notification_feed.dart';
import '../domain/notification_models.dart';
import '../services/notification_deep_link.dart';
import 'notifications_notifier.dart';
import 'widgets/notification_center_tabs.dart';
import '../../../core/l10n/l10n.dart';

enum _Filter { all, unread, trips, vehicles, system }

/// Notification Center — notifications side.
///
/// Every "notifications" entry point in the app (bells, push taps, banners,
/// menu rows) routes to `/notifications`, which builds this screen. Staff with
/// the Alerts screen get an Alerts | Notifications switch and alert-type rows
/// move to Alerts (shown here only as an "alerts need attention" banner), so
/// alerts and notifications are never mixed. The list is the signed-in
/// tenant's only: the API scopes it by the token and the providers drop it on
/// sign-out or account switch.
class NotificationsScreen extends ConsumerStatefulWidget {
  const NotificationsScreen({super.key});

  @override
  ConsumerState<NotificationsScreen> createState() =>
      _NotificationsScreenState();
}

class _NotificationsScreenState extends ConsumerState<NotificationsScreen> {
  _Filter _filter = _Filter.all;

  bool _openedFromAlerts() {
    try {
      return GoRouterState.of(context).uri.queryParameters['from'] == 'alerts';
    } on Object catch (_) {
      // Not built by the router (e.g. a bare widget test).
      return false;
    }
  }

  void _goToAlerts() {
    if (_openedFromAlerts() && context.canPop()) {
      context.pop();
    } else {
      context.go('/alerts');
    }
  }

  List<NotificationFeedItem> _applyFilter(List<NotificationFeedItem> items) {
    switch (_filter) {
      case _Filter.all:
        return items;
      case _Filter.unread:
        return items.where((i) => !i.isRead).toList();
      case _Filter.trips:
        return items
            .where((i) => kindOf(i.lead) == NotificationKind.trip)
            .toList();
      case _Filter.vehicles:
        return items
            .where((i) => kindOf(i.lead) == NotificationKind.vehicle)
            .toList();
      case _Filter.system:
        return items
            .where((i) => kindOf(i.lead) == NotificationKind.system)
            .toList();
    }
  }

  Future<void> _markAllRead() async {
    await ref.read(notificationsActionsProvider).markAllRead();
    if (mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.markedAllAsRead)),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final filter = ref.watch(notificationsFilterProvider);
    final archived = filter.mailbox == NotificationMailbox.archived;
    final feedAsync = ref.watch(notificationFeedProvider);
    final session = ref.watch(fleetSessionProvider);
    final canSeeAlerts = canSeeAlertsFor(session);
    // Only staff with the Alerts screen load alert stats (drivers can't).
    // One "needs attention" number for the Alerts badge and the banner:
    // the open alerts (the Active tab's count), not the all-time stat. Owners
    // have their own to-do list and its number, the same as on Home.
    final inbox = canSeeAlerts && (session?.isOwnerTracking ?? false)
        ? ref.watch(ownerInboxProvider)
        : null;
    final alertsWaiting = !canSeeAlerts
        ? 0
        : inbox == null
            ? ref.watch(alertsProvider).valueOrNull?.openAlertsCount ?? 0
            : (inbox.loading ? 0 : inbox.count);
    // Notifications badge = visible unread rows, so it matches the Unread chip.
    final notifUnread = feedAsync.valueOrNull?.unreadCount ?? 0;
    final company = session?.companyName?.trim();

    // Light status-bar icons over the teal header (iOS and Android).
    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.light,
      child: Scaffold(
        backgroundColor: context.sg.surface,
        body: Column(
          children: [
            _Header(
              company: (company == null || company.isEmpty) ? null : company,
              showTabs: canSeeAlerts,
              alertsCount: alertsWaiting,
              unreadCount: notifUnread,
              onAlerts: _goToAlerts,
            ),
            Expanded(
              child: feedAsync.when(
                skipLoadingOnRefresh: true,
                loading: () => const Center(child: SgBrandLoader()),
                error: (e, _) => SgErrorView(
                  message: '$e',
                  onRetry: () => ref.invalidate(notificationFeedProvider),
                ),
                data: (feed) {
                  return _FeedBody(
                    feed: feed,
                    visible: _applyFilter(feed.items),
                    filter: _filter,
                    archived: archived,
                    alertsWaiting: alertsWaiting,
                    ownerCountLabel: inbox?.countLabel,
                    showAlertBanner: canSeeAlerts && !archived,
                    onFilter: (f) => setState(() => _filter = f),
                    onMarkAllRead: _markAllRead,
                    onViewAlerts: () async {
                      // Opening Alerts is reading those rows: clear them so the
                      // badge matches what is left here.
                      final ids = [
                        for (final n in feed.unreadAlertMirrors) ...n.allIds,
                      ];
                      // Read before navigating: this screen may be gone after.
                      final actions = ref.read(notificationsActionsProvider);
                      _goToAlerts();
                      await actions.markIdsRead(ids);
                    },
                    onRefresh: () async {
                      ref.invalidate(notificationsListProvider);
                      ref.invalidate(unreadNotificationsCountProvider);
                      await ref.read(notificationFeedProvider.future);
                    },
                  );
                },
              ),
            ),
          ],
        ),
      ),
    );
  }
}

// ── Header ──────────────────────────────────────────────────────────────

class _Header extends StatelessWidget {
  const _Header({
    required this.company,
    required this.showTabs,
    required this.alertsCount,
    required this.unreadCount,
    required this.onAlerts,
  });

  final String? company;
  final bool showTabs;
  final int alertsCount;
  final int unreadCount;
  final VoidCallback onAlerts;

  @override
  Widget build(BuildContext context) {
    final canPop = GoRouter.of(context).canPop();
    return Container(
      color: AppColors.primary,
      child: SafeArea(
        bottom: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(8, 8, 16, 16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  if (canPop)
                    IconButton(
                      tooltip: context.l10n.back,
                      onPressed: () => context.pop(),
                      icon: const Icon(
                        Icons.arrow_back_ios_new_rounded,
                        size: 18,
                        color: Colors.white,
                      ),
                    )
                  else
                    const SizedBox(width: 8),
                  Expanded(
                    child: SgFitText(
                      child: Text(
                        context.l10n.ncTitle,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: const TextStyle(
                          fontSize: 20,
                          fontWeight: FontWeight.w700,
                          color: Colors.white,
                        ),
                      ),
                    ),
                  ),
                  if (company != null) _TenantChip(name: company!),
                ],
              ),
              if (showTabs) ...[
                const SizedBox(height: 14),
                Padding(
                  padding: const EdgeInsetsDirectional.only(start: 8),
                  child: NotificationCenterTabs(
                    selected: NotificationCenterTab.notifications,
                    alertsCount: alertsCount,
                    notificationsCount: unreadCount,
                    onSelected: (tab) {
                      if (tab == NotificationCenterTab.alerts) onAlerts();
                    },
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

/// Which company's data this is — always visible, so a user signed in to
/// several fleets never confuses one tenant's notifications with another's.
class _TenantChip extends StatelessWidget {
  const _TenantChip({required this.name});

  final String name;

  @override
  Widget build(BuildContext context) {
    return ConstrainedBox(
      constraints: BoxConstraints(
        maxWidth: math.min(160, MediaQuery.sizeOf(context).width * 0.36),
      ),
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
        decoration: BoxDecoration(
          color: Colors.white.withValues(alpha: 0.14),
          borderRadius: BorderRadius.circular(AppRadii.pill),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            const Icon(
              Icons.apartment_rounded,
              size: 14,
              color: Color(0xFFCFE5E2),
            ),
            const SizedBox(width: 6),
            Flexible(
              child: SgFitText(
                child: Text(
                  name,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                    color: Colors.white,
                  ),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

// ── Body ────────────────────────────────────────────────────────────────

class _FeedBody extends StatelessWidget {
  const _FeedBody({
    required this.feed,
    required this.visible,
    required this.filter,
    required this.archived,
    required this.alertsWaiting,
    required this.ownerCountLabel,
    required this.showAlertBanner,
    required this.onFilter,
    required this.onMarkAllRead,
    required this.onViewAlerts,
    required this.onRefresh,
  });

  final NotificationFeed feed;
  final List<NotificationFeedItem> visible;
  final _Filter filter;
  final bool archived;
  final int alertsWaiting;

  /// "12" or "1000+" for owners; null for everyone else.
  final String? ownerCountLabel;
  final bool showAlertBanner;
  final ValueChanged<_Filter> onFilter;
  final Future<void> Function() onMarkAllRead;
  final Future<void> Function() onViewAlerts;
  final Future<void> Function() onRefresh;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final unread = feed.unreadCount;

    final sections = <NotificationSection, List<NotificationFeedItem>>{};
    for (final item in visible) {
      (sections[sectionFor(item.latestAt)] ??= <NotificationFeedItem>[])
          .add(item);
    }

    final children = <Widget>[
      _FilterChips(
        selected: filter,
        unread: unread,
        onSelected: onFilter,
      ),
      const SizedBox(height: 12),
      if (showAlertBanner && alertsWaiting > 0) ...[
        _AlertsBanner(
          title: ownerCountLabel == null
              ? l10n.ncAlertsBanner(alertsWaiting)
              : l10n.owNeedsYou(alertsWaiting, ownerCountLabel!),
          // About acknowledging, which owners do not see by that name.
          body: ownerCountLabel == null ? l10n.ncAlertsBannerBody : null,
          onView: onViewAlerts,
        ),
        const SizedBox(height: 12),
      ],
    ];

    if (visible.isEmpty) {
      children.add(
        Padding(
          padding: const EdgeInsets.only(top: 48),
          child: SgEmptyState(
            icon: Icons.notifications_none_rounded,
            title: filter == _Filter.all
                ? l10n.noNotifications
                : l10n.ncNothingInFilter,
            subtitle: l10n.youAreAllCaughtUp,
          ),
        ),
      );
    } else {
      var first = true;
      for (final s in NotificationSection.values) {
        final rows = sections[s];
        if (rows == null || rows.isEmpty) continue;
        children.add(
          _SectionLabel(
            label: switch (s) {
              NotificationSection.today => l10n.ncToday,
              NotificationSection.yesterday => l10n.yesterday,
              NotificationSection.earlier => l10n.ncEarlier,
            },
            // "Mark all read" sits beside the first section, as designed.
            trailing: first && unread > 0 && !archived
                ? TextButton(
                    onPressed: onMarkAllRead,
                    child: Text(l10n.markAllRead),
                  )
                : null,
          ),
        );
        first = false;
        children.add(_SectionCard(rows: rows, archived: archived));
        children.add(const SizedBox(height: 16));
      }
    }

    return RefreshIndicator(
      color: AppColors.primary,
      onRefresh: onRefresh,
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(16, 14, 16, 32),
        children: children,
      ),
    );
  }
}

class _FilterChips extends StatelessWidget {
  const _FilterChips({
    required this.selected,
    required this.unread,
    required this.onSelected,
  });

  final _Filter selected;
  final int unread;
  final ValueChanged<_Filter> onSelected;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    String label(_Filter f) => switch (f) {
          _Filter.all => l10n.all,
          _Filter.unread => unread > 0 ? l10n.unread(unread) : l10n.unread2,
          _Filter.trips => l10n.trips,
          _Filter.vehicles => l10n.vehicles,
          _Filter.system => l10n.system,
        };
    return SingleChildScrollView(
      scrollDirection: Axis.horizontal,
      child: Row(
        children: [
          for (final f in _Filter.values) ...[
            _Chip(
              label: label(f),
              selected: f == selected,
              onTap: () => onSelected(f),
            ),
            const SizedBox(width: 8),
          ],
        ],
      ),
    );
  }
}

class _Chip extends StatelessWidget {
  const _Chip({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      button: true,
      selected: selected,
      child: Material(
        color: selected ? context.sg.textPrimary : context.sg.card,
        shape: StadiumBorder(
          side: BorderSide(
            color: selected ? context.sg.textPrimary : context.sg.border,
          ),
        ),
        child: InkWell(
          customBorder: const StadiumBorder(),
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 36),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 8),
              child: Text(
                label,
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: FontWeight.w600,
                  color: selected ? context.sg.card : context.sg.textSecondary,
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _AlertsBanner extends StatelessWidget {
  const _AlertsBanner({
    required this.title,
    required this.body,
    required this.onView,
  });

  final String title;
  final String? body;
  final Future<void> Function() onView;

  static const _red = Color(0xFFD92D20);

  @override
  Widget build(BuildContext context) {
    return Container(
      key: const ValueKey('nc-alerts-banner'),
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: _red.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: _red.withValues(alpha: 0.35)),
      ),
      child: Row(
        children: [
          Container(
            width: 36,
            height: 36,
            decoration: BoxDecoration(
              color: _red.withValues(alpha: 0.14),
              borderRadius: BorderRadius.circular(10),
            ),
            child: const Icon(Icons.sos_rounded, color: _red, size: 20),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  title,
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                    color: context.sg.textPrimary,
                  ),
                ),
                if (body != null) ...[
                  const SizedBox(height: 2),
                  Text(
                    body!,
                    style: TextStyle(
                      fontSize: 12,
                      color: context.sg.textSecondary,
                    ),
                  ),
                ],
              ],
            ),
          ),
          const SizedBox(width: 8),
          FilledButton(
            onPressed: onView,
            style: FilledButton.styleFrom(
              backgroundColor: _red,
              minimumSize: const Size(44, 40),
              padding: const EdgeInsets.symmetric(horizontal: 12),
              textStyle: const TextStyle(
                fontSize: 12,
                fontWeight: FontWeight.w700,
              ),
            ),
            child: Text(context.l10n.ncViewAlerts),
          ),
        ],
      ),
    );
  }
}

class _SectionLabel extends StatelessWidget {
  const _SectionLabel({required this.label, this.trailing});

  final String label;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: ConstrainedBox(
        constraints: const BoxConstraints(minHeight: 32),
        child: Row(
          children: [
            Expanded(
              child: Text(
                label.toUpperCase(),
                style: TextStyle(
                  fontSize: 11,
                  fontWeight: FontWeight.w700,
                  letterSpacing: 0.9,
                  color: context.sg.textMuted,
                ),
              ),
            ),
            if (trailing != null) trailing!,
          ],
        ),
      ),
    );
  }
}

class _SectionCard extends StatelessWidget {
  const _SectionCard({required this.rows, required this.archived});

  final List<NotificationFeedItem> rows;
  final bool archived;

  @override
  Widget build(BuildContext context) {
    return Container(
      clipBehavior: Clip.antiAlias,
      decoration: BoxDecoration(
        color: context.sg.card,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: context.sg.border),
      ),
      child: Column(
        children: [
          for (var i = 0; i < rows.length; i++) ...[
            if (i > 0) Divider(height: 1, color: context.sg.divider),
            _FeedRow(item: rows[i], archived: archived),
          ],
        ],
      ),
    );
  }
}

// ── Row ─────────────────────────────────────────────────────────────────

class _RowStyle {
  const _RowStyle(this.icon, this.color);
  final IconData icon;
  final Color color;
}

const _critical = Color(0xFFD92D20);
const _warning = Color(0xFFB54708);
const _info = Color(0xFF175CD3);
const _success = Color(0xFF067647);

_RowStyle _styleFor(NotificationFeedItem item) {
  final n = item.lead;
  switch (n.severity) {
    case NotificationSeverity.critical:
      final type = n.type.toLowerCase();
      return _RowStyle(
        type.contains('sos') ? Icons.sos_rounded : Icons.wifi_off_rounded,
        _critical,
      );
    case NotificationSeverity.warning:
      return const _RowStyle(Icons.warning_amber_rounded, _warning);
    case NotificationSeverity.info:
      break;
  }
  if (n.isIgnitionEvent) {
    return const _RowStyle(Icons.power_settings_new_rounded, _info);
  }
  final t = n.type.toLowerCase();
  final c = n.category.toLowerCase();
  final text = '${n.title} ${n.message}'.toLowerCase();
  if (t.contains('cancel')) {
    return const _RowStyle(Icons.cancel_outlined, _critical);
  }
  if (c.contains('inspection')) {
    return const _RowStyle(Icons.fact_check_outlined, _warning);
  }
  if (text.contains('maintenance') || text.contains('service due')) {
    return const _RowStyle(Icons.build_outlined, _warning);
  }
  if (text.contains('licen') ||
      text.contains('document') ||
      text.contains('expir')) {
    return const _RowStyle(Icons.description_outlined, _warning);
  }
  if (c.contains('fuel')) {
    return const _RowStyle(Icons.local_gas_station_outlined, _info);
  }
  if (c.contains('earning') || t.contains('payment')) {
    return const _RowStyle(Icons.payments_outlined, _success);
  }
  if (kindOf(n) == NotificationKind.trip) {
    return const _RowStyle(Icons.route_outlined, _success);
  }
  if (kindOf(n) == NotificationKind.vehicle) {
    return const _RowStyle(Icons.directions_car_outlined, _info);
  }
  return const _RowStyle(Icons.notifications_outlined, AppColors.primary);
}

class _FeedRow extends ConsumerWidget {
  const _FeedRow({required this.item, required this.archived});

  final NotificationFeedItem item;
  final bool archived;

  String _title(BuildContext context) {
    final n = item.lead;
    if (item.isGroup && n.isIgnitionEvent) {
      final seq = item.ignitionSequence.map((on) => on ? 'ON' : 'OFF').toList();
      final shown =
          seq.length > 4 ? '${seq.first} → … → ${seq.last}' : seq.join(' → ');
      final vehicle = n.vehicleLabel;
      final head = context.l10n.ncIgnition(shown);
      return vehicle == null ? head : '$head · $vehicle';
    }
    return n.title.isNotEmpty ? n.title : n.message;
  }

  String? _subtitle(BuildContext context) {
    final n = item.lead;
    if (item.isGroup) {
      final hm = DateFormat('HH:mm');
      final span =
          '${hm.format(item.earliestAt.toLocal())} – ${hm.format(item.latestAt.toLocal())}';
      return context.l10n.ncEventsGrouped(item.members.length, span);
    }
    if (n.title.isNotEmpty && n.message.isNotEmpty) return n.message;
    return null;
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final n = item.lead;
    final unread = !item.isRead && !archived;
    final style = _styleFor(item);
    final subtitle = _subtitle(context);

    Future<void> open() async {
      if (unread) {
        await ref.read(notificationsActionsProvider).markIdsRead(item.allIds);
      }
      final session = ref.read(authRepositoryProvider).session;
      final forDriver = session != null &&
          (session.isDriverOnly || session.authMode == AuthMode.driver);
      final route = NotificationDeepLink.fromNotification(
        n,
        forDriver: forDriver,
      );
      // `/notifications` is this screen — nothing to open.
      if (route != null && route != '/notifications' && context.mounted) {
        unawaited(context.push(route));
      }
    }

    return Material(
      color: Colors.transparent,
      child: InkWell(
        onTap: open,
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 13),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Container(
                width: 36,
                height: 36,
                decoration: BoxDecoration(
                  color: style.color.withValues(alpha: 0.12),
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Icon(style.icon, color: style.color, size: 18),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Flexible(
                          child: Text(
                            _title(context),
                            maxLines: 2,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 14,
                              fontWeight:
                                  unread ? FontWeight.w700 : FontWeight.w500,
                              color: unread
                                  ? context.sg.textPrimary
                                  : context.sg.textSecondary,
                            ),
                          ),
                        ),
                        if (n.isAlertType) ...[
                          const SizedBox(width: 8),
                          _SeverityPill(severity: n.severity),
                        ],
                      ],
                    ),
                    if (subtitle != null) ...[
                      const SizedBox(height: 3),
                      Text(
                        subtitle,
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          fontSize: 12,
                          color: context.sg.textSecondary,
                        ),
                      ),
                    ],
                    const SizedBox(height: 5),
                    Text(
                      formatRelativeTime(
                        item.latestAt,
                        l10n: l10nOf(context),
                      ),
                      style: TextStyle(
                        fontSize: 11,
                        color: context.sg.textMuted,
                      ),
                    ),
                  ],
                ),
              ),
              if (unread)
                Container(
                  width: 8,
                  height: 8,
                  margin: const EdgeInsetsDirectional.only(start: 8, top: 6),
                  decoration: BoxDecoration(
                    color: n.isAlertType ? _critical : AppColors.primary,
                    shape: BoxShape.circle,
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

class _SeverityPill extends StatelessWidget {
  const _SeverityPill({required this.severity});

  final NotificationSeverity severity;

  @override
  Widget build(BuildContext context) {
    final critical = severity == NotificationSeverity.critical;
    final color = critical ? _critical : _warning;
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.12),
        borderRadius: BorderRadius.circular(6),
      ),
      child: Text(
        critical ? context.l10n.ncCritical : context.l10n.ncWarning,
        style: TextStyle(
          fontSize: 10,
          fontWeight: FontWeight.w700,
          letterSpacing: 0.4,
          color: color,
        ),
      ),
    );
  }
}
