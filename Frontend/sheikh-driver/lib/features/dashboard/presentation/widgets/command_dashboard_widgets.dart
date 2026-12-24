import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/constants/app_theme.dart';
import '../../../../shared/widgets/sg_fit_text.dart';
import '../../../../shared/widgets/sg_ui.dart';
import '../../../../shared/widgets/sg_keyboard_fields.dart';
import '../../data/dashboard_api.dart';
import '../../domain/dashboard_models.dart';
import '../../domain/dashboard_role.dart';
import 'dashboard_widgets.dart';
import '../../../../core/l10n/l10n.dart';

/// Role-specific 4-KPI strip for Command Dashboard.
class FleetStatsStrip extends StatelessWidget {
  const FleetStatsStrip({super.key, required this.data});
  final RoleDashboardData data;

  @override
  Widget build(BuildContext context) {
    return KpiStrip(items: _itemsForRole());
  }

  List<(String, String, Color)> _itemsForRole() {
    switch (data.role) {
      case DashboardRole.dispatcher:
        final availDrivers = data.driverStats?.available ?? 0;
        final availVehicles =
            data.gps?.online ?? data.fleet?.activeVehicles ?? 0;
        final delayed = data.trips?.delayed ?? 0;
        return [
          (L10n.current.trips, '${data.trips?.total ?? 0}', AppColors.primary),
          (L10n.current.drivers, '$availDrivers', AppColors.success),
          (L10n.current.available, '$availVehicles', AppColors.info),
          (L10n.current.delayed, '$delayed', AppColors.error),
        ];
      case DashboardRole.driverManager:
        final s = data.driverStats;
        return [
          (L10n.current.drivers, '${s?.totalDrivers ?? 0}', AppColors.primary),
          (L10n.current.active, '${s?.active ?? 0}', AppColors.success),
          (L10n.current.onTrip, '${s?.onTrip ?? 0}', AppColors.info),
          (
            L10n.current.licSoon,
            '${s?.licensesExpiringSoon ?? 0}',
            AppColors.warning
          ),
        ];
      case DashboardRole.owner:
      case DashboardRole.tenantAdmin:
      case DashboardRole.superAdmin:
        return [
          (
            L10n.current.vehicles,
            '${data.fleet?.totalVehicles ?? data.gps?.totalVehicles ?? 0}',
            AppColors.primary
          ),
          (
            L10n.current.drivers,
            '${data.driverStats?.totalDrivers ?? data.fleet?.driversOnDuty ?? 0}',
            AppColors.info
          ),
          (L10n.current.trips, '${data.trips?.total ?? 0}', AppColors.success),
          (
            L10n.current.fuel,
            _shortMoney(
              data.fuelAnalytics?.todayCost ?? data.fleet?.monthlyFuelCost ?? 0,
            ),
            AppColors.warning
          ),
        ];
      case DashboardRole.fleetManager:
      default:
        return [
          (
            L10n.current.vehicles,
            '${data.fleet?.totalVehicles ?? data.gps?.totalVehicles ?? 0}',
            AppColors.primary
          ),
          (
            L10n.current.drivers,
            '${data.driverStats?.totalDrivers ?? data.fleet?.driversOnDuty ?? 0}',
            AppColors.info
          ),
          (L10n.current.trips, '${data.trips?.total ?? 0}', AppColors.success),
          (
            L10n.current.maint,
            '${data.fleet?.maintenanceDue ?? data.maintenance?.dueForService ?? 0}',
            AppColors.warning
          ),
        ];
    }
  }

  String _shortMoney(double v) {
    if (v >= 1000) return '${(v / 1000).toStringAsFixed(0)}k';
    return v.toStringAsFixed(0);
  }
}

/// 2×2 ops status grid (On Duty / Trips / Alerts / Maintenance).
class OpsKpiGridCard extends StatelessWidget {
  const OpsKpiGridCard({super.key, required this.data});
  final RoleDashboardData data;

