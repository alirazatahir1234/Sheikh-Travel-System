import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../core/constants/app_theme.dart';
import '../../../features/auth/data/auth_repository.dart';
import '../../../features/auth/domain/auth_models.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../domain/driver_models.dart';
import '../domain/driver_roster_view.dart';
import 'drivers_notifier.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/ui_text.dart';

/// Drivers — fleet roster in the style of modern US telematics apps:
/// a health summary, what needs attention, duty-status filters with counts,
/// and a roster where every row shows duty status, vehicle, GPS, licence
/// state and the driver's score.
class DriversListScreen extends ConsumerStatefulWidget {
  const DriversListScreen({super.key});

  @override
  ConsumerState<DriversListScreen> createState() => _DriversListScreenState();
}

class _DriversListScreenState extends ConsumerState<DriversListScreen> {
  late final TextEditingController _searchCtrl;

  @override
  void initState() {
    super.initState();
    _searchCtrl = TextEditingController();
  }

  @override
  void dispose() {
    _searchCtrl.dispose();
    super.dispose();
  }

  Future<void> _clearFilters() async {
    _searchCtrl.clear();
    await ref.read(driversHubProvider.notifier).clearFilters();
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(driversHubProvider);
    final session = ref.watch(fleetSessionProvider);
    final canCreate = !(session?.isDriverOnly ?? true) &&
        (session?.hasPermission(FleetPermissions.driverCreate) ?? false);
    final p = context.sg;
    final hub = async.valueOrNull;
    final softLoading = async.isLoading && hub != null;

    return Scaffold(
      backgroundColor: p.surface,
      appBar: AppBar(
        title: Text(context.l10n.drivers),
        actions: [
          if (softLoading)
            const Padding(
              padding: EdgeInsetsDirectional.only(end: 4),
              child: Center(
                child: SizedBox(
                  width: 18,
                  height: 18,
                  child: CircularProgressIndicator(strokeWidth: 2),
                ),
              ),
            ),
          IconButton(
            tooltip: context.l10n.refresh,
            icon: const Icon(Icons.refresh_rounded),
            onPressed: softLoading
                ? null
                : () => unawaited(
                      ref.read(driversHubProvider.notifier).refresh(),
                    ),
          ),
          // In the header, not a FAB: a FAB sat under the AI assistant
          // bubble and could not be tapped.
          if (canCreate)
            Padding(
              padding: const EdgeInsetsDirectional.only(end: 12, start: 4),
              child: FilledButton.icon(
                onPressed: () => unawaited(context.push('/more/drivers/new')),
                style: FilledButton.styleFrom(
                  backgroundColor: AppColors.primary,
                  foregroundColor: Colors.white,
                  minimumSize: const Size(44, 40),
                  padding: const EdgeInsets.symmetric(horizontal: 12),
                  shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.circular(11),
                  ),
                ),
                icon: const Icon(Icons.person_add_alt_1_rounded, size: 18),
                label: Text(context.l10n.addDriver),
              ),
            ),
        ],
      ),
      body: async.when(
        skipLoadingOnReload: true,
        skipLoadingOnRefresh: true,
        loading: () => const _DriversListSkeleton(),
        error: (e, _) => SgErrorView(
          message: '$e',
          onRetry: () =>
              unawaited(ref.read(driversHubProvider.notifier).refresh()),
        ),
        data: (hub) => _DriversListBody(
          hub: hub,
          searchCtrl: _searchCtrl,
          canCreate: canCreate,
          softLoading: softLoading,
          onClearFilters: _clearFilters,
        ),
      ),
    );
  }
}

class _DriversListSkeleton extends StatelessWidget {
  const _DriversListSkeleton();

  @override
  Widget build(BuildContext context) {
    return ListView(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
      children: const [
        SgSkeleton(height: 48, radius: AppRadii.md),
        SizedBox(height: 12),
        SgSkeleton(height: 110, radius: AppRadii.lg),
        SizedBox(height: 12),
        SgSkeleton(height: 72, radius: AppRadii.lg),
        SizedBox(height: 12),
        SgSkeleton(height: 84, radius: AppRadii.lg),
        SizedBox(height: 10),
        SgSkeleton(height: 84, radius: AppRadii.lg),
      ],
    );
  }
}

