import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../notifications/presentation/notifications_notifier.dart';
import '../domain/fleet_display.dart';
import '../domain/gps_freshness.dart';
import 'fleet_hub_notifier.dart';
import 'fleet_vehicle_filters.dart';
import 'platform_company_filter.dart';
import 'widgets/fleet_hub_status_row.dart';
import 'widgets/fleet_vehicle_filter_sheet.dart';
import 'widgets/fleet_vehicle_tile.dart';
import 'widgets/live_status_dot.dart';
import '../../../core/l10n/l10n.dart';

/// Fleet hub — Figma "01 · Fleet — Vehicles".
///
/// Header (title, company, bell, assignments, map) → live tracking pill →
/// status chips → critical-alerts banner → search + filter → count + sort →
/// vehicle cards. Pull down (or tap the live pill) to refresh.
class FleetHubScreen extends ConsumerWidget {
  const FleetHubScreen({super.key});

  static FleetStatusFilterOption? _statusFromQuery(String? raw) {
    switch ((raw ?? '').toLowerCase().trim()) {
      case 'moving':
        return FleetStatusFilterOption.moving;
      case 'idle':
        return FleetStatusFilterOption.idle;
      case 'offline':
        return FleetStatusFilterOption.offline;
      case 'parked':
        return FleetStatusFilterOption.parked;
      case 'online':
        return FleetStatusFilterOption.online;
      default:
        return null;
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(fleetHubProvider);
    final statusQ = GoRouterState.of(context).uri.queryParameters['status'];
    final deepLinkStatus = _statusFromQuery(statusQ);
    if (deepLinkStatus != null) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (!context.mounted) return;
        final hub = ref.read(fleetHubProvider).valueOrNull;
        if (hub == null) return; // wait for data; retried on the next build
        if (hub.filters.status != deepLinkStatus) {
          ref.read(fleetHubProvider.notifier).applyStatusFilter(deepLinkStatus);
        }
        // Consume the deep-link query so it applies once. Otherwise every
        // rebuild re-applied it and the user could never clear the filter.
        final uri = GoRouterState.of(context).uri;
        if (uri.queryParameters.containsKey('status')) {
          context.replace(uri.path);
        }
      });
    }

    final session = ref.watch(fleetSessionProvider);
    final crossTenant = session?.canCrossTenantVehicles == true;
    final unread = ref.watch(unreadNotificationsCountProvider).valueOrNull ?? 0;
    final l10n = context.l10n;

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        backgroundColor: context.sg.surface,
        surfaceTintColor: Colors.transparent,
        scrolledUnderElevation: 0,
        toolbarHeight: 68,
        centerTitle: false,
        titleSpacing: 20,
        title: _HubTitle(
          title: session?.isGpsOperator == true ? l10n.vehicles : l10n.fleet,
          crossTenant: crossTenant,
          companyName: session?.companyName,
          onCompanyTap:
              crossTenant ? () => showCompanyFilterSheet(context, ref) : null,
        ),
        actions: [
          _CircleAction(
            tooltip: l10n.flNotifications,
            onTap: () => context.push('/notifications'),
            child: SgNotificationBellIcon(
              unreadCount: unread,
              iconColor: context.sg.textPrimary,
            ),
          ),
          if (session?.canSeeFleetAssignments == true)
            _CircleAction(
              tooltip: l10n.assignments,
              onTap: () => context.push('/fleet/assignments'),
              child: Icon(Icons.event_available_outlined,
                  size: 20, color: context.sg.textPrimary),
            ),
          _CircleAction(
            tooltip: l10n.liveMap2,
            onTap: () => context.push('/fleet/map'),
            child: Icon(Icons.map_outlined,
                size: 20, color: context.sg.textPrimary),
          ),
          const SizedBox(width: 12),
        ],
      ),
      body: async.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => SgErrorView(
          message: ErrorHandler.message(e),
          onRetry: () => ref.read(fleetHubProvider.notifier).refresh(),
        ),
        data: (hub) {
          final visible = hub.visible;
          final narrowed =
              !hub.filters.isDefault || hub.search.trim().isNotEmpty;
          return RefreshIndicator(
            color: context.sg.brand,
            onRefresh: () => ref.read(fleetHubProvider.notifier).refresh(),
            child: CustomScrollView(
              slivers: [
                SliverToBoxAdapter(
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(16, 4, 16, 10),
                    child: _LiveTrackingPill(
                      hub: hub,
                      onTap: () =>
                          ref.read(fleetHubProvider.notifier).refresh(),
                    ),
                  ),
                ),
                SliverToBoxAdapter(
                  child: FleetHubStatusRow(
                    kpis: hub.kpis,
                    selected: hub.statusFilter,
                    onSelect: (s) =>
                        ref.read(fleetHubProvider.notifier).setStatusFilter(s),
                  ),
                ),
                if (hub.ops.complianceAlerts > 0)
                  SliverToBoxAdapter(
                    child: Padding(
                      padding: const EdgeInsets.fromLTRB(16, 10, 16, 0),
                      child: _CriticalAlertsBanner(
                        count: hub.ops.complianceAlerts,
                        onTap: () => context.push('/alerts'),
                      ),
                    ),
                  ),
                SliverToBoxAdapter(
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
                    child: Row(
                      children: [
                        Expanded(
                          child: SgSearchField(
                            hintText: l10n.flSearchHint,
                            initialQuery: hub.search,
                            onChanged: (v) => ref
                                .read(fleetHubProvider.notifier)
                                .setSearch(v),
                          ),
                        ),
                        const SizedBox(width: 8),
                        _FilterButton(
                          count: hub.filters.activeCount,
                          onTap: () async {
                            final next = await showFleetVehicleFilterSheet(
                              context,
                              initial: hub.filters,
                            );
                            if (next == null) return;
                            ref
                                .read(fleetHubProvider.notifier)
                                .setFilters(next);
                          },
                        ),
                      ],
                    ),
                  ),
                ),
                if (hub.liveFeedWarning != null)
                  SliverToBoxAdapter(
                    child: _InlineNotice(
                      icon: Icons.warning_amber_rounded,
                      color: context.sg.ink(const Color(0xFFB45309)),
                      tint: const Color(0xFFF59E0B),
                      text: hub.liveFeedWarning!,
                    ),
                  ),
                if (hub.loadError != null)
                  SliverToBoxAdapter(
                    child: _InlineNotice(
                      icon: switch (
                          ErrorHandler.classifyMessage(hub.loadError)) {
                        ApiErrorKind.unauthorized => Icons.lock_clock_outlined,
                        ApiErrorKind.forbidden => Icons.lock_outline_rounded,
                        _ => Icons.cloud_off_outlined,
                      },
                      color: context.sg.danger,
                      tint: context.sg.danger,
                      text: hub.loadError!,
                      actionLabel: l10n.retry,
                      onAction: () =>
                          ref.read(fleetHubProvider.notifier).refresh(),
                    ),
                  ),
                SliverToBoxAdapter(
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(18, 8, 8, 4),
                    child: Row(
                      children: [
                        Expanded(
                          child: Text(
                            narrowed
                                ? l10n.flVehiclesFiltered(
                                    visible.length, hub.locations.length)
                                : l10n.flVehiclesCount(hub.locations.length),
                            style: TextStyle(
                              fontSize: 11,
                              fontWeight: FontWeight.w700,
                              letterSpacing: 1,
                              color: context.sg.textMuted,
                            ),
                          ),
                        ),
                        if (hub.filters.activeCount > 0)
                          TextButton(
                            onPressed: () => ref
                                .read(fleetHubProvider.notifier)
                                .clearFilters(),
                            style: TextButton.styleFrom(
                              foregroundColor: context.sg.danger,
                              visualDensity: VisualDensity.compact,
                            ),
                            child: Text(
                              l10n.clearAll,
                              style: const TextStyle(
                                fontSize: 12,
                                fontWeight: FontWeight.w700,
                              ),
                            ),
                          ),
                        TextButton.icon(
                          onPressed: () async {
                            final next = await _showSortSheet(
                              context,
                              current: hub.sort,
                            );
                            if (next == null) return;
                            ref.read(fleetHubProvider.notifier).setSort(next);
                          },
                          iconAlignment: IconAlignment.end,
                          icon: const Icon(Icons.expand_more_rounded, size: 16),
                          label: Text(
                            l10n.flSortLabel(_sortName(l10n, hub.sort)),
                            style: const TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w700,
                            ),
                          ),
                          style: TextButton.styleFrom(
                            foregroundColor: context.sg.brand,
                            visualDensity: VisualDensity.compact,
                          ),
                        ),
                      ],
                    ),
                  ),
                ),
                if (visible.isEmpty)
                  _EmptyVehiclesSliver(
                    hasFilters: narrowed,
                    loadFailed: hub.loadError != null,
                    loadError: hub.loadError,
                    onClearFilters: hub.filters.activeCount > 0
                        ? () =>
                            ref.read(fleetHubProvider.notifier).clearFilters()
                        : null,
                  )
                else
                  SliverPadding(
                    // Bottom room so the floating AI button never covers the
                    // last card's buttons.
                    padding: const EdgeInsets.fromLTRB(16, 4, 16, 112),
                    sliver: SliverList.builder(
                      itemCount: visible.length,
                      itemBuilder: (_, i) => FleetVehicleTile(
                        key: ValueKey(visible[i].vehicleId),
                        vehicle: visible[i],
                      ),
                    ),
                  ),
              ],
            ),
          );
        },
      ),
    );
  }
}

