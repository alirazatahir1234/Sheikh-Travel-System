import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/l10n/l10n.dart';
import '../../../../core/l10n/owner_time.dart';
import '../../../../shared/widgets/owner_ui.dart';
import '../../../auth/data/auth_repository.dart';
import '../../domain/fleet_display.dart';
import '../../domain/fleet_models.dart';
import '../../domain/vehicle_group.dart';
import '../fleet_hub_notifier.dart';
import '../fleet_hub_screen.dart' show showCompanyFilterSheet;
import '../fleet_vehicle_filters.dart';
import '../platform_company_filter.dart';
import 'owner_fleet.dart';
import 'vehicle_words.dart';

/// Where the vehicles stand: nothing loaded yet, could not load, the company
/// has none, or there are rows to show. List and map both start from this.
enum VehiclesLoad { loading, failed, none, ready }

VehiclesLoad vehiclesLoadOf(AsyncValue<FleetHubState> async) {
  final hub = async.valueOrNull;
  if (hub == null) {
    return async.hasError ? VehiclesLoad.failed : VehiclesLoad.loading;
  }
  if (hub.locations.isNotEmpty) return VehiclesLoad.ready;
  // Also the moment after a company switch: the old rows are gone already.
  if (hub.isRefreshing) return VehiclesLoad.loading;
  return hub.loadError != null ? VehiclesLoad.failed : VehiclesLoad.none;
}

/// A platform admin looks at the vehicles of every company.
bool watchAllCompanies(WidgetRef ref) =>
    (ref.watch(fleetSessionProvider)?.canCrossTenantVehicles ?? false) &&
    ref.watch(platformCompanyFilterProvider) == null;

/// "Company, driver, vehicle name", without what is empty or said already.
String vehicleWho(
  AppLocalizations l10n,
  FleetVehicleLocation v, {
  required bool withCompany,
}) {
  final driver = v.driverName?.trim() ?? '';
  final name = v.vehicleName.trim();
  return joinParts(l10n, [
    if (withCompany) v.companyName,
    driver.isEmpty ? l10n.owNoDriver : driver,
    if (name.toLowerCase() != vehiclePlate(v).toLowerCase()) name,
  ]);
}

/// Plate and state, who, and where. The state goes under a long plate.
class VehicleLines extends StatelessWidget {
  const VehicleLines({
    super.key,
    required this.vehicle,
    required this.words,
    required this.withCompany,
    this.placeLines,
  });

  final FleetVehicleLocation vehicle;
  final VehicleWords words;
  final bool withCompany;

  /// Most lines for the address; null shows all of it.
  final int? placeLines;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Wrap(
          alignment: WrapAlignment.spaceBetween,
          crossAxisAlignment: WrapCrossAlignment.center,
          spacing: 10,
          children: [
            Text(
              vehiclePlate(vehicle),
              style:
                  OwnerText.head(context).copyWith(fontWeight: FontWeight.w800),
            ),
            Text(
              words.state,
              style: OwnerText.state(context)
                  .copyWith(color: ownerToneText(context, words.tone)),
            ),
          ],
        ),
        Text(
          vehicleWho(context.l10n, vehicle, withCompany: withCompany),
          style: OwnerText.sub(context),
        ),
        if (words.place.isNotEmpty)
          Text(
            words.place,
            maxLines: placeLines,
            overflow: placeLines == null ? null : TextOverflow.ellipsis,
            style: OwnerText.sub(context),
          ),
      ],
    );
  }
}

/// The Vehicles tab: search, four groups, one card per vehicle.
class OwnerVehiclesScreen extends ConsumerStatefulWidget {
  const OwnerVehiclesScreen({super.key, this.group});

  /// Group to open with (from `/fleet?status=`); null shows all.
  final VehicleGroup? group;

  @override
  ConsumerState<OwnerVehiclesScreen> createState() =>
      _OwnerVehiclesScreenState();
}

class _OwnerVehiclesScreenState extends ConsumerState<OwnerVehiclesScreen> {
  late VehicleGroup? _group = widget.group;
  String _search = '';

  // Not the shared filters of [fleetHubProvider]: other screens read those,
  // and a filter set here would shorten their lists too.
  FleetVehicleFilters _filters = FleetVehicleFilters.empty;

  @override
  void didUpdateWidget(OwnerVehiclesScreen old) {
    super.didUpdateWidget(old);
    if (widget.group != old.group) _group = widget.group;
  }