// ── Status helpers ──────────────────────────────────────────────────────

String _statusKey(String s) => s.trim().toLowerCase().replaceAll(' ', '');

String _statusText(BuildContext context, String status) =>
    switch (_statusKey(status)) {
      'ontrip' => context.l10n.onTrip,
      'offduty' => context.l10n.offDuty,
      'onleave' => context.l10n.onLeave,
      'available' => context.l10n.available,
      'suspended' => context.l10n.suspended,
      _ => status,
    };

Color _statusColor(String status) => switch (_statusKey(status)) {
      'ontrip' => AppColors.info,
      'offduty' => const Color(0xFF667085),
      'onleave' => const Color(0xFF7A5AF8),
      'available' => AppColors.success,
      'suspended' => AppColors.error,
      _ => AppColors.primary,
    };

Color _bandColor(DriverScoreBand band) => switch (band) {
      DriverScoreBand.good => AppColors.success,
      DriverScoreBand.fair => AppColors.warning,
      DriverScoreBand.poor => AppColors.error,
    };

// ── Body ────────────────────────────────────────────────────────────────

class _DriversListBody extends ConsumerWidget {
  const _DriversListBody({
    required this.hub,
    required this.searchCtrl,
    required this.canCreate,
    required this.softLoading,
    required this.onClearFilters,
  });

  final DriversHubState hub;
  final TextEditingController searchCtrl;
  final bool canCreate;
  final bool softLoading;
  final Future<void> Function() onClearFilters;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final visible = hub.visible;
    final ranks = rankByDriverId(hub.ranking);
    final notifier = ref.read(driversHubProvider.notifier);
    // Room for the floating AI assistant bubble over the last row.
    final listBottom = 96.0 + MediaQuery.of(context).padding.bottom;
    final s = hub.stats;

    final statusFilters = <(String?, String, int, Color)>[
      (null, context.l10n.all, s.totalDrivers, context.sg.brand),
      (
        'OnTrip',
        context.l10n.onTrip,
        s.onTrip,
        context.sg.ink(_statusColor('OnTrip'))
      ),
      (
        'Available',
        context.l10n.available,
        s.available,
        context.sg.ink(_statusColor('Available')),
      ),
      (
        'OffDuty',
        context.l10n.offDuty,
        s.offDuty,
        context.sg.ink(_statusColor('OffDuty'))
      ),
      (
        'OnLeave',
        context.l10n.onLeave,
        s.onLeave,
        context.sg.ink(_statusColor('OnLeave'))
      ),
      (
        'Suspended',
        context.l10n.suspended,
        s.suspended,
        context.sg.ink(_statusColor('Suspended')),
      ),
    ];