String _sortName(AppLocalizations l10n, FleetSortOption o) => switch (o) {
      FleetSortOption.status => l10n.status,
      FleetSortOption.name => l10n.flSortName,
      FleetSortOption.lastUpdate => l10n.lastUpdate,
      FleetSortOption.speed => l10n.speed,
    };

Future<FleetSortOption?> _showSortSheet(
  BuildContext context, {
  required FleetSortOption current,
}) {
  return showModalBottomSheet<FleetSortOption>(
    context: context,
    showDragHandle: true,
    backgroundColor: context.sg.card,
    builder: (ctx) => SafeArea(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(20, 0, 20, 8),
            child: Text(
              ctx.l10n.flSortTitle,
              style: TextStyle(
                fontSize: 16,
                fontWeight: FontWeight.w800,
                color: ctx.sg.textPrimary,
              ),
            ),
          ),
          for (final o in FleetSortOption.values)
            ListTile(
              leading: Icon(
                o == current
                    ? Icons.radio_button_checked_rounded
                    : Icons.radio_button_off_rounded,
                color: context.sg.brand,
              ),
              title: Text(_sortName(ctx.l10n, o)),
              onTap: () => Navigator.pop(ctx, o),
            ),
          const SizedBox(height: 8),
        ],
      ),
    ),
  );
}

