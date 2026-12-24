import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../auth/data/auth_repository.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../notifications/presentation/notifications_notifier.dart';
import '../../notifications/presentation/widgets/notification_center_tabs.dart';
import 'alerts_notifier.dart';
import 'widgets/alert_empty_state.dart';
import 'widgets/alert_error_state.dart';
import 'widgets/alert_loading_state.dart';
import 'widgets/alert_severity_filters.dart';
import 'widgets/alert_status_tabs.dart';
import 'widgets/fleet_alert_card.dart';
import 'widgets/fleet_alerts_colors.dart';
import 'widgets/fleet_alerts_header.dart';

import '../domain/alert_display.dart';
import '../../../core/l10n/l10n.dart';

export 'widgets/incident_detail_sheet.dart' show AlertDetailScreen;

class AlertsScreen extends ConsumerStatefulWidget {
  const AlertsScreen({super.key, this.vehicleId});

  /// Optional deep-link / vehicle-detail entry filter.
  final int? vehicleId;

  @override
  ConsumerState<AlertsScreen> createState() => _AlertsScreenState();
}

class _AlertsScreenState extends ConsumerState<AlertsScreen> {
  bool _refreshing = false;
  bool _appliedVehicleFilter = false;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_appliedVehicleFilter) return;
    final id = widget.vehicleId;
    if (id == null) return;
    _appliedVehicleFilter = true;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      unawaited(ref.read(alertsProvider.notifier).setVehicleFilter(id));
    });
  }

  Future<void> _refresh() async {
    setState(() => _refreshing = true);
    try {
      await ref.read(alertsProvider.notifier).refresh();
    } finally {
      if (mounted) setState(() => _refreshing = false);
    }
  }

  void _openAlert(int id) {
    unawaited(context.push('/alerts/$id'));
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(alertsProvider);
    final session = ref.watch(fleetSessionProvider);
    final hub = ref.watch(fleetHubProvider).valueOrNull;
    final unread = ref.watch(unreadNotificationsCountProvider).valueOrNull ?? 0;
    final company = session?.companyName?.trim().isNotEmpty == true
        ? session!.companyName!.trim()
        : 'Sheikh Travel';
    final vehicleCount = hub?.kpis.totalVehicles ?? hub?.locations.length ?? 0;

    // No nested Scaffold — AppShell already provides bottom navigation.
    return ColoredBox(
      color: FleetAlertsColors.of(context).bg,
      child: SafeArea(
        bottom: false,
        child: Column(
          children: [
            FleetAlertsHeader(
              companyName: company,
              vehicleCount: vehicleCount,
              unreadNotifications: unread,
              onBell: () => context.push('/notifications'),
            ),
            // Notification Center switch: alerts (act on) | notifications
            // (read). `from=alerts` lets the Notifications side come back here.
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 10),
              child: NotificationCenterTabs(
                onDark: false,
                selected: NotificationCenterTab.alerts,
                alertsCount: async.valueOrNull?.openAlertsCount ?? 0,
                notificationsCount: ref
                        .watch(notificationFeedProvider)
                        .valueOrNull
                        ?.unreadCount ??
                    unread,
                onSelected: (tab) {
                  if (tab == NotificationCenterTab.notifications) {
                    unawaited(context.push('/notifications?from=alerts'));
                  }
                },
              ),
            ),
            Expanded(
              child: async.when(
                skipLoadingOnReload: true,
                skipLoadingOnRefresh: true,
                loading: () => const AlertLoadingState(),
                error: (err, __) => AlertErrorState(
                  error: err,
                  onRetry: _refresh,
                  retrying: _refreshing,
                ),
                data: (state) => _AlertsBody(
                  state: state,
                  refreshing: _refreshing,
                  onRefresh: _refresh,
                  onStatusTab: (tab) =>
                      ref.read(alertsProvider.notifier).setStatusTab(tab),
                  onToggleSeverity: (sev) => ref
                      .read(alertsProvider.notifier)
                      .toggleSeverityFilter(sev),
                  onClearFilters: () =>
                      ref.read(alertsProvider.notifier).clearSeverityFilters(),
                  onOpen: _openAlert,
                  onLoadMore: () =>
                      ref.read(alertsProvider.notifier).loadMore(),
                  onDatePreset: (preset) =>
                      ref.read(alertsProvider.notifier).setDatePreset(preset),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _AlertsBody extends StatelessWidget {
  const _AlertsBody({
    required this.state,
    required this.refreshing,
    required this.onRefresh,
    required this.onStatusTab,
    required this.onToggleSeverity,
    required this.onClearFilters,
    required this.onOpen,
    required this.onLoadMore,
    required this.onDatePreset,
  });

  final AlertsState state;
  final bool refreshing;
  final Future<void> Function() onRefresh;
  final ValueChanged<FleetAlertStatusTab> onStatusTab;
  final ValueChanged<AlertDisplaySeverity> onToggleSeverity;
  final VoidCallback onClearFilters;
  final ValueChanged<int> onOpen;
  final VoidCallback onLoadMore;
  final ValueChanged<String> onDatePreset;

  @override
  Widget build(BuildContext context) {
    final summary = state.tabSeveritySummary;
    final visible = state.visibleIncidents;
    final isResolvedTab = state.statusTab == FleetAlertStatusTab.resolved;
    final filtered = state.hasSeverityFilters;
    // Counts describe what is loaded for the open tab, not the fleet's whole
    // history: the feed is fetched per status, per date window, one page at a
    // time. "50+" says plainly that more pages remain.
    final loaded = state.statusScopedIncidents.length;
    final countLabel = state.hasMore ? '$loaded+' : '$loaded';
    final activeCount =
        state.statusTab == FleetAlertStatusTab.active ? countLabel : null;
    final resolvedCount =
        state.statusTab == FleetAlertStatusTab.resolved ? countLabel : null;
    // Active tab: what still needs someone first, acknowledged below it.
    final split = splitByAcknowledged<AlertIncident>(
      visible,
      (i) => i.isAcknowledged,
    );
    final rows = <Object>[
      if (isResolvedTab)
        ...visible
      else ...[
        if (split.needs.isNotEmpty)
          '${context.l10n.needsAttention} · ${split.needs.length}',
        ...split.needs,
        if (split.done.isNotEmpty)
          '${context.l10n.alAcknowledged} · ${split.done.length}',
        ...split.done,
      ],
    ];

    return Column(
      children: [
        AlertStatusTabs(
          selected: state.statusTab,
          activeCount: activeCount,
          resolvedCount: resolvedCount,
          scopeLabel: alertDateScopeLabel(state.datePreset),
          datePreset: state.datePreset,
          onDatePresetChanged: onDatePreset,
          onChanged: onStatusTab,
        ),
        AlertSeverityFilters(
          selected: state.severityFilters,
          criticalCount: summary.critical,
          warningCount: summary.warning,
          infoCount: summary.info,
          onToggle: onToggleSeverity,
        ),
        const SizedBox(height: 10),
        Expanded(
          child: RefreshIndicator(
            color: FleetAlertsColors.of(context).teal,
            onRefresh: onRefresh,
            child: refreshing && visible.isEmpty
                ? const AlertLoadingState(showChrome: false)
                : visible.isEmpty
                    ? ListView(
                        physics: const AlwaysScrollableScrollPhysics(),
                        children: [
                          SizedBox(
                            height: MediaQuery.sizeOf(context).height * 0.55,
                            child: AlertEmptyState(
                              kind: filtered
                                  ? AlertEmptyKind.filtered
                                  : (isResolvedTab
                                      ? AlertEmptyKind.resolvedEmpty
                                      : AlertEmptyKind.allClear),
                              selectedFilters: state.severityFilters,
                              onClearFilters: filtered ? onClearFilters : null,
                            ),
                          ),
                        ],
                      )
                    : Stack(
                        children: [
                          const Positioned(
                            left: 0,
                            right: 0,
                            bottom: 0,
                            height: 96,
                            child: IgnorePointer(
                              child: _SoftTruckBackdrop(),
                            ),
                          ),
                          NotificationListener<ScrollNotification>(
                            onNotification: (n) {
                              if (n.metrics.pixels >=
                                  n.metrics.maxScrollExtent - 200) {
                                onLoadMore();
                              }
                              return false;
                            },
                            child: ListView.builder(
                              physics: const AlwaysScrollableScrollPhysics(),
                              padding:
                                  const EdgeInsets.fromLTRB(16, 4, 16, 100),
                              itemCount: rows.length,
                              itemBuilder: (context, i) {
                                final row = rows[i];
                                if (row is String) {
                                  return _SectionHeader(label: row);
                                }
                                final inc = row as AlertIncident;
                                return FleetAlertCard(
                                  incident: inc,
                                  showAsResolved: isResolvedTab,
                                  onTap: () => onOpen(inc.primary.id),
                                );
                              },
                            ),
                          ),
                        ],
                      ),
          ),
        ),
      ],
    );
  }
}

/// Splits [items] into those still waiting for acknowledgement and those
/// already acknowledged, keeping each group's order.
({List<T> needs, List<T> done}) splitByAcknowledged<T>(
  List<T> items,
  bool Function(T) isAcknowledged,
) {
  final needs = <T>[];
  final done = <T>[];
  for (final i in items) {
    (isAcknowledged(i) ? done : needs).add(i);
  }
  return (needs: needs, done: done);
}

class _SectionHeader extends StatelessWidget {
  const _SectionHeader({required this.label});
  final String label;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(2, 8, 2, 8),
      child: Text(
        label.toUpperCase(),
        style: TextStyle(
          fontSize: 11,
          fontWeight: FontWeight.w700,
          letterSpacing: 0.9,
          color: FleetAlertsColors.of(context).secondary,
        ),
      ),
    );
  }
}

/// Soft teal truck + horizon at list bottom (Image B atmospheric cue).
class _SoftTruckBackdrop extends StatelessWidget {
  const _SoftTruckBackdrop();

  @override
  Widget build(BuildContext context) {
    return CustomPaint(
      painter: _SoftTruckPainter(FleetAlertsColors.of(context)),
      child: const SizedBox.expand(),
    );
  }
}

class _SoftTruckPainter extends CustomPainter {
  _SoftTruckPainter(this.colors);

  final FleetAlertsColors colors;

  @override
  void paint(Canvas canvas, Size size) {
    final wash = Paint()
      ..shader = LinearGradient(
        begin: Alignment.topCenter,
        end: Alignment.bottomCenter,
        colors: [
          colors.bg.withValues(alpha: 0),
          colors.bg.withValues(alpha: 0.92),
        ],
      ).createShader(Offset.zero & size);
    canvas.drawRect(Offset.zero & size, wash);

    final ground = Paint()..color = colors.mutedFill;
    final path = Path()
      ..moveTo(0, size.height * 0.55)
      ..quadraticBezierTo(
        size.width * 0.5,
        size.height * 0.22,
        size.width,
        size.height * 0.55,
      )
      ..lineTo(size.width, size.height)
      ..lineTo(0, size.height)
      ..close();
    canvas.drawPath(path, ground);

    final accent = colors.teal.withValues(alpha: 0.55);
    final tree = Paint()..color = accent;
    void drawTree(double x, double h) {
      final top = size.height - h - 18;
      canvas.drawPath(
        Path()
          ..moveTo(x, top)
          ..lineTo(x + 8, top + h * 0.55)
          ..lineTo(x - 8, top + h * 0.55)
          ..close(),
        tree,
      );
    }

    drawTree(size.width * 0.16, 26);
    drawTree(size.width * 0.84, 22);

    final truck = Paint()..color = accent;
    final ty = size.height * 0.48;
    final tx = size.width * 0.40;
    canvas.drawRRect(
      RRect.fromRectAndRadius(
        Rect.fromLTWH(tx, ty, 42, 16),
        const Radius.circular(3),
      ),
      truck,
    );
    canvas.drawRRect(
      RRect.fromRectAndRadius(
        Rect.fromLTWH(tx + 32, ty + 4, 16, 12),
        const Radius.circular(2),
      ),
      truck,
    );
    canvas.drawCircle(Offset(tx + 10, ty + 18), 4, truck);
    canvas.drawCircle(Offset(tx + 34, ty + 18), 4, truck);

    final pin = Paint()..color = accent;
    canvas.drawCircle(Offset(tx + 22, ty - 10), 5, pin);
  }

  @override
  bool shouldRepaint(covariant _SoftTruckPainter oldDelegate) =>
      oldDelegate.colors != colors;
}
