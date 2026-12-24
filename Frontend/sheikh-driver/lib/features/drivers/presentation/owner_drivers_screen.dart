import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/owner_time.dart';
import '../../../core/providers/app_lifecycle_provider.dart';
import '../../../shared/widgets/owner_ui.dart';
import '../../alerts/domain/owner_inbox.dart';
import '../../alerts/presentation/owner_inbox_notifier.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/domain/vehicle_group.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/fleet_hub_screen.dart'
    show showCompanyFilterSheet;
import '../../fleet/presentation/owner/vehicle_words.dart';
import '../../fleet/presentation/widgets/vehicle_comms_buttons.dart';
import '../domain/owner_driver_rows.dart';
import 'owner_drivers_notifier.dart';

/// Drivers tab of the owner: who is where, and one tap to call.
class OwnerDriversScreen extends ConsumerStatefulWidget {
  const OwnerDriversScreen({super.key});

  @override
  ConsumerState<OwnerDriversScreen> createState() => _OwnerDriversScreenState();
}

class _OwnerDriversScreenState extends ConsumerState<OwnerDriversScreen> {
  String _query = '';
  OwnerDriverFilter _filter = OwnerDriverFilter.all;

  /// Load again as soon as this page is in front: when the tab opens, and
  /// when the owner is back from a driver or from the form. Not the push
  /// future, which never ends when the form goes on to the new driver.
  bool _reload = true;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_reload && (ModalRoute.isCurrentOf(context) ?? true)) {
      _reload = false;
      scheduleMicrotask(() {
        if (mounted) unawaited(_refresh());
      });
    }
  }

  Future<void> _refresh() => ref.read(ownerDriversProvider.notifier).refresh();

  void _open(String location) {
    _reload = true;
    unawaited(context.push(location));
  }

  Future<void> _pickFilter() async {
    final picked = await showOwnerSheet<OwnerDriverFilter>(
      context,
      title: context.l10n.owFilters,
      builder: (context) => OwnerSection(
        children: [
          for (final f in OwnerDriverFilter.values)
            Semantics(
              selected: f == _filter,
              child: OwnerRow(
                title: _filterName(context.l10n, f),
                icon: f == _filter
                    ? Icons.radio_button_checked_rounded
                    : Icons.radio_button_off_rounded,
                last: f == OwnerDriverFilter.values.last,
                onTap: () => Navigator.of(context).pop(f),
              ),
            ),
        ],
      ),
    );
    if (picked != null && mounted) setState(() => _filter = picked);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final list = ref.watch(ownerDriversProvider);
    // The inbox changes with every GPS message; only SOS matters here.
    ref.watch(ownerInboxProvider.select(_sosKey));
    final inbox = ref.read(ownerInboxProvider);
    ref.listen<bool>(appForegroundProvider, (prev, next) {
      if (next && prev == false) unawaited(_refresh());
    });
    final canAdd = !list.needsCompany &&
        (ref
                .watch(fleetSessionProvider)
                ?.hasPermission(FleetPermissions.driverCreate) ??
            false);
    final hasList = list.drivers.isNotEmpty;

    return OwnerPage(
      onRefresh: () => Future.wait([
        _refresh(),
        ref.read(ownerInboxProvider.notifier).refresh(),
      ]),
      children: [
        OwnerTitleRow(
          title: l10n.drivers,
          onBack: (ModalRoute.canPopOf(context) ?? false)
              ? () => context.pop()
              : null,
          actions: [
            if (hasList)
              OwnerRoundButton(
                icon: Icons.filter_list_rounded,
                label: l10n.owFilters,
                badge: _filter != OwnerDriverFilter.all,
                onPressed: () => unawaited(_pickFilter()),
              ),
            if (canAdd)
              OwnerButton(
                label: l10n.owAdd,
                icon: Icons.add_rounded,
                kind: OwnerButtonKind.white,
                onPressed: () => _open('/more/drivers/new'),
              ),
          ],
        ),
        if (hasList)
          ..._found(l10n, list, inbox)
        else if (list.needsCompany)
          OwnerEmpty(
            text: l10n.owChooseCompanyDrivers,
            action: l10n.owChooseCompanyButton,
            onAction: () => unawaited(showCompanyFilterSheet(context, ref)),
          )
        else if (list.failed)
          _couldNotLoad(l10n)
        else if (list.complete)
          OwnerEmpty(text: l10n.owNoDriversYet)
        else
          const OwnerSkeleton(),
      ],
    );
  }

  List<Widget> _found(
    AppLocalizations l10n,
    OwnerDriversState list,
    OwnerInboxState inbox,
  ) {
    final all = buildDriverRows(
      list.drivers,
      duty: list.duty ?? const {},
      inbox: inbox.cards,
    );
    final rows = findDrivers(all, query: _query, filter: _filter);
    // Every new driver starts unverified: a company that never verifies
    // anyone would read it on each card.
    final verifies = all.any((r) => r.verified);
    final loading = !list.complete && !list.failed;
    return [
      // Always the second child: a notice above it would restart it while
      // the owner is typing.
      OwnerSearchField(
        hint: l10n.owNameOrPlate,
        initial: _query,
        onChanged: (v) => setState(() => _query = v),
      ),
      if (inbox.failed.contains(InboxSource.sos))
        OwnerNotice(
          text: l10n.owSosCheckFailed,
          tone: OwnerTone.danger,
          action: l10n.owTryAgain,
          onAction: () =>
              unawaited(ref.read(ownerInboxProvider.notifier).refresh()),
        ),
      if (list.failed)
        OwnerNotice(
          text: l10n.owCouldNotLoad,
          action: l10n.owTryAgain,
          onAction: () => unawaited(_refresh()),
        ),
      if (_filter != OwnerDriverFilter.all)
        OwnerNotice(
          text: l10n.owShowingOnly(_filterName(l10n, _filter)),
          tone: OwnerTone.quiet,
          action: l10n.owClear,
          onAction: () => setState(() => _filter = OwnerDriverFilter.all),
        ),
      for (final r in rows)
        _DriverCard(
          key: ValueKey(r.driver.id),
          row: r,
          showNotVerified: verifies,
          onOpen: () => _open('/more/drivers/${r.driver.id}'),
        ),
      if (loading)
        const OwnerSkeleton(cards: 1)
      else if (rows.isEmpty && list.complete)
        // Without today's clock-ins, nobody on duty is not an answer.
        _filter.needsDuty && list.duty == null
            ? _couldNotLoad(l10n)
            : OwnerEmpty(text: l10n.owNoDriverHere),
    ];
  }

  Widget _couldNotLoad(AppLocalizations l10n) => OwnerEmpty(
        text: l10n.owCouldNotLoad,
        action: l10n.owTryAgain,
        onAction: () => unawaited(_refresh()),
      );
}