  /// "Plate or driver", or "Search" where two buttons beside the box leave no
  /// room for that. The magnifying glass takes 48 dp.
  String _hint(BuildContext context, double width) {
    final l10n = context.l10n;
    final full = l10n.owPlateOrDriver;
    final needs = ownerTextWidth(context, full, OwnerText.body(context));
    return needs + 60 <= width ? full : l10n.owSearch;
  }

  Future<void> _refresh() => ref.read(fleetHubProvider.notifier).refresh();

  void _openMap() => unawaited(context.push('/fleet/map'));

  Future<void> _openFilters({
    required bool assignments,
    required bool alerts,
  }) async {
    final goAssignments = await showOwnerSheet<bool>(
      context,
      title: context.l10n.owFilters,
      builder: (_) => _FilterSheet(
        initial: _filters,
        onChanged: (f) => setState(() => _filters = f),
        assignments: assignments,
        alerts: alerts,
      ),
    );
    if (goAssignments == true && mounted) {
      unawaited(context.push('/fleet/assignments'));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final async = ref.watch(ownerFleetProvider);
    ref.watch(fleetClockProvider); // "5 min ago" moves on without new data
    final session = ref.watch(fleetSessionProvider);
    final platform = session?.canCrossTenantVehicles ?? false;
    final allCompanies = watchAllCompanies(ref);

    // From the to-do list, like everything else that says "alert" here; the
    // last tracker message alone knows nothing of an open power cut.
    final onList = _filters.alerts == FleetAlertFilter.all || allCompanies
        ? null
        : ref.watch(carsOnListProvider(false));
    final rest = _filters.copyWith(alerts: FleetAlertFilter.all);
    bool fits(FleetVehicleLocation v) =>
        rest.matches(v) &&
        (onList == null ||
            onList.contains(v.vehicleId) ==
                (_filters.alerts == FleetAlertFilter.withAlerts));

    final now = DateTime.now();
    final load = vehiclesLoadOf(async);
    final hub = async.valueOrNull;
    final all = hub?.locations ?? const <FleetVehicleLocation>[];
    final counts = countVehicleGroups(all, now: now);
    final shown = [
      for (final v in all)
        if ((_group == null || vehicleGroupOf(v, now: now) == _group) &&
            fits(v) &&
            matchesFleetSearch(v, _search))
          v,
    ]..sort((a, b) => compareForOwner(a, b, now: now));

    final tight = ownerTight(context);
    final gap = OwnerPage.gap(context);
    final pad = OwnerPage.ownerPadding(context);

    // Opened from an alert or a search, there is a page to return to.
    final onBack =
        (ModalRoute.canPopOf(context) ?? false) ? () => context.pop() : null;
    // The vehicles that went silent first; the ones that never sent anything
    // are nobody's alert and get their own heading.
    final silent = _group == VehicleGroup.noSignal
        ? shown.indexWhere(
            (v) => neverReported(v) && v.status != FleetTrackStatus.sos,
          )
        : -1;

    final head = [
      if (!tight)
        OwnerTitleRow(
          title: l10n.owVehicles,
          onBack: onBack,
          actions: [
            OwnerButton(
              label: l10n.owMap,
              icon: Icons.map_outlined,
              kind: OwnerButtonKind.white,
              onPressed: _openMap,
            ),
          ],
        ),
      if (platform) const _CompanyButton(),
      Row(
        spacing: 8,
        children: [
          if (tight && onBack != null)
            OwnerRoundButton(
              icon: Icons.arrow_back_rounded,
              label: l10n.owBack,
              onPressed: onBack,
            ),
          Expanded(
            child: LayoutBuilder(
              builder: (context, box) => OwnerSearchField(
                hint: _hint(context, box.maxWidth),
                initial: _search,
                onChanged: (q) => setState(() => _search = q),
              ),
            ),
          ),
          OwnerRoundButton(
            icon: Icons.tune_rounded,
            label: l10n.owFilters,
            badge: !_filters.isDefault,
            onPressed: () => _openFilters(
              assignments: session?.canSeeFleetAssignments ?? false,
              alerts: !allCompanies,
            ),
          ),
          if (tight)
            OwnerRoundButton(
              icon: Icons.map_outlined,
              label: l10n.owMap,
              onPressed: _openMap,
            ),
        ],
      ),
      // No zeros while nothing is loaded: they would read as "no vehicles".
      if (load == VehiclesLoad.ready)
        OwnerChoices<VehicleGroup?>(
          selected: _group,
          onPick: (g) => setState(() => _group = g),
          choices: [
            OwnerChoice(null, l10n.owAll, count: all.length),
            OwnerChoice(
              VehicleGroup.moving,
              l10n.owMoving,
              count: counts[VehicleGroup.moving],
              tone: OwnerTone.good,
            ),
            OwnerChoice(
              VehicleGroup.parked,
              l10n.owParked,
              count: counts[VehicleGroup.parked],
              tone: OwnerTone.quiet,
            ),
            OwnerChoice(
              VehicleGroup.noSignal,
              l10n.owNoSignal,
              count: counts[VehicleGroup.noSignal],
              tone: OwnerTone.danger,
            ),
          ],
        ),
      if (load == VehiclesLoad.ready && hub?.loadError != null)
        OwnerNotice(
          text: l10n.owCouldNotCheck(l10n.owSourceVehicles),
          action: l10n.owTryAgain,
          onAction: _refresh,
        ),
      if (!_filters.isDefault)
        OwnerNotice(
          tone: OwnerTone.good,
          text: l10n.owShowingOnly(joinParts(l10n, _names(l10n, _filters))),
          action: l10n.owClear,
          onAction: () => setState(() => _filters = FleetVehicleFilters.empty),
        ),
    ];

    final Widget? instead = switch (load) {
      VehiclesLoad.loading => const OwnerSkeleton(),
      VehiclesLoad.failed => OwnerEmpty(
          text: l10n.owVehiclesNotLoaded,
          action: l10n.owTryAgain,
          onAction: _refresh,
        ),
      VehiclesLoad.none => OwnerEmpty(text: l10n.owNoVehiclesYet),
      VehiclesLoad.ready =>
        shown.isEmpty ? OwnerEmpty(text: l10n.owNoVehicleHere) : null,
    };

    return OwnerPage(
      onRefresh: _refresh,
      slivers: [
        SliverPadding(
          padding: pad.copyWith(bottom: gap),
          sliver: SliverToBoxAdapter(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              spacing: gap,
              children: head,
            ),
          ),
        ),
        SliverPadding(
          padding: pad.copyWith(top: 0),
          sliver: instead != null
              ? SliverToBoxAdapter(child: instead)
              : SliverList.separated(
                  itemCount: shown.length,
                  separatorBuilder: (_, __) => SizedBox(height: gap),
                  itemBuilder: (context, i) {
                    final card = _VehicleCard(
                      key: ValueKey(shown[i].vehicleId),
                      vehicle: shown[i],
                      now: now,
                      withCompany: allCompanies,
                    );
                    if (i != silent) return card;
                    return Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      spacing: gap,
                      children: [
                        Semantics(
                          header: true,
                          child: Text(
                            l10n.owNeverReported,
                            style: OwnerText.head(context),
                          ),
                        ),
                        card,
                      ],
                    );
                  },
                ),
        ),
      ],
    );
  }
}

