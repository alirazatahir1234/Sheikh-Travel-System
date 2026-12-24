import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/constants/app_theme.dart';
import '../../../../core/l10n/l10n.dart';
import '../../../../core/l10n/owner_time.dart';
import '../../../../shared/widgets/owner_ui.dart';
import '../../../alerts/domain/owner_inbox.dart';
import '../../../alerts/presentation/owner/inbox_words.dart';
import '../../../alerts/presentation/owner_inbox_notifier.dart';
import '../../../auth/data/auth_repository.dart';
import '../../../auth/domain/auth_models.dart';
import '../../data/fleet_api.dart';
import '../../domain/fleet_display.dart';
import '../../domain/fleet_models.dart';
import '../../domain/vehicle_group.dart';
import '../fleet_hub_notifier.dart';
import '../platform_company_filter.dart';
import '../widgets/live_map_location.dart';
import '../widgets/vehicle_comms_buttons.dart';
import 'vehicle_facts.dart';
import 'vehicle_mini_map.dart';
import 'owner_fleet.dart';
import 'vehicle_words.dart';

typedef _Spot = ({double lat, double lng});

/// About 100 m, so a moving vehicle does not ask again on every GPS message.
_Spot _spotOf(FleetVehicleLocation v) => (
      lat: double.parse(v.latitude!.toStringAsFixed(3)),
      lng: double.parse(v.longitude!.toStringAsFixed(3)),
    );

/// Street name for a position that came without one. Kept in memory only.
final _placeProvider =
    FutureProvider.autoDispose.family<String?, _Spot>((ref, spot) async {
  final info =
      await ref.read(fleetApiProvider).reverseGeocodeInfo(spot.lat, spot.lng);
  final line = info?.displayLine;
  return line == null || isLiveMapCoordsOnlyAddress(line) ? null : line;
});

/// One vehicle for the owner: where it is, how it is, who drives it, and what
/// to do about it. The older, longer screen is behind "More details".
class OwnerVehicleScreen extends ConsumerWidget {
  const OwnerVehicleScreen({super.key, required this.vehicleId});

  final int vehicleId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = context.l10n;
    final id = vehicleId;
    // Only this vehicle: the others change several times a second.
    final hub = ref.watch(
      ownerFleetProvider.select((s) {
        final hub = s.valueOrNull;
        return (
          row: hub?.locations.where((v) => v.vehicleId == id).firstOrNull,
          busy: hub?.isRefreshing ?? !s.hasError,
          failed: s.hasError || hub?.loadError != null,
        );
      }),
    );
    void back() => context.canPop() ? context.pop() : context.go('/fleet');
    void open(String to) => unawaited(context.push(to));

    var v = hub.row;
    if (v == null) {
      return OwnerPage(
        children: [
          OwnerTitleRow(title: l10n.owVehicleName, onBack: back),
          if (hub.busy)
            const OwnerSkeleton()
          else if (hub.failed)
            OwnerNotice(
              text: l10n.owCouldNotLoad,
              action: l10n.owTryAgain,
              onAction: () => _refresh(ref),
            )
          else
            OwnerEmpty(
              text: l10n.owVehicleGone,
              action: l10n.owSeeList,
              onAction: () => context.go('/fleet'),
            ),
        ],
      );
    }

    final session = ref.watch(fleetSessionProvider);
    final canGps = session?.hasPermission(FleetPermissions.gpsView) ?? false;
    // With all companies on screen the server answers these for the admin's
    // own company only.
    final oneCompany = !(session?.canCrossTenantVehicles ?? false) ||
        ref.watch(platformCompanyFilterProvider) != null;
    bool can(String permission) =>
        oneCompany && (session?.hasPermission(permission) ?? false);

    final detail = can(FleetPermissions.vehicleView)
        ? ref.watch(vehicleDetailProvider(id))
        : null;
    final plansFailed = can(FleetPermissions.maintenanceView) &&
        ref.watch(vehicleServicePlansProvider(id).select((p) => p.hasError));
    final sos = ref.watch(
      ownerInboxProvider.select(
        (s) => s.cards
            .where((c) => c.kind == InboxKind.sos && c.vehicleId == id)
            .firstOrNull,
      ),
    );
    final now = ref.watch(fleetClockProvider).valueOrNull ?? DateTime.now();

    final located = hasTracker(v) && v.hasMapCoords;
    final line = cleanAddressLine(v.address);
    if (line == null || isLiveMapCoordsOnlyAddress(line)) {
      final street = canGps && located
          ? ref.watch(_placeProvider(_spotOf(v))).valueOrNull
          : null;
      v = v.copyWith(address: street ?? '');
    }