/// Same text, same SOS on this page.
String _sosKey(OwnerInboxState s) => [
      s.failed.contains(InboxSource.sos),
      for (final c in s.cards)
        if (c.kind == InboxKind.sos) '${c.driverId}/${c.vehicleId}',
    ].join(',');

(String, OwnerTone) _stateWords(AppLocalizations l10n, OwnerDriverState s) =>
    switch (s) {
      OwnerDriverState.notActive => (l10n.owNotActive, OwnerTone.quiet),
      OwnerDriverState.suspended => (l10n.owSuspended, OwnerTone.warn),
      OwnerDriverState.onLeave => (l10n.owOnLeave, OwnerTone.quiet),
      OwnerDriverState.onTrip => (l10n.owOnTrip, OwnerTone.good),
      OwnerDriverState.onDuty => (l10n.owOnDuty, OwnerTone.good),
      OwnerDriverState.offDuty => (l10n.owOffDuty, OwnerTone.quiet),
    };

String _filterName(AppLocalizations l10n, OwnerDriverFilter f) => switch (f) {
      OwnerDriverFilter.all => l10n.owAll,
      OwnerDriverFilter.licence => l10n.owLicenceEndedOrSoon,
      _ => _stateWords(l10n, f.state!).$1,
    };

/// "No signal 3 hours" for a vehicle that is silent, else null.
String? _silence(
  AppLocalizations l10n,
  List<FleetVehicleLocation>? vehicles,
  int vehicleId,
) {
  for (final v in vehicles ?? const <FleetVehicleLocation>[]) {
    if (v.vehicleId != vehicleId) continue;
    final words = VehicleWords.of(l10n, v);
    if (words.group != VehicleGroup.noSignal) return null;
    // The SOS has its own line, with the driver who pressed it.
    return words.sos ? l10n.owNoSignal : words.state;
  }
  return null;
}