/// Company name for a platform admin; opens the company list.
class _CompanyButton extends ConsumerWidget {
  const _CompanyButton();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final id = ref.watch(platformCompanyFilterProvider);
    final name = ref
        .watch(adminCompaniesProvider)
        .valueOrNull
        ?.where((c) => c.id == id)
        .firstOrNull
        ?.name;
    return Align(
      alignment: AlignmentDirectional.centerStart,
      child: OwnerButton(
        label: id == null
            ? context.l10n.owAllCompanies
            : name ?? context.l10n.owPickCompany,
        icon: Icons.apartment_rounded,
        kind: OwnerButtonKind.white,
        onPressed: () => unawaited(showCompanyFilterSheet(context, ref)),
      ),
    );
  }
}

class _VehicleCard extends StatelessWidget {
  const _VehicleCard({
    super.key,
    required this.vehicle,
    required this.now,
    required this.withCompany,
  });

  final FleetVehicleLocation vehicle;
  final DateTime now;
  final bool withCompany;

  @override
  Widget build(BuildContext context) {
    final words = VehicleWords.of(context.l10n, vehicle, now: now);
    return Semantics(
      button: true,
      child: OwnerCard(
        onTap: () => context.push('/fleet/vehicles/${vehicle.vehicleId}'),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          spacing: 12,
          children: [
            OwnerWell(icon: words.icon, tone: words.tone),
            Expanded(
              child: VehicleLines(
                vehicle: vehicle,
                words: words,
                withCompany: withCompany,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

Map<FleetIgnitionFilter, String> _engineNames(AppLocalizations l) => {
      FleetIgnitionFilter.all: l.owAll,
      FleetIgnitionFilter.on: l.owOn,
      FleetIgnitionFilter.off: l.owOff,
      FleetIgnitionFilter.unknown: l.owNotReported,
    };

/// "offline" of this filter means "the tracker told no signal strength", which
/// a moving vehicle can have too. It must not read like the group No signal.
Map<FleetSignalFilter, String> _signalNames(AppLocalizations l) => {
      FleetSignalFilter.all: l.owAll,
      FleetSignalFilter.good: l.owGood,
      FleetSignalFilter.weak: l.owWeak,
      FleetSignalFilter.offline: l.owNotReported,
    };

Map<FleetDriverFilter, String> _driverNames(AppLocalizations l) => {
      FleetDriverFilter.all: l.owAll,
      FleetDriverFilter.assigned: l.owHasDriver,
      FleetDriverFilter.unassigned: l.owNoDriver,
    };

Map<FleetAlertFilter, String> _alertNames(AppLocalizations l) => {
      FleetAlertFilter.all: l.owAll,
      FleetAlertFilter.withAlerts: l.owHasAlert,
      FleetAlertFilter.noAlerts: l.owNoAlert,
    };

/// The filters that are on, in words.
List<String> _names(AppLocalizations l, FleetVehicleFilters f) => [
      if (f.ignition != FleetIgnitionFilter.all)
        '${l.owEngine}: ${_engineNames(l)[f.ignition]}',
      if (f.signal != FleetSignalFilter.all)
        '${l.owTrackerSignal}: ${_signalNames(l)[f.signal]}',
      if (f.driver != FleetDriverFilter.all) _driverNames(l)[f.driver]!,
      if (f.alerts != FleetAlertFilter.all) _alertNames(l)[f.alerts]!,
    ];

/// The finer filters of the older fleet screen. Its status filter is missing
/// on purpose: the four boxes on the page are that filter.
class _FilterSheet extends StatefulWidget {
  const _FilterSheet({
    required this.initial,
    required this.onChanged,
    required this.assignments,
    required this.alerts,
  });

  final FleetVehicleFilters initial;

  /// Called on every tap; the list behind the sheet follows at once.
  final ValueChanged<FleetVehicleFilters> onChanged;

  /// Show the way to "Who drives what".
  final bool assignments;

  /// False without a to-do list to ask: all companies together.
  final bool alerts;

  @override
  State<_FilterSheet> createState() => _FilterSheetState();
}

class _FilterSheetState extends State<_FilterSheet> {
  late FleetVehicleFilters _now = widget.initial;

  void _set(FleetVehicleFilters f) {
    setState(() => _now = f);
    widget.onChanged(f);
  }

  Widget _part<T>(
    String title,
    Map<T, String> names,
    T selected,
    ValueChanged<T> onPick,
  ) =>
      Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: 6,
        children: [
          Text(title, style: OwnerText.sub(context)),
          OwnerChoices<T>(
            selected: selected,
            onPick: onPick,
            choices: [
              for (final MapEntry(:key, :value) in names.entries)
                OwnerChoice(key, value),
            ],
          ),
        ],
      );

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      spacing: 14,
      children: [
        _part(
          l.owEngine,
          _engineNames(l),
          _now.ignition,
          (v) => _set(_now.copyWith(ignition: v)),
        ),
        _part(
          l.owDriver,
          _driverNames(l),
          _now.driver,
          (v) => _set(_now.copyWith(driver: v)),
        ),
        if (widget.alerts)
          _part(
            l.owAlerts,
            _alertNames(l),
            _now.alerts,
            (v) => _set(_now.copyWith(alerts: v)),
          ),
        _part(
          l.owTrackerSignal,
          _signalNames(l),
          _now.signal,
          (v) => _set(_now.copyWith(signal: v)),
        ),
        if (widget.assignments)
          OwnerSection(
            children: [
              OwnerRow(
                icon: Icons.people_alt_outlined,
                title: l.owWhoDrivesWhat,
                onTap: () => Navigator.of(context).pop(true),
                last: true,
              ),
            ],
          ),
        OwnerButtonBar(
          buttons: [
            if (!_now.isDefault)
              OwnerButton(
                label: l.owClear,
                kind: OwnerButtonKind.outline,
                onPressed: () => _set(FleetVehicleFilters.empty),
              ),
            OwnerButton(
              label: l.owClose,
              onPressed: () => Navigator.of(context).pop(),
            ),
          ],
        ),
      ],
    );
  }
}