    final body = [
      if (sos != null)
        OwnerNotice(
          text: InboxWords.of(l10n, sos, now: now).title,
          tone: OwnerTone.hot,
          icon: Icons.sos_rounded,
          action: canGps ? l10n.owOpen : null,
          onAction: () => open('/alerts?vehicleId=$id'),
        ),
      _Heading(vehicle: v, detail: detail?.valueOrNull, now: now),
      if (hub.failed || (detail?.hasError ?? false) || plansFailed)
        OwnerNotice(
          text: l10n.owCouldNotLoad,
          action: l10n.owTryAgain,
          onAction: () => _refresh(ref),
        ),
      _DriverCard(vehicle: v, detail: detail?.valueOrNull),
      VehicleFacts(
        vehicle: v,
        detail: detail?.valueOrNull,
        oneCompany: oneCompany,
        now: now,
      ),
      if (!oneCompany)
        OwnerNotice(text: l10n.owChooseCompany, tone: OwnerTone.quiet),
    ];
    return OwnerPage(
      onRefresh: () => _refresh(ref),
      bottom: canGps
          ? _Bottom(
              vehicle: v,
              onLive: located ? () => open('/fleet/vehicles/$id/live') : null,
              onTrips:
                  oneCompany ? () => open('/fleet/vehicles/$id/history') : null,
            )
          : null,
      slivers: [
        SliverToBoxAdapter(
          child: Column(
            children: [
              _Top(
                vehicle: v,
                located: located,
                onBack: back,
                onMap: canGps ? () => open('/fleet/map?vehicleId=$id') : null,
              ),
              Padding(
                padding: OwnerPage.ownerPadding(context),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    for (final (i, part) in body.indexed) ...[
                      if (i > 0) SizedBox(height: OwnerPage.gap(context)),
                      part,
                    ],
                  ],
                ),
              ),
            ],
          ),
        ),
      ],
    );
  }

  Future<void> _refresh(WidgetRef ref) {
    ref.invalidate(vehicleDetailProvider(vehicleId));
    ref.invalidate(vehicleServicePlansProvider(vehicleId));
    return Future.wait([
      ref.read(fleetHubProvider.notifier).refresh(),
      ref.read(ownerInboxProvider.notifier).refresh(),
    ]);
  }
}

/// Small map, or a plain panel when there is no position, with Back on it.
class _Top extends StatelessWidget {
  const _Top({
    required this.vehicle,
    required this.located,
    required this.onBack,
    required this.onMap,
  });

  final FleetVehicleLocation vehicle;
  final bool located;
  final VoidCallback onBack;
  final VoidCallback? onMap;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final height =
        MediaQuery.sizeOf(context).height * (ownerTight(context) ? .2 : .24);
    final quiet = ownerToneColors(context, OwnerTone.quiet);
    return Stack(
      children: [
        if (located)
          SizedBox(
            height: height,
            width: double.infinity,
            child: Stack(
              fit: StackFit.expand,
              children: [
                ExcludeSemantics(child: VehicleMiniMap(vehicle: vehicle)),
                if (onMap != null)
                  Semantics(
                    button: true,
                    label: l10n.owSeeOnMap,
                    child: Material(
                      type: MaterialType.transparency,
                      child: InkWell(onTap: onMap),
                    ),
                  ),
              ],
            ),
          )
        else
          Container(
            width: double.infinity,
            constraints: const BoxConstraints(minHeight: 80),
            color: quiet.well,
            // Clear of the Back button on both sides, so the text is centred.
            padding: const EdgeInsets.symmetric(horizontal: 72, vertical: 16),
            child: Column(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                Icon(Icons.location_off_outlined, size: 28, color: quiet.ink),
                const SizedBox(height: 6),
                Text(
                  !hasTracker(vehicle)
                      ? l10n.owNoTracker
                      : vehicle.lastUpdated == null
                          ? l10n.owNeverSent
                          : l10n.owNoSignal,
                  textAlign: TextAlign.center,
                  style: OwnerText.body(context).copyWith(color: quiet.ink),
                ),
              ],
            ),
          ),
        PositionedDirectional(
          start: 16,
          top: 16,
          child: OwnerRoundButton(
            icon: Icons.arrow_back_rounded,
            label: l10n.owBack,
            onPressed: onBack,
            raised: true,
          ),
        ),
      ],
    );
  }
}

/// Plate, name, and what it is doing right now.
class _Heading extends StatelessWidget {
  const _Heading({
    required this.vehicle,
    required this.detail,
    required this.now,
  });