    return RefreshIndicator(
      color: context.sg.brand,
      onRefresh: notifier.refresh,
      child: CustomScrollView(
        physics: const AlwaysScrollableScrollPhysics(),
        slivers: [
          SliverToBoxAdapter(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
              child: SgSearchField(
                controller: searchCtrl,
                hintText: context.l10n.searchNamePhonePlate,
                onChanged: notifier.setSearch,
              ),
            ),
          ),
          SliverToBoxAdapter(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 12),
              child: _HealthCard(stats: s, ranking: hub.ranking),
            ),
          ),
          SliverToBoxAdapter(
            child: _NeedsAttentionCard(
              hub: hub,
              onLicense: (f) => unawaited(
                notifier.setLicenseAlert(
                  hub.licenseAlert == f ? DriverLicenseAlertFilter.none : f,
                ),
              ),
            ),
          ),
          SliverToBoxAdapter(
            child: SizedBox(
              height: 40,
              child: ListView(
                scrollDirection: Axis.horizontal,
                padding: const EdgeInsets.symmetric(horizontal: 16),
                children: [
                  for (final f in statusFilters)
                    Padding(
                      padding: const EdgeInsetsDirectional.only(end: 8),
                      child: _StatusChip(
                        label: f.$2,
                        count: f.$3,
                        dot: f.$1 == null ? null : f.$4,
                        selected: hub.statusFilter == f.$1,
                        onTap: softLoading
                            ? null
                            : () => unawaited(notifier.setStatusFilter(f.$1)),
                      ),
                    ),
                ],
              ),
            ),
          ),
          SliverToBoxAdapter(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 8),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      context.l10n.roster.toUpperCase(),
                      style: TextStyle(
                        fontSize: 11,
                        fontWeight: FontWeight.w700,
                        letterSpacing: 0.9,
                        color: context.sg.textMuted,
                      ),
                    ),
                  ),
                  Text(
                    softLoading ? '…' : '${visible.length}',
                    style: TextStyle(
                      fontSize: 12,
                      fontWeight: FontWeight.w700,
                      color: context.sg.brand,
                    ),
                  ),
                ],
              ),
            ),
          ),
          if (visible.isEmpty && hub.loadError != null)
            SliverFillRemaining(
              hasScrollBody: false,
              child: SgErrorView(
                message: hub.loadError!,
                onRetry: () => unawaited(notifier.refresh()),
              ),
            )
          else if (visible.isEmpty)
            SliverFillRemaining(
              hasScrollBody: false,
              child: hub.hasActiveFilters
                  ? SgEmptyState(
                      icon: Icons.filter_alt_off_outlined,
                      title: context.l10n.noMatchingDrivers,
                      subtitle: context.l10n.tryAnotherStatusLicenseAlertOr,
                      actionLabel: context.l10n.clearFilters2,
                      onAction: onClearFilters,
                    )
                  : SgEmptyState(
                      icon: Icons.groups_outlined,
                      title: context.l10n.noDriversYet,
                      subtitle: canCreate
                          ? context.l10n.addYourFirstDriverToBuild
                          : context.l10n.driversWillAppearHereOnceAdded,
                      actionLabel: canCreate ? context.l10n.addDriver : null,
                      onAction: canCreate
                          ? () => unawaited(context.push('/more/drivers/new'))
                          : null,
                    ),
            )
          else
            SliverPadding(
              padding: EdgeInsets.fromLTRB(16, 0, 16, listBottom),
              sliver: SliverList.builder(
                itemCount: visible.length,
                itemBuilder: (_, i) => _DriverRow(
                  driver: visible[i],
                  rank: ranks[visible[i].id],
                ),
              ),
            ),
        ],
      ),
    );
  }
}

// ── Health card ─────────────────────────────────────────────────────────

class _HealthCard extends StatelessWidget {
  const _HealthCard({required this.stats, required this.ranking});

  final DriverStats stats;
  final List<DriverRankItem> ranking;