  @override
  Widget build(BuildContext context) {
    final cards = _cards(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        SgSectionTitle(context.l10n.todayAtGlance),
        const SizedBox(height: 8),
        ChunkedGrid(
          crossAxisCount: 2,
          mainAxisSpacing: 10,
          crossAxisSpacing: 10,
          children: cards,
        ),
      ],
    );
  }

  List<Widget> _cards(BuildContext context) {
    switch (data.role) {
      case DashboardRole.dispatcher:
        return [
          _gridTile(
            context,
            title: context.l10n.liveTrips,
            value: '${data.trips?.inProgress ?? data.liveTrips.length}',
            detail: '${data.pendingTrips.length} pending assign',
            color: AppColors.info,
            route: '/trips',
          ),
          _gridTile(
            context,
            title: context.l10n.availableDrivers,
            value: '${data.driverStats?.available ?? 0}',
            detail: context.l10n.readyToAssign,
            color: AppColors.success,
            route: '/more/drivers',
          ),
          _gridTile(
            context,
            title: context.l10n.alerts,
            value: '${data.alerts?.active ?? data.alertEvents.length}',
            detail: context.l10n.viewAll4,
            color: AppColors.error,
            route: '/alerts',
          ),
          _gridTile(
            context,
            title: context.l10n.delayed,
            value: '${data.trips?.delayed ?? 0}',
            detail: context.l10n.needsAttention,
            color: AppColors.warning,
            route: '/trips',
          ),
        ];
      default:
        final onDuty =
            data.driverStats?.active ?? data.fleet?.driversOnDuty ?? 0;
        return [
          _gridTile(
            context,
            title: context.l10n.onDuty,
            value: '$onDuty Drivers',
            detail: data.attendanceTotal > 0
                ? '${((onDuty / data.attendanceTotal) * 100).round()}%'
                : context.l10n.activeNow,
            color: AppColors.info,
            route: '/more/drivers',
          ),
          _gridTile(
            context,
            title: context.l10n.tripsToday,
            value: '${data.trips?.total ?? 0} Total',
            detail: '${data.trips?.completed ?? 0} done',
            color: AppColors.primary,
            route: '/trips',
          ),
          _gridTile(
            context,
            title: context.l10n.alerts,
            value: '${data.alerts?.active ?? data.alertEvents.length} Active',
            detail: context.l10n.viewAll4,
            color: AppColors.error,
            route: '/alerts',
          ),
          _gridTile(
            context,
            title: context.l10n.maintenance,
            value:
                '${data.maintenance?.dueForService ?? data.fleet?.maintenanceDue ?? 0} Due',
            detail: context.l10n.viewAll4,
            color: AppColors.warning,
            route: '/more/maintenance',
          ),
        ];
    }
  }

  Widget _gridTile(
    BuildContext context, {
    required String title,
    required String value,
    required String detail,
    required Color color,
    required String route,
  }) {
    return SgCard(
      padding: const EdgeInsets.all(12),
      onTap: () => context.push(route),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            title,
            style: TextStyle(
              fontSize: 12,
              fontWeight: FontWeight.w600,
              color: context.sg.textMuted,
            ),
          ),
          const Spacer(),
          Text(
            value,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 16,
              fontWeight: FontWeight.w800,
              color: color,
            ),
          ),
          const SizedBox(height: 4),
          Text(
            detail,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(fontSize: 11, color: context.sg.textSecondary),
          ),
        ],
      ),
    );
  }
}

class MapSummaryCard extends StatelessWidget {
  const MapSummaryCard({super.key, required this.data});
  final RoleDashboardData data;

  @override
  Widget build(BuildContext context) {
    final total = data.gps?.totalVehicles ?? data.fleet?.totalVehicles ?? 0;
    final online = data.gps?.online ?? data.fleet?.activeVehicles ?? 0;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        SgSectionTitle(context.l10n.liveFleet),
        const SizedBox(height: 8),
        SgCard(
          onTap: () => context.push('/fleet/map'),
          child: Row(
            children: [
              Container(
                width: 48,
                height: 48,
                decoration: BoxDecoration(
                  color: AppColors.primary.withValues(alpha: 0.12),
                  borderRadius: BorderRadius.circular(AppRadii.md),
                ),
                child: const Icon(Icons.map_rounded, color: AppColors.primary),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      context.l10n.vehicles4(total),
                      style: const TextStyle(
                        fontWeight: FontWeight.w800,
                        fontSize: 16,
                      ),
                    ),
                    Text(
                      context.l10n.onlineTapToOpenMap(online),
                      style: TextStyle(
                        fontSize: 12,
                        color: context.sg.textSecondary,
                      ),
                    ),
                  ],
                ),
              ),
              Icon(Icons.chevron_right_rounded, color: context.sg.textMuted),
            ],
          ),
        ),
      ],
    );
  }
}