class _HubTitle extends StatelessWidget {
  const _HubTitle({
    required this.title,
    required this.crossTenant,
    this.companyName,
    this.onCompanyTap,
  });

  final String title;
  final bool crossTenant;
  final String? companyName;
  final VoidCallback? onCompanyTap;

  @override
  Widget build(BuildContext context) {
    final sg = context.sg;
    return Column(
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          title,
          style: TextStyle(
            fontSize: 24,
            fontWeight: FontWeight.w800,
            color: sg.textPrimary,
          ),
        ),
        if (crossTenant)
          _CompanySubtitle(onTap: onCompanyTap)
        else if ((companyName ?? '').trim().isNotEmpty)
          Text(
            companyName!.trim(),
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 12.5,
              fontWeight: FontWeight.w500,
              color: sg.textSecondary,
            ),
          ),
      ],
    );
  }
}

/// "All Companies ▾" under the title — Platform Super Admin only.
class _CompanySubtitle extends ConsumerWidget {
  const _CompanySubtitle({this.onTap});
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final selectedId = ref.watch(platformCompanyFilterProvider);
    final companies = ref.watch(adminCompaniesProvider).valueOrNull ?? const [];
    var label = context.l10n.allCompanies;
    if (selectedId != null) {
      final match = companies.where((c) => c.id == selectedId).toList();
      label = match.isEmpty ? 'Company #$selectedId' : match.first.name;
    }
    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(6),
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 2),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(Icons.apartment_rounded,
                size: 14, color: context.sg.textSecondary),
            const SizedBox(width: 4),
            Flexible(
              child: Text(
                label,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontSize: 12.5,
                  fontWeight: FontWeight.w600,
                  color: context.sg.textSecondary,
                ),
              ),
            ),
            Icon(Icons.keyboard_arrow_down_rounded,
                size: 16, color: context.sg.textSecondary),
          ],
        ),
      ),
    );
  }
}