  @override
  Widget build(BuildContext context) {
    final avg = averageDriverScore(ranking);
    final top = ranking.isEmpty ? null : ranking.first;
    return SgCard(
      padding: const EdgeInsets.all(14),
      child: Column(
        children: [
          Row(
            children: [
              _ScoreRing(
                score: avg,
                size: 76,
                stroke: 7,
                caption: context.l10n.drvAvgScore,
              ),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: _Metric(
                            value: '${stats.totalDrivers}',
                            label: context.l10n.drvTotalDrivers,
                          ),
                        ),
                        Expanded(
                          child: _Metric(
                            value: '${stats.gpsOnline}',
                            suffix: '/${stats.totalDrivers}',
                            label: context.l10n.gpsOnline,
                            color: AppColors.success,
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 10),
                    Row(
                      children: [
                        Expanded(
                          child: _Metric(
                            value: '${stats.available}',
                            label: context.l10n.available,
                          ),
                        ),
                        Expanded(
                          child: _Metric(
                            value: '${stats.openViolations}',
                            label: context.l10n.drvViolations,
                            color: stats.openViolations > 0
                                ? context.sg.danger
                                : null,
                          ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            ],
          ),
          if (top != null) ...[
            const SizedBox(height: 12),
            Divider(height: 1, color: context.sg.divider),
            InkWell(
              onTap: () =>
                  unawaited(context.push('/more/drivers/${top.driverId}')),
              child: Padding(
                padding: const EdgeInsets.only(top: 10),
                child: Row(
                  children: [
                    const Icon(
                      Icons.emoji_events_rounded,
                      size: 16,
                      color: Color(0xFFC9A227),
                    ),
                    const SizedBox(width: 6),
                    Expanded(
                      child: Text(
                        context.l10n.drvTopDriver(top.driverName),
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          fontSize: 12.5,
                          fontWeight: FontWeight.w600,
                          color: context.sg.textPrimary,
                        ),
                      ),
                    ),
                    Text(
                      '${top.score}',
                      style: TextStyle(
                        fontSize: 12.5,
                        fontWeight: FontWeight.w800,
                        color: context.sg.ink(_bandColor(scoreBand(top.score))),
                      ),
                    ),
                    Icon(
                      Icons.chevron_right_rounded,
                      size: 18,
                      color: context.sg.textMuted,
                    ),
                  ],
                ),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class _Metric extends StatelessWidget {
  const _Metric({
    required this.value,
    required this.label,
    this.suffix,
    this.color,
  });

  final String value;
  final String label;
  final String? suffix;
  final Color? color;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text.rich(
          TextSpan(
            text: value,
            style: TextStyle(
              fontSize: 18,
              fontWeight: FontWeight.w800,
              color: color ?? context.sg.textPrimary,
            ),
            children: [
              if (suffix != null)
                TextSpan(
                  text: suffix,
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                    color: context.sg.textMuted,
                  ),
                ),
            ],
          ),
        ),
        SgFitText(
          child: Text(
            label,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(fontSize: 11, color: context.sg.textSecondary),
          ),
        ),
      ],
    );
  }
}

/// Circular score gauge; an empty grey ring with "—" when there is no score.
class _ScoreRing extends StatelessWidget {
  const _ScoreRing({
    required this.score,
    required this.size,
    required this.stroke,
    this.caption,
  });

  final int? score;
  final double size;
  final double stroke;
  final String? caption;

  @override
  Widget build(BuildContext context) {
    final sc = score;
    final color = sc == null
        ? context.sg.textMuted
        : context.sg.ink(_bandColor(scoreBand(sc)));
    return Semantics(
      label: sc == null ? context.l10n.drvNoScore : '$sc / 100',
      child: SizedBox(
        width: size,
        height: size,
        child: Stack(
          alignment: Alignment.center,
          children: [
            SizedBox(
              width: size,
              height: size,
              child: CircularProgressIndicator(
                value: sc == null ? 0 : (sc.clamp(0, 100) / 100),
                strokeWidth: stroke,
                strokeCap: StrokeCap.round,
                backgroundColor: context.sg.border,
                valueColor: AlwaysStoppedAnimation<Color>(color),
              ),
            ),
            Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(
                  sc == null ? '—' : '$sc',
                  style: TextStyle(
                    fontSize: size >= 60 ? 20 : 14,
                    fontWeight: FontWeight.w800,
                    height: 1,
                    color: sc == null
                        ? context.sg.textMuted
                        : context.sg.textPrimary,
                  ),
                ),
                if (caption != null) ...[
                  const SizedBox(height: 2),
                  Text(
                    caption!,
                    style: TextStyle(
                      fontSize: 9.5,
                      fontWeight: FontWeight.w600,
                      color: context.sg.textSecondary,
                    ),
                  ),
                ],
              ],
            ),
          ],
        ),
      ),
    );
  }
}

// ── Needs attention ─────────────────────────────────────────────────────

class _NeedsAttentionCard extends StatelessWidget {
  const _NeedsAttentionCard({required this.hub, required this.onLicense});

  final DriversHubState hub;
  final ValueChanged<DriverLicenseAlertFilter> onLicense;

  @override
  Widget build(BuildContext context) {
    final s = hub.stats;
    final suspended = suspendedButAssigned(hub.drivers).take(3).toList();
    final rows = <Widget>[
      for (final d in suspended)
        _AttentionRow(
          icon: Icons.block_rounded,
          color: context.sg.danger,
          title: context.l10n.drvSuspendedAssigned(
            d.fullName.trim().isEmpty ? context.l10n.driver : d.fullName.trim(),
            assignedVehicleLabel(d) ?? '—',
          ),
          subtitle: context.l10n.drvReassignHint,
          onTap: () => unawaited(context.push('/more/drivers/${d.id}')),
        ),
      if (s.licensesExpired > 0)
        _AttentionRow(
          icon: Icons.badge_outlined,
          color: context.sg.danger,
          title: context.l10n.drvLicencesExpired(s.licensesExpired),
          selected: hub.licenseAlert == DriverLicenseAlertFilter.expired,
          onTap: () => onLicense(DriverLicenseAlertFilter.expired),
        ),
      if (s.licensesExpiringSoon > 0)
        _AttentionRow(
          icon: Icons.event_busy_outlined,
          color: AppColors.warning,
          title: context.l10n.drvLicencesExpiring(s.licensesExpiringSoon),
          selected: hub.licenseAlert == DriverLicenseAlertFilter.expiring,
          onTap: () => onLicense(DriverLicenseAlertFilter.expiring),
        ),
      if (s.pendingVerification > 0)
        _AttentionRow(
          icon: Icons.verified_user_outlined,
          color: context.sg.info,
          title: context.l10n.drvPendingVerification(s.pendingVerification),
        ),
    ];
    if (rows.isEmpty) return const SizedBox.shrink();

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 0, 16, 12),
      child: Container(
        clipBehavior: Clip.antiAlias,
        decoration: BoxDecoration(
          color: context.sg.card,
          borderRadius: BorderRadius.circular(16),
          border: Border.all(color: context.sg.border),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(14, 12, 14, 4),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      context.l10n.needsAttention.toUpperCase(),
                      style: TextStyle(
                        fontSize: 11,
                        fontWeight: FontWeight.w700,
                        letterSpacing: 0.9,
                        color: context.sg.textMuted,
                      ),
                    ),
                  ),
                  Container(
                    padding:
                        const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                    decoration: BoxDecoration(
                      color: context.sg.danger.withValues(alpha: 0.10),
                      borderRadius: BorderRadius.circular(AppRadii.pill),
                    ),
                    child: Text(
                      '${rows.length}',
                      style: TextStyle(
                        fontSize: 11,
                        fontWeight: FontWeight.w700,
                        color: context.sg.danger,
                      ),
                    ),
                  ),
                ],
              ),
            ),
            for (var i = 0; i < rows.length; i++) ...[
              if (i > 0)
                Divider(
                  height: 1,
                  indent: 60,
                  color: context.sg.divider,
                ),
              rows[i],
            ],
          ],
        ),
      ),
    );
  }
}