class _DriverCard extends ConsumerWidget {
  const _DriverCard({
    super.key,
    required this.row,
    required this.showNotVerified,
    required this.onOpen,
  });

  final OwnerDriverRow row;
  final bool showNotVerified;
  final VoidCallback onOpen;

  static const _gap = 12.0;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = context.l10n;
    final driver = row.driver;
    final vehicle = row.vehicle;
    final vehicleId = driver.assignedVehicleId;
    final canSeeGps = ref
            .watch(fleetSessionProvider)
            ?.hasPermission(FleetPermissions.gpsView) ??
        false;
    final silence = vehicleId == null || !canSeeGps
        ? null
        : ref.watch(
            fleetHubProvider.select(
              (hub) => _silence(l10n, hub.valueOrNull?.locations, vehicleId),
            ),
          );
    final state = row.sos
        ? (l10n.owPressedSosState, OwnerTone.danger)
        : row.state == null
            ? null
            : _stateWords(l10n, row.state!);

    final sub = OwnerText.sub(context);
    TextStyle toned(TextStyle style, OwnerTone tone) =>
        style.copyWith(color: ownerToneText(context, tone));
    final warning = sub.copyWith(fontWeight: FontWeight.w700);
    final lines = <(String, TextStyle)>[
      (
        driver.fullName,
        OwnerText.head(context).copyWith(fontWeight: FontWeight.w800),
      ),
      if (state != null) (state.$1, toned(OwnerText.state(context), state.$2)),
      (joinParts(l10n, [vehicle ?? l10n.owNoVehicle, silence]), sub),
      if (row.licence == OwnerLicence.ended)
        (l10n.owLicenceEnded, toned(warning, OwnerTone.danger)),
      if (row.licence == OwnerLicence.endsSoon)
        (l10n.owLicenceEndsSoon, toned(warning, OwnerTone.warn)),
      if (row.state == OwnerDriverState.suspended && vehicle != null)
        (l10n.owSuspendedHasVehicle(vehicle), toned(warning, OwnerTone.warn)),
      if (showNotVerified && row.notVerified)
        (l10n.owNotVerified, toned(warning, OwnerTone.warn)),
    ];
    final words = Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [for (final (text, style) in lines) Text(text, style: style)],
    );
    if (telUri(driver.phone) == null) {
      return OwnerCard(onTap: onOpen, child: words);
    }
    void call() => unawaited(ownerCall(context, driver.phone));
    return OwnerCard(
      onTap: onOpen,
      child: LayoutBuilder(
        builder: (context, box) {
          final room = box.maxWidth - _CallButton.size - _gap;
          final fits = lines.every(
            (line) => line.$1.split(' ').every(
                  (word) => ownerTextWidth(context, word, line.$2) <= room,
                ),
          );
          if (fits) {
            return Row(
              children: [
                Expanded(child: words),
                const SizedBox(width: _gap),
                _CallButton(
                  label: l10n.owCallName(driver.fullName),
                  onPressed: call,
                ),
              ],
            );
          }
          return Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              words,
              const SizedBox(height: 10),
              OwnerButton(
                label: l10n.owCall,
                icon: Icons.call_rounded,
                kind: OwnerButtonKind.soft,
                onPressed: call,
              ),
            ],
          );
        },
      ),
    );
  }
}

class _CallButton extends StatelessWidget {
  const _CallButton({required this.label, required this.onPressed});

  static const size = 52.0;

  final String label;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    final c = ownerToneColors(context, OwnerTone.good);
    return Semantics(
      button: true,
      label: label,
      child: Material(
        color: c.well,
        borderRadius: BorderRadius.circular(17),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: onPressed,
          child: SizedBox.square(
            dimension: size,
            child: Icon(Icons.call_rounded, size: 24, color: c.ink),
          ),
        ),
      ),
    );
  }
}