class _CircleAction extends StatelessWidget {
  const _CircleAction({
    required this.tooltip,
    required this.onTap,
    required this.child,
  });

  final String tooltip;
  final VoidCallback onTap;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(left: 8),
      child: Tooltip(
        message: tooltip,
        child: Material(
          color: context.sg.card,
          shape: CircleBorder(side: BorderSide(color: context.sg.border)),
          child: InkWell(
            customBorder: const CircleBorder(),
            onTap: onTap,
            child: SizedBox(
              width: 38,
              height: 38,
              child: Center(child: child),
            ),
          ),
        ),
      ),
    );
  }
}

/// "● Live tracking active · 1 of 4 vehicles online · GPS 18m ago  [LIVE]".
/// Tap refreshes the roster.
class _LiveTrackingPill extends ConsumerWidget {
  const _LiveTrackingPill({required this.hub, required this.onTap});

  final FleetHubState hub;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final now = ref.watch(fleetClockProvider).valueOrNull ?? DateTime.now();
    final l10n = context.l10n;
    final sg = context.sg;
    final online = hub.kpis.online;
    final total = hub.locations.isNotEmpty
        ? hub.locations.length
        : hub.kpis.totalVehicles;
    final connected = hub.realtimeStatus == 'connected';
    final hasLive = online > 0;

    final title = !hasLive
        ? l10n.noLiveVehicles
        : connected
            ? l10n.flLiveTrackingActive
            : l10n.flLiveReconnecting;
    final parts = <String>[
      hasLive
          ? l10n.flOnlineOfTotal(online, total)
          : l10n.noVehiclesCurrentlyReporting,
      if (hub.lastGpsAt != null)
        'GPS ${formatRelativeAge(hub.lastGpsAt, now: now)}',
      if (hub.lastFleetRefreshAt != null)
        l10n.flSynced(formatRelativeAge(hub.lastFleetRefreshAt, now: now)),
    ];

    final badgeColor =
        sg.ink(connected ? const Color(0xFF0E9F5B) : const Color(0xFFB45309));
    final badgeBg = sg.on(
      connected ? const Color(0xFFE7F7EE) : const Color(0xFFFEF4E6),
      badgeColor.withValues(alpha: 0.14),
    );