  final FleetVehicleLocation vehicle;
  final VehicleDetail? detail;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final words = VehicleWords.of(l10n, vehicle, now: now);
    final ago = agoText(l10n, vehicle.lastUpdated, now: now);
    // "No signal 3 hours" and "Moving, 5 min ago" already say how old it is.
    final aged = words.group == VehicleGroup.noSignal ||
        (ago.isNotEmpty && words.state.contains(ago));
    final about = _about(l10n);
    final where = joinParts(l10n, [words.place, if (!aged) ago]);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(
          header: true,
          child: vehicle.registrationNumber.trim().isEmpty
              ? Text(vehiclePlate(vehicle), style: OwnerText.title(context))
              // A plate stays in one piece.
              : FittedBox(
                  fit: BoxFit.scaleDown,
                  child: Text(
                    vehiclePlate(vehicle),
                    maxLines: 1,
                    style: OwnerText.title(context),
                  ),
                ),
        ),
        if (about.isNotEmpty) Text(about, style: OwnerText.sub(context)),
        const SizedBox(height: 8),
        Wrap(
          spacing: 10,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            Text(
              words.state,
              style: OwnerText.head(context).copyWith(
                fontSize: 20,
                fontWeight: FontWeight.w800,
                color: ownerToneText(context, words.tone),
              ),
            ),
            if (where.isNotEmpty)
              Text(
                where,
                style: OwnerText.state(context).copyWith(
                  fontWeight: FontWeight.w500,
                  color: context.sg.textSecondary,
                ),
              ),
          ],
        ),
      ],
    );
  }

  /// "Blue van, Toyota Hiace", without saying the same thing twice.
  String _about(AppLocalizations l10n) {
    final name = vehicle.vehicleName.trim();
    final model = [detail?.make?.trim(), detail?.model?.trim()]
        .where((s) => s != null && s.isNotEmpty)
        .join(' ');
    bool within(String a, String b) =>
        b.toLowerCase().contains(a.toLowerCase());
    final showModel = !within(model, name);
    final showName =
        name != vehiclePlate(vehicle) && !(showModel && within(name, model));
    return joinParts(l10n, [
      if (showName) name,
      if (showModel) model,
      vehicle.companyName,
    ]);
  }
}

class _DriverCard extends StatelessWidget {
  const _DriverCard({required this.vehicle, required this.detail});

  final FleetVehicleLocation vehicle;
  final VehicleDetail? detail;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final live = vehicle.driverName?.trim() ?? '';
    final recorded = detail?.driverName?.trim() ?? '';
    final name = live.isNotEmpty ? live : recorded;
    // The number on the vehicle's record is only used for the same driver, so
    // a call never goes to the one before.
    final phone = [
      vehicle.driverPhone,
      if (name == recorded) detail?.driverPhone,
    ].where((p) => telUri(p) != null).firstOrNull;
    if (name.isEmpty) {
      return OwnerCard(
        child: Text(
          l10n.owNoDriver,
          style:
              OwnerText.body(context).copyWith(color: context.sg.textSecondary),
        ),
      );
    }
    return OwnerCard(
      child: SizedBox(
        width: double.infinity,
        child: Wrap(
          alignment: WrapAlignment.spaceBetween,
          crossAxisAlignment: WrapCrossAlignment.center,
          spacing: 12,
          runSpacing: 8,
          children: [
            Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(name, style: OwnerText.head(context)),
                Text(l10n.owDriver, style: OwnerText.sub(context)),
              ],
            ),
            if (phone != null)
              OwnerButton(
                label: l10n.owCall,
                icon: Icons.call_rounded,
                onPressed: () => unawaited(ownerCall(context, phone)),
              ),
          ],
        ),
      ),
    );
  }
}

/// "Follow live" and "Past trips"; says why when live cannot be opened.
class _Bottom extends StatelessWidget {
  const _Bottom({
    required this.vehicle,
    required this.onLive,
    required this.onTrips,
  });

  final FleetVehicleLocation vehicle;
  final VoidCallback? onLive;
  final VoidCallback? onTrips;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (onLive == null) ...[
          Text(
            hasTracker(vehicle)
                ? l10n.owFollowNeedsSignal
                : l10n.owFollowNeedsTracker,
            style: OwnerText.sub(context),
          ),
          const SizedBox(height: 8),
        ],
        OwnerButtonBar(
          buttons: [
            OwnerButton(label: l10n.owFollowLive, big: true, onPressed: onLive),
            if (onTrips != null)
              OwnerButton(
                label: l10n.owPastTrips,
                big: true,
                kind: OwnerButtonKind.outline,
                onPressed: onTrips,
              ),
          ],
        ),
      ],
    );
  }
}