class _AttentionRow extends StatelessWidget {
  const _AttentionRow({
    required this.icon,
    required this.color,
    required this.title,
    this.subtitle,
    this.onTap,
    this.selected = false,
  });

  final IconData icon;
  final Color color;
  final String title;
  final String? subtitle;
  final VoidCallback? onTap;
  final bool selected;

  @override
  Widget build(BuildContext context) {
    return Material(
      color: selected ? color.withValues(alpha: 0.08) : Colors.transparent,
      child: InkWell(
        onTap: onTap,
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: 52),
          child: Padding(
            padding: const EdgeInsets.fromLTRB(14, 10, 10, 10),
            child: Row(
              children: [
                Container(
                  width: 34,
                  height: 34,
                  decoration: BoxDecoration(
                    color: color.withValues(alpha: 0.12),
                    borderRadius: BorderRadius.circular(10),
                  ),
                  child: Icon(icon, size: 18, color: color),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        title,
                        style: TextStyle(
                          fontSize: 13,
                          fontWeight: FontWeight.w700,
                          color: context.sg.textPrimary,
                        ),
                      ),
                      if (subtitle != null) ...[
                        const SizedBox(height: 2),
                        Text(
                          subtitle!,
                          style: TextStyle(
                            fontSize: 12,
                            color: context.sg.textSecondary,
                          ),
                        ),
                      ],
                    ],
                  ),
                ),
                if (onTap != null)
                  Icon(
                    selected
                        ? Icons.filter_alt_rounded
                        : Icons.chevron_right_rounded,
                    size: 18,
                    color: selected ? color : context.sg.textMuted,
                  ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

// ── Status chip ─────────────────────────────────────────────────────────

class _StatusChip extends StatelessWidget {
  const _StatusChip({
    required this.label,
    required this.count,
    required this.dot,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final int count;
  final Color? dot;
  final bool selected;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final fg = selected ? context.sg.card : context.sg.textSecondary;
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
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (dot != null) ...[
                  Container(
                    width: 7,
                    height: 7,
                    decoration:
                        BoxDecoration(color: dot, shape: BoxShape.circle),
                  ),
                  const SizedBox(width: 6),
                ],
                Text(
                  '$label · $count',
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w700,
                    color: fg,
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

// ── Roster row ──────────────────────────────────────────────────────────

class _DriverRow extends StatelessWidget {
  const _DriverRow({required this.driver, required this.rank});

  final DriverListItem driver;
  final DriverRankItem? rank;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final name = driver.fullName.trim().isEmpty
        ? context.l10n.driver
        : driver.fullName.trim();
    final vehicle = assignedVehicleLabel(driver);
    final statusColor = context.sg.ink(_statusColor(driver.status));
    final phone = driver.phone.trim();
    final r = rank;
    final gpsText =
        driver.gpsOnline ? context.l10n.gpsOnline : context.l10n.drvGpsOffline;

    String? licenceLine;
    Color? licenceColor;
    if (driver.licenseExpired) {
      licenceLine = context.l10n.licenseExpired;
      licenceColor = context.sg.danger;
    } else if (driver.licenseExpiringSoon) {
      licenceLine = context.l10n.licenseExpiring;
      licenceColor = AppColors.warning;
    }

    return Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: SgCard(
        padding: const EdgeInsets.fromLTRB(12, 12, 12, 12),
        onTap: () => unawaited(context.push('/more/drivers/${driver.id}')),
        child: Row(
          children: [
            Stack(
              clipBehavior: Clip.none,
              children: [
                SgAvatar(label: name, size: 46),
                Positioned(
                  right: -1,
                  bottom: -1,
                  child: Container(
                    width: 13,
                    height: 13,
                    decoration: BoxDecoration(
                      color: driver.gpsOnline
                          ? AppColors.success
                          : const Color(0xFF98A2B3),
                      shape: BoxShape.circle,
                      border: Border.all(color: p.card, width: 2),
                    ),
                  ),
                ),
              ],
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
                          name,
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(
                            fontSize: 15,
                            fontWeight: FontWeight.w700,
                            color: p.textPrimary,
                          ),
                        ),
                      ),
                      const SizedBox(width: 6),
                      Container(
                        padding: const EdgeInsets.symmetric(
                          horizontal: 6,
                          vertical: 2,
                        ),
                        decoration: BoxDecoration(
                          color: statusColor.withValues(alpha: 0.12),
                          borderRadius: BorderRadius.circular(6),
                        ),
                        child: Text(
                          _statusText(context, driver.status).toUpperCase(),
                          style: TextStyle(
                            fontSize: 10,
                            fontWeight: FontWeight.w700,
                            letterSpacing: 0.3,
                            color: statusColor,
                          ),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 4),
                  Row(
                    children: [
                      Icon(
                        Icons.directions_car_filled_rounded,
                        size: 13,
                        color: p.textSecondary,
                      ),
                      const SizedBox(width: 5),
                      Flexible(
                        child: Text.rich(
                          TextSpan(
                            text: vehicle ?? context.l10n.drvNoVehicle,
                            style: TextStyle(
                              fontWeight: vehicle == null
                                  ? FontWeight.w500
                                  : FontWeight.w700,
                              color: vehicle == null
                                  ? p.textSecondary
                                  : p.textPrimary,
                            ),
                            children: [
                              TextSpan(
                                text: ' · $gpsText',
                                style: TextStyle(
                                  fontWeight: FontWeight.w500,
                                  color: p.textSecondary,
                                ),
                              ),
                            ],
                          ),
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(fontSize: 12),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 3),
                  Text(
                    licenceLine ?? (phone.isEmpty ? '—' : phone),
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      fontSize: 11.5,
                      fontWeight: licenceLine != null
                          ? FontWeight.w600
                          : FontWeight.w400,
                      color: licenceColor ?? p.textMuted,
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(width: 8),
            Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                _ScoreRing(score: r?.score, size: 42, stroke: 3.5),
                const SizedBox(height: 3),
                Text(
                  r == null
                      ? context.l10n.drvNoScore
                      : trUi(context.l10n, r.rating),
                  style: TextStyle(
                    fontSize: 10,
                    fontWeight: FontWeight.w600,
                    color: r == null
                        ? p.textMuted
                        : context.sg.ink(_bandColor(scoreBand(r.score))),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