class UniversalSearchBarCard extends StatelessWidget {
  const UniversalSearchBarCard({super.key});

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Container(
      height: 44,
      width: double.infinity,
      decoration: BoxDecoration(
        color: p.card,
        borderRadius: BorderRadius.circular(18),
        border: Border.all(color: p.border.withValues(alpha: 0.85)),
        boxShadow: [
          BoxShadow(
            color: Colors.black.withValues(alpha: 0.03),
            blurRadius: 6,
            offset: const Offset(0, 2),
          ),
        ],
      ),
      child: Row(
        children: [
          Expanded(
            child: Material(
              color: Colors.transparent,
              child: InkWell(
                borderRadius: const BorderRadius.horizontal(
                  left: Radius.circular(18),
                ),
                onTap: () => showUniversalSearchSheet(context),
                child: Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 14),
                  child: Row(
                    children: [
                      Icon(Icons.search_rounded, color: p.textMuted, size: 18),
                      const SizedBox(width: 10),
                      Expanded(
                        child: SgFitText(
                          child: Text(
                            context.l10n.searchVehiclesDriversTripsBookings,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              color: p.textMuted,
                              fontSize: 12,
                              fontWeight: FontWeight.w500,
                            ),
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
          Padding(
            padding: const EdgeInsetsDirectional.only(end: 6),
            child: Tooltip(
              message: context.l10n.filter,
              child: Material(
                color: p.chipBg,
                borderRadius: BorderRadius.circular(10),
                child: InkWell(
                  borderRadius: BorderRadius.circular(10),
                  onTap: () => showUniversalSearchSheet(
                    context,
                    initialShowFilters: true,
                  ),
                  child: Padding(
                    padding: const EdgeInsets.all(7),
                    child: Icon(
                      Icons.tune_rounded,
                      size: 16,
                      color: p.textSecondary,
                    ),
                  ),
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

Future<void> showUniversalSearchSheet(
  BuildContext context, {
  bool initialShowFilters = false,
}) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    showDragHandle: true,
    builder: (ctx) => _UniversalSearchSheet(
      initialShowFilters: initialShowFilters,
    ),
  );
}

class _UniversalSearchSheet extends ConsumerStatefulWidget {
  const _UniversalSearchSheet({this.initialShowFilters = false});
  final bool initialShowFilters;

  @override
  ConsumerState<_UniversalSearchSheet> createState() =>
      _UniversalSearchSheetState();
}

class _UniversalSearchSheetState extends ConsumerState<_UniversalSearchSheet> {
  final _ctrl = TextEditingController();
  List<DashboardSearchHit> _hits = const [];
  bool _loading = false;
  Timer? _debounce;
  String?
      _selectedKind; // null = All, or 'vehicle' | 'driver' | 'trip' | 'booking'
  late bool _showFilters = widget.initialShowFilters;

  static List<(String?, String, IconData)> _categories(AppLocalizations l) => [
        (null, l.all, Icons.apps_rounded),
        ('vehicle', l.vehicles, Icons.local_shipping_outlined),
        ('driver', l.drivers, Icons.badge_outlined),
        ('trip', l.trips, Icons.route_outlined),
        ('booking', l.bookings, Icons.event_note_outlined),
      ];

  static List<(String, String, Color)> _quickStatuses(AppLocalizations l) => [
        ('online', l.online, AppColors.success),
        ('moving', l.moving, AppColors.primary),
        ('idle', l.idle, AppColors.warning),
        ('offline', l.offline, AppColors.error),
      ];

  @override
  void dispose() {
    _debounce?.cancel();
    _ctrl.dispose();
    super.dispose();
  }

  void _onChanged(String q) {
    _debounce?.cancel();
    if (q.trim().length < 2) {
      setState(() {
        _hits = const [];
        _loading = false;
      });
      return;
    }
    _debounce = Timer(const Duration(milliseconds: 320), () async {
      if (!mounted) return;
      setState(() => _loading = true);
      try {
        final hits = await ref.read(dashboardApiProvider).searchUniversal(q);
        if (!mounted) return;
        setState(() {
          _hits = hits;
          _loading = false;
        });
      } catch (_) {
        if (!mounted) return;
        setState(() {
          _hits = const [];
          _loading = false;
        });
      }
    });
  }

  List<DashboardSearchHit> get _filteredHits {
    if (_selectedKind == null) return _hits;
    return _hits.where((h) => h.kind == _selectedKind).toList();
  }

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final bottomInset = MediaQuery.viewInsetsOf(context).bottom;
    final visibleHits = _filteredHits;
    final l10n = context.l10n;
    final kinds = {
      for (final (kind, label, _) in _categories(l10n)) kind: label
    };

    return SafeArea(
      child: Padding(
        padding: EdgeInsets.only(bottom: bottomInset),
        child: SizedBox(
          height: MediaQuery.sizeOf(context).height * 0.72,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
                child: Row(
                  children: [
                    Expanded(
                      child: SgSearchField(
                        controller: _ctrl,
                        autofocus: !widget.initialShowFilters,
                        hintText: context.l10n.plateDriverTripBooking,
                        onChanged: _onChanged,
                      ),
                    ),
                    const SizedBox(width: 8),
                    Tooltip(
                      message: context.l10n.filter,
                      child: Material(
                        color: (_showFilters || _selectedKind != null)
                            ? AppColors.primary.withValues(alpha: 0.12)
                            : p.chipBg,
                        borderRadius: BorderRadius.circular(12),
                        child: InkWell(
                          borderRadius: BorderRadius.circular(12),
                          onTap: () =>
                              setState(() => _showFilters = !_showFilters),
                          child: SizedBox.square(
                            dimension: 48,
                            child: Icon(
                              Icons.tune_rounded,
                              size: 18,
                              color: (_showFilters || _selectedKind != null)
                                  ? AppColors.primary
                                  : p.textSecondary,
                            ),
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
              ),
              if (_loading) const LinearProgressIndicator(minHeight: 2),
              // One scroll for filters and results: above an open keyboard a
              // small phone has no room for both.
              Expanded(
                child: ListView(
                  padding: EdgeInsets.zero,
                  children: [
                    if (_showFilters || _selectedKind != null) ...[
                      SingleChildScrollView(
                        scrollDirection: Axis.horizontal,
                        padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
                        child: Row(
                          children: [
                            for (final (kind, label, icon) in _categories(l10n))
                              Padding(
                                padding:
                                    const EdgeInsetsDirectional.only(end: 8),
                                child: ChoiceChip(
                                  selected: _selectedKind == kind,
                                  onSelected: (_) =>
                                      setState(() => _selectedKind = kind),
                                  avatar: Icon(
                                    icon,
                                    size: 15,
                                    color: _selectedKind == kind
                                        ? AppColors.primary
                                        : p.textSecondary,
                                  ),
                                  label: Text(label),
                                  labelStyle: TextStyle(
                                    fontSize: 12,
                                    fontWeight: FontWeight.w600,
                                    color: _selectedKind == kind
                                        ? AppColors.primary
                                        : p.textPrimary,
                                  ),
                                  selectedColor:
                                      AppColors.primary.withValues(alpha: 0.12),
                                  backgroundColor: p.card,
                                  side: BorderSide(
                                    color: _selectedKind == kind
                                        ? AppColors.primary
                                        : p.border,
                                  ),
                                  visualDensity: VisualDensity.compact,
                                ),
                              ),
                          ],
                        ),
                      ),
                      Padding(
                        padding: const EdgeInsets.fromLTRB(16, 0, 16, 10),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              context.l10n.dashQuickFleetFilter,
                              style: TextStyle(
                                fontSize: 11,
                                fontWeight: FontWeight.w700,
                                color: p.textMuted,
                              ),
                            ),
                            const SizedBox(height: 6),
                            Wrap(
                              spacing: 8,
                              runSpacing: 6,
                              children: [
                                for (final (statusKey, label, color)
                                    in _quickStatuses(l10n))
                                  ActionChip(
                                    onPressed: () {
                                      Navigator.pop(context);
                                      unawaited(
                                        context
                                            .push('/fleet?status=$statusKey'),
                                      );
                                    },
                                    avatar: Container(
                                      width: 8,
                                      height: 8,
                                      decoration: BoxDecoration(
                                        color: color,
                                        shape: BoxShape.circle,
                                      ),
                                    ),
                                    label: Text(label),
                                    labelStyle: TextStyle(
                                      fontSize: 12,
                                      fontWeight: FontWeight.w600,
                                      color: p.textPrimary,
                                    ),
                                    backgroundColor: p.card,
                                    side: BorderSide(color: p.border),
                                    visualDensity: VisualDensity.compact,
                                  ),
                              ],
                            ),
                          ],
                        ),
                      ),
                    ],
                    if (visibleHits.isEmpty)
                      Padding(
                        padding: const EdgeInsets.all(24),
                        child: Text(
                          _ctrl.text.trim().length < 2
                              ? l10n.typeAtLeast2Characters
                              : l10n.noMatches,
                          textAlign: TextAlign.center,
                          style: TextStyle(color: p.textSecondary),
                        ),
                      ),
                    for (final (i, h) in visibleHits.indexed) ...[
                      if (i > 0) const Divider(height: 1),
                      ListTile(
                        leading: Icon(_iconFor(h.kind)),
                        title: Text(h.title),
                        subtitle: Text(
                          '${kinds[h.kind] ?? h.kind} · ${h.subtitle}',
                        ),
                        onTap: () {
                          Navigator.pop(context);
                          unawaited(context.push(h.route));
                        },
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  IconData _iconFor(String kind) => switch (kind) {
        'driver' => Icons.badge_outlined,
        'trip' => Icons.route_outlined,
        'booking' => Icons.event_note_outlined,
        _ => Icons.local_shipping_outlined,
      };
}

class AttentionVehiclesCard extends StatelessWidget {
  const AttentionVehiclesCard({super.key, required this.data});
  final RoleDashboardData data;

  @override
  Widget build(BuildContext context) {
    final items = data.attentionVehicles;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
                child: SgSectionTitle(context.l10n.vehiclesNeedingAttention)),
            TextButton(
              onPressed: () => context.push('/fleet'),
              style: TextButton.styleFrom(
                foregroundColor: AppColors.primary,
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 0),
              ),
              child: Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Text(context.l10n.viewFleet,
                      style: const TextStyle(
                          fontSize: 12, fontWeight: FontWeight.w600)),
                  const SizedBox(width: 2),
                  const Icon(Icons.chevron_right_rounded, size: 16),
                ],
              ),
            ),
          ],
        ),
        const SizedBox(height: 8),
        if (items.isEmpty)
          SgCard(
            padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
            child: Text(
              context.l10n.noVehiclesFlaggedRightNow,
              style: TextStyle(color: context.sg.textSecondary),
            ),
          )
        else
          ChunkedGrid(
            crossAxisCount: 2,
            mainAxisSpacing: 8,
            crossAxisSpacing: 8,
            children: items
                .map(
                  (v) => SgCard(
                    padding: const EdgeInsets.symmetric(
                        horizontal: 12, vertical: 10),
                    onTap: () => context.push('/fleet/vehicles/${v.id}'),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                v.name,
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: TextStyle(
                                  fontSize: 13,
                                  fontWeight: FontWeight.w700,
                                  color: context.sg.textPrimary,
                                ),
                              ),
                            ),
                            Icon(Icons.chevron_right_rounded,
                                size: 14, color: context.sg.textMuted),
                          ],
                        ),
                        const SizedBox(height: 3),
                        Text(
                          v.registrationNumber,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(
                            fontSize: 11,
                            color: context.sg.textSecondary,
                          ),
                        ),
                        const SizedBox(height: 6),
                        StatusBadge(v.status),
                      ],
                    ),
                  ),
                )
                .toList(),
          ),
      ],
    );
  }
}