    return Material(
      color: sg.card,
      borderRadius: BorderRadius.circular(AppRadii.md + 2),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(AppRadii.md + 2),
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 11),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(AppRadii.md + 2),
            border: Border.all(color: sg.border),
          ),
          child: Row(
            children: [
              LiveStatusDot(
                state: hasLive ? LiveDotState.online : LiveDotState.noGps,
                pulse: hasLive && connected,
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      title,
                      style: TextStyle(
                        fontSize: 13,
                        fontWeight: FontWeight.w700,
                        color: sg.textPrimary,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      parts.join(' · '),
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 11,
                        fontWeight: FontWeight.w500,
                        color: sg.textSecondary,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(width: 8),
              if (hub.isRefreshing)
                SizedBox(
                  width: 16,
                  height: 16,
                  child: CircularProgressIndicator(
                    strokeWidth: 2,
                    color: context.sg.brand,
                  ),
                )
              else
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                  decoration: BoxDecoration(
                    color: badgeBg,
                    borderRadius: BorderRadius.circular(8),
                  ),
                  child: Text(
                    connected ? l10n.flBadgeLive : l10n.flBadgeSync,
                    style: TextStyle(
                      fontSize: 10,
                      fontWeight: FontWeight.w800,
                      letterSpacing: 0.8,
                      color: badgeColor,
                    ),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

class _CriticalAlertsBanner extends StatelessWidget {
  const _CriticalAlertsBanner({required this.count, required this.onTap});

  final int count;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final fg = context.sg.ink(const Color(0xFFB42318));
    return Material(
      color: context.sg.danger.withValues(alpha: 0.09),
      borderRadius: BorderRadius.circular(AppRadii.md),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(AppRadii.md),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
          child: Row(
            children: [
              Icon(Icons.warning_amber_rounded,
                  size: 18, color: context.sg.danger),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  context.l10n.flCriticalAlertsNeedAttention(count),
                  style: TextStyle(
                    fontSize: 12.5,
                    fontWeight: FontWeight.w700,
                    color: fg,
                  ),
                ),
              ),
              Text(
                context.l10n.flView,
                style: TextStyle(
                  fontSize: 12.5,
                  fontWeight: FontWeight.w800,
                  color: context.sg.danger,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _FilterButton extends StatelessWidget {
  const _FilterButton({required this.count, required this.onTap});

  final int count;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final active = count > 0;
    final sg = context.sg;
    return Tooltip(
      message: active ? context.l10n.filter3(count) : context.l10n.filter,
      child: Material(
        color: active ? context.sg.brand.withValues(alpha: 0.08) : sg.card,
        borderRadius: BorderRadius.circular(AppRadii.md),
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(AppRadii.md),
          child: Container(
            width: 46,
            height: 46,
            decoration: BoxDecoration(
              borderRadius: BorderRadius.circular(AppRadii.md),
              border: Border.all(
                color: active ? context.sg.brand : sg.border,
              ),
            ),
            child: Stack(
              clipBehavior: Clip.none,
              alignment: Alignment.center,
              children: [
                Icon(
                  Icons.tune_rounded,
                  size: 20,
                  color: active ? context.sg.brand : sg.textPrimary,
                ),
                if (active)
                  Positioned(
                    top: 5,
                    right: 5,
                    child: Container(
                      constraints:
                          const BoxConstraints(minWidth: 16, minHeight: 16),
                      padding: const EdgeInsets.symmetric(horizontal: 4),
                      decoration: BoxDecoration(
                        color: AppColors.primary,
                        borderRadius: BorderRadius.circular(8),
                      ),
                      alignment: Alignment.center,
                      child: Text(
                        '$count',
                        style: const TextStyle(
                          color: Colors.white,
                          fontSize: 9.5,
                          fontWeight: FontWeight.w800,
                        ),
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _InlineNotice extends StatelessWidget {
  const _InlineNotice({
    required this.icon,
    required this.color,
    required this.tint,
    required this.text,
    this.actionLabel,
    this.onAction,
  });

  final IconData icon;
  final Color color;
  final Color tint;
  final String text;
  final String? actionLabel;
  final VoidCallback? onAction;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
      child: Material(
        color: tint.withValues(alpha: 0.10),
        borderRadius: BorderRadius.circular(AppRadii.md),
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Row(
            children: [
              Icon(icon, color: color, size: 20),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  text,
                  style: TextStyle(
                    color: context.sg.textSecondary,
                    fontSize: 13,
                  ),
                ),
              ),
              if (actionLabel != null && onAction != null)
                TextButton(onPressed: onAction, child: Text(actionLabel!)),
            ],
          ),
        ),
      ),
    );
  }
}

class _EmptyVehiclesSliver extends StatelessWidget {
  const _EmptyVehiclesSliver({
    this.hasFilters = false,
    this.loadFailed = false,
    this.loadError,
    this.onClearFilters,
  });

  final bool hasFilters;
  final bool loadFailed;
  final String? loadError;
  final VoidCallback? onClearFilters;

  @override
  Widget build(BuildContext context) {
    final kind = ErrorHandler.classifyMessage(loadError);
    final (icon, title, subtitle) = !loadFailed
        ? (
            Icons.directions_car_outlined,
            hasFilters
                ? context.l10n.noVehiclesFound2
                : context.l10n.noVehiclesInFleet,
            hasFilters
                ? context.l10n.tryClearingSearchOrFilters
                : context.l10n.n0VehiclesVehiclesForThisTenant,
          )
        : switch (kind) {
            ApiErrorKind.unauthorized => (
                Icons.lock_clock_outlined,
                context.l10n.sessionExpired,
                loadError ?? context.l10n.sessionExpiredPleaseSignInAgain2,
              ),
            ApiErrorKind.forbidden => (
                Icons.lock_outline_rounded,
                context.l10n.accessRestricted2,
                loadError ?? context.l10n.accessRestrictedYourAccountRoleOr,
              ),
            _ => (
                Icons.cloud_off_outlined,
                context.l10n.couldNotLoadVehicles,
                loadError ??
                    context.l10n.serverUnavailableCheckYourConnectionAnd,
              ),
          };
    return SliverFillRemaining(
      hasScrollBody: false,
      child: Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(
                icon,
                size: 40,
                color: context.sg.textMuted,
              ),
              const SizedBox(height: 10),
              Text(
                title,
                style: TextStyle(
                  fontWeight: FontWeight.w700,
                  color: context.sg.textPrimary,
                ),
              ),
              const SizedBox(height: 6),
              Text(
                subtitle,
                textAlign: TextAlign.center,
                style: TextStyle(color: context.sg.textSecondary),
              ),
              if (onClearFilters != null) ...[
                const SizedBox(height: 14),
                OutlinedButton.icon(
                  onPressed: onClearFilters,
                  icon: const Icon(Icons.filter_alt_off_outlined, size: 18),
                  label: Text(context.l10n.clearAll),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

/// Super Admin company picker ("All Companies" + each company). Shared by
/// the fleet hub and the dashboard header.
Future<void> showCompanyFilterSheet(BuildContext context, WidgetRef ref) {
  return showModalBottomSheet<void>(
    context: context,
    showDragHandle: true,
    builder: (ctx) {
      return Consumer(
        builder: (context, ref, _) {
          final async = ref.watch(adminCompaniesProvider);
          final selected = ref.watch(platformCompanyFilterProvider);
          return SafeArea(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 24),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text(
                    context.l10n.filterByCompany,
                    style: TextStyle(
                      fontSize: 16,
                      fontWeight: FontWeight.w800,
                      color: context.sg.textPrimary,
                    ),
                  ),
                  const SizedBox(height: 4),
                  Text(
                    context.l10n.defaultAllCompaniesCrossTenant,
                    style: TextStyle(
                      fontSize: 12,
                      color: context.sg.textSecondary,
                    ),
                  ),
                  const SizedBox(height: 12),
                  ListTile(
                    leading: Icon(
                      selected == null
                          ? Icons.check_circle_rounded
                          : Icons.circle_outlined,
                      color: context.sg.brand,
                    ),
                    title: Text(context.l10n.allCompanies),
                    onTap: () async {
                      await ref
                          .read(platformCompanyFilterProvider.notifier)
                          .select(null);
                      if (ctx.mounted) Navigator.pop(ctx);
                    },
                  ),
                  Flexible(
                    child: async.when(
                      loading: () => const Padding(
                        padding: EdgeInsets.all(24),
                        child: Center(child: SgBrandLoader()),
                      ),
                      error: (e, _) => Padding(
                        padding: const EdgeInsets.all(16),
                        child: Text(ErrorHandler.message(e)),
                      ),
                      data: (companies) {
                        if (companies.isEmpty) {
                          return Padding(
                            padding: const EdgeInsets.all(16),
                            child: Text(context.l10n.noCompaniesAvailable),
                          );
                        }
                        return ListView.builder(
                          shrinkWrap: true,
                          itemCount: companies.length,
                          itemBuilder: (_, i) {
                            final c = companies[i];
                            final active = selected == c.id;
                            return ListTile(
                              leading: Icon(
                                active
                                    ? Icons.check_circle_rounded
                                    : Icons.circle_outlined,
                                color: context.sg.brand,
                              ),
                              title: Text(c.name),
                              subtitle: Text(
                                context.l10n.vehicles5(c.activeVehicleCount,
                                    c.isActive ? '' : context.l10n.inactive2),
                              ),
                              onTap: () async {
                                await ref
                                    .read(
                                        platformCompanyFilterProvider.notifier)
                                    .select(c.id);
                                if (ctx.mounted) Navigator.pop(ctx);
                              },
                            );
                          },
                        );
                      },
                    ),
                  ),
                ],
              ),
            ),
          );
        },
      );
    },
  );
}
