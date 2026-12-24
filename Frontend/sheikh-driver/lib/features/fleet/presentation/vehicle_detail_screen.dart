import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/format/format.dart';
import '../../../features/auth/data/auth_repository.dart';
import '../../../features/auth/domain/auth_models.dart';
import '../../../features/bookings/presentation/dispatch_pickers.dart';
import '../../../features/drivers/data/drivers_api.dart';
import '../../../features/drivers/presentation/drivers_notifier.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/fleet_api.dart';
import '../domain/fleet_models.dart';
import '../domain/fleet_status.dart';
import 'fleet_hub_notifier.dart';
import 'vehicle_commands_sheet.dart';
import 'widgets/fleet_kpi_strip.dart';
import 'widgets/vehicle_alerts_tab.dart';
import 'widgets/vehicle_comms_buttons.dart';
import 'widgets/vehicle_live_map_tab.dart';
import 'widgets/vehicle_playback_tab.dart';
import '../../../core/time/tenant_time.dart';
import '../../../features/auth/data/session_scope.dart';

final vehicleFuelProvider =
    FutureProvider.autoDispose.family<VehicleFuelSummary, int>((ref, id) {
  if (ref.keepAliveForSessionFor(kDetailCacheTtl) == null) {
    return Future.error(StateError('Not signed in'));
  }
  return ref.watch(fleetApiProvider).getVehicleFuel(id);
});

final vehicleGpsInfoProvider =
    FutureProvider.autoDispose.family<VehicleGpsInfo, int>((ref, id) {
  if (ref.keepAliveForSessionFor(kDetailCacheTtl) == null) {
    return Future.error(StateError('Not signed in'));
  }
  // Super Admin rows carry their company; pass it so the API finds them.
  final tenantId = ref
      .read(fleetHubProvider)
      .valueOrNull
      ?.locations
      .where((v) => v.vehicleId == id)
      .firstOrNull
      ?.tenantId;
  return ref.watch(fleetApiProvider).getVehicleGps(id, tenantId: tenantId);
});

class VehicleDetailScreen extends ConsumerWidget {
  const VehicleDetailScreen({super.key, required this.vehicleId});
  final int vehicleId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(vehicleDetailProvider(vehicleId));
    final hubLocations =
        ref.watch(fleetHubProvider).valueOrNull?.locations ?? const [];
    final hubLoc =
        hubLocations.where((v) => v.vehicleId == vehicleId).firstOrNull;
    final session = ref.watch(fleetSessionProvider);
    final canCommands = session?.canUseGpsCommands ?? false;
    final canPlayback =
        session?.hasPermission(FleetPermissions.gpsView) ?? false;
    final canSeeDeviceTab = session?.canSeeTrackerHardware ?? false;
    final canSeeFuelTab = !(session?.isGpsOperator ?? false) &&
        (session?.hasPermission(FleetPermissions.fuelView) ?? false);

    final tabs = <Tab>[
      const Tab(text: 'Overview'),
      const Tab(text: 'Live'),
      if (canPlayback) const Tab(text: 'Playback'),
      const Tab(text: 'Alerts'),
      if (canSeeFuelTab) const Tab(text: 'Fuel'),
      if (canSeeDeviceTab) const Tab(text: 'Device'),
    ];

    return DefaultTabController(
      length: tabs.length,
      child: Scaffold(
        backgroundColor: context.sg.surface,
        appBar: AppBar(
          title: async.when(
            data: (v) => Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  // Plate primary for fleet ops; name secondary in subtitle.
                  v.registrationNumber.trim().isNotEmpty
                      ? v.registrationNumber
                      : v.name,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(
                    fontWeight: FontWeight.w700,
                    fontSize: 16,
                  ),
                ),
                if (v.registrationNumber.trim().isNotEmpty &&
                    v.name.trim().isNotEmpty)
                  Text(
                    v.name,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      fontSize: 12,
                      fontWeight: FontWeight.w500,
                      color: context.sg.textSecondary,
                    ),
                  ),
              ],
            ),
            loading: () => const Text('Vehicle'),
            error: (_, __) => const Text('Vehicle'),
          ),
          actions: [
            if (hubLoc?.hasMapCoords == true)
              IconButton(
                tooltip: 'Show on map',
                icon: const Icon(Icons.map_outlined),
                onPressed: () =>
                    context.push('/fleet/map?vehicleId=$vehicleId'),
              ),
            if (canCommands)
              IconButton(
                tooltip: 'GPS commands',
                icon: const Icon(Icons.power_settings_new_outlined),
                onPressed: () => showVehicleCommandsSheet(context, vehicleId),
              ),
          ],
          bottom: TabBar(
            isScrollable: true,
            tabs: tabs,
          ),
        ),
        body: async.when(
          loading: () => const Center(child: SgBrandLoader()),
          error: (e, _) => SgErrorView(
            message: ErrorHandler.message(e),
            onRetry: () => ref.invalidate(vehicleDetailProvider(vehicleId)),
          ),
          data: (v) => TabBarView(
            physics: const NeverScrollableScrollPhysics(),
            children: [
              _OverviewTab(vehicle: v, live: hubLoc),
              VehicleLiveMapTab(
                vehicleId: vehicleId,
                vehicle: v,
                live: hubLoc,
                gpsAsync: ref.watch(vehicleGpsInfoProvider(vehicleId)),
                onRetryGps: () =>
                    ref.invalidate(vehicleGpsInfoProvider(vehicleId)),
              ),
              if (canPlayback) VehiclePlaybackTab(vehicleId: vehicleId),
              VehicleAlertsTab(
                vehicleId: vehicleId,
                vehicleName: v.name,
                plate: v.registrationNumber,
              ),
              if (canSeeFuelTab) _FuelTab(vehicleId: vehicleId),
              if (canSeeDeviceTab) _DeviceTab(vehicleId: vehicleId),
            ],
          ),
        ),
      ),
    );
  }
}

class _OverviewTab extends StatelessWidget {
  const _OverviewTab({required this.vehicle, this.live});
  final VehicleDetail vehicle;
  final FleetVehicleLocation? live;

  @override
  Widget build(BuildContext context) {
    // Always compute status from the last-update timestamp so it ages out
    // correctly as time passes. Using live?.status directly keeps a vehicle
    // at "Moving 80 km/h" indefinitely once SignalR stops sending updates.
    final status = resolveFleetStatus(
      speed: live?.speed ?? vehicle.locationSpeed,
      ignition: live?.ignition ?? vehicle.engineIgnition,
      lastUpdated: live?.lastUpdated ?? vehicle.locationLastUpdate,
      hasGps: vehicle.hasGpsDevice,
    );
    final isStale = status == FleetTrackStatus.offline ||
        status == FleetTrackStatus.neverSeen;
    final color = fleetStatusColor(status);
    final df = DateFormat('dd MMM yyyy, HH:mm');

    final lastComms = live?.lastUpdated ?? vehicle.locationLastUpdate;
    final freshness = (!isStale && lastComms != null)
        ? formatRelativeTime(lastComms, l10n: l10nOf(context))
        : null;

    final speedVal = isStale
        ? '—'
        : live != null
            ? '${live!.speed.toStringAsFixed(0)} km/h'
            : vehicle.locationSpeed != null
                ? '${vehicle.locationSpeed!.toStringAsFixed(0)} km/h'
                : '—';
    final ign = live?.ignition ?? vehicle.engineIgnition;
    final ignVal = isStale
        ? '—'
        : ign == null
            ? '—'
            : (ign ? 'On' : 'Off');
    final batVal = live?.batteryLevel != null
        ? '${live!.batteryLevel!.toStringAsFixed(0)}%'
        : '—';
    final gsmVal = live?.gsmSignal != null ? '${live!.gsmSignal}' : '—';
    final lastCommsVal =
        lastComms != null ? df.format(TenantTime.inZone(lastComms)) : '—';

    return ListView(
      padding: const EdgeInsets.fromLTRB(16, 14, 16, 28),
      children: [
        _VehicleHero(
          vehicle: vehicle,
          statusLabel: status.label,
          statusColor: color,
          freshness: freshness,
        ),
        const SizedBox(height: 14),
        _DriverCard(vehicle: vehicle),
        const SizedBox(height: 16),
        const _OverviewLabel('LIVE TELEMETRY'),
        const SizedBox(height: 8),
        Row(
          children: [
            Expanded(
              child: _TeleTile(
                icon: Icons.speed_rounded,
                label: 'Speed',
                value: speedVal,
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: _TeleTile(
                icon: Icons.power_settings_new_rounded,
                label: 'Ignition',
                value: ignVal,
                valueColor: (!isStale && ign == true)
                    ? AppColors.success
                    : context.sg.textSecondary,
              ),
            ),
          ],
        ),
        const SizedBox(height: 10),
        Row(
          children: [
            Expanded(
              child: _TeleTile(
                icon: Icons.battery_charging_full_rounded,
                label: 'Battery',
                value: batVal,
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: _TeleTile(
                icon: Icons.signal_cellular_alt_rounded,
                label: 'GSM',
                value: gsmVal,
              ),
            ),
          ],
        ),
        const SizedBox(height: 10),
        SgCard(
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
          child: Row(
            mainAxisAlignment: MainAxisAlignment.spaceBetween,
            children: [
              Text(
                'Last comms',
                style: TextStyle(fontSize: 13, color: context.sg.textSecondary),
              ),
              Flexible(
                child: Text(
                  lastCommsVal,
                  textAlign: TextAlign.end,
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w700,
                    color: context.sg.textPrimary,
                  ),
                ),
              ),
            ],
          ),
        ),
        if ((vehicle.address != null && vehicle.address!.trim().isNotEmpty) ||
            (vehicle.locationLatitude != null &&
                vehicle.locationLongitude != null)) ...[
          const SizedBox(height: 16),
          const _OverviewLabel('LOCATION'),
          const SizedBox(height: 8),
          _LocationCard(vehicle: vehicle),
        ],
        const SizedBox(height: 16),
        const _OverviewLabel('SERVICE & ODOMETER'),
        const SizedBox(height: 8),
        SgCard(
          child: Column(
            children: [
              _Row('Status', vehicle.status),
              _Row(
                'Mileage',
                vehicle.currentMileage != null
                    ? '${vehicle.currentMileage!.toStringAsFixed(0)} km'
                    : '—',
              ),
              _Row(
                'Next service',
                vehicle.nextServiceDue != null
                    ? df.format(vehicle.nextServiceDue!.toLocal())
                    : '—',
              ),
              if (vehicle.serviceAlert != null &&
                  vehicle.serviceAlert!.isNotEmpty)
                _Row('Service alert', vehicle.serviceAlert!),
            ],
          ),
        ),
        const SizedBox(height: 4),
        _VehicleAssignmentActions(vehicle: vehicle),
      ],
    );
  }
}

/// A small all-caps section label for the vehicle Overview.
class _OverviewLabel extends StatelessWidget {
  const _OverviewLabel(this.text);
  final String text;

  @override
  Widget build(BuildContext context) {
    return Text(
      text,
      style: TextStyle(
        fontSize: 11,
        fontWeight: FontWeight.w700,
        letterSpacing: 0.8,
        color: context.sg.textMuted,
      ),
    );
  }
}

/// Hero: vehicle photo (or a branded placeholder), plate, make/model, status
/// pill and last-update freshness.
class _VehicleHero extends StatelessWidget {
  const _VehicleHero({
    required this.vehicle,
    required this.statusLabel,
    required this.statusColor,
    required this.freshness,
  });

  final VehicleDetail vehicle;
  final String statusLabel;
  final Color statusColor;
  final String? freshness;

  @override
  Widget build(BuildContext context) {
    final descr = [
      vehicle.make,
      vehicle.model,
      if (vehicle.year != null) '${vehicle.year}',
      vehicle.color,
    ].whereType<String>().where((s) => s.trim().isNotEmpty).join(' · ');

    final hasPhoto =
        vehicle.imageUrl != null && vehicle.imageUrl!.trim().isNotEmpty;

    Widget placeholder() => Container(
          decoration: const BoxDecoration(
            gradient: LinearGradient(
              begin: Alignment.topLeft,
              end: Alignment.bottomRight,
              colors: [AppColors.primary, AppColors.primaryDark],
            ),
          ),
          child: Center(
            child: Icon(
              Icons.airport_shuttle_rounded,
              size: 92,
              color: Colors.white.withValues(alpha: 0.22),
            ),
          ),
        );

    return ClipRRect(
      borderRadius: BorderRadius.circular(18),
      child: SizedBox(
        height: 200,
        width: double.infinity,
        child: Stack(
          fit: StackFit.expand,
          children: [
            if (hasPhoto)
              Image.network(
                vehicle.imageUrl!,
                fit: BoxFit.cover,
                cacheWidth: 1080,
                errorBuilder: (_, __, ___) => placeholder(),
              )
            else
              placeholder(),
            const DecoratedBox(
              decoration: BoxDecoration(
                gradient: LinearGradient(
                  begin: Alignment.bottomCenter,
                  end: Alignment.center,
                  colors: [Color(0xCC0A1E1D), Color(0x000A1E1D)],
                ),
              ),
            ),
            Positioned(
              top: 12,
              right: 12,
              child: Container(
                padding:
                    const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
                decoration: BoxDecoration(
                  color: Colors.white.withValues(alpha: 0.92),
                  borderRadius: BorderRadius.circular(AppRadii.pill),
                ),
                child: ConstrainedBox(
                  // Cap the pill so a long Urdu/Arabic status label can't push
                  // off-screen and clip the hero.
                  constraints: const BoxConstraints(maxWidth: 180),
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Container(
                        width: 7,
                        height: 7,
                        decoration: BoxDecoration(
                          color: statusColor,
                          shape: BoxShape.circle,
                        ),
                      ),
                      const SizedBox(width: 6),
                      Flexible(
                        child: Text(
                          statusLabel,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(
                            fontSize: 11,
                            fontWeight: FontWeight.w700,
                            color: Color(0xFF51625F),
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
            Positioned(
              left: 14,
              right: 14,
              bottom: 12,
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.end,
                children: [
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Text(
                          vehicle.registrationNumber.isNotEmpty
                              ? vehicle.registrationNumber
                              : vehicle.name,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(
                            fontSize: 22,
                            fontWeight: FontWeight.w800,
                            color: Colors.white,
                            letterSpacing: -0.2,
                          ),
                        ),
                        if (descr.isNotEmpty) ...[
                          const SizedBox(height: 2),
                          Text(
                            descr,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 12,
                              color: Colors.white.withValues(alpha: 0.82),
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                  if (freshness != null)
                    Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 10,
                        vertical: 5,
                      ),
                      decoration: BoxDecoration(
                        color: Colors.white.withValues(alpha: 0.16),
                        borderRadius: BorderRadius.circular(AppRadii.pill),
                      ),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          const Icon(Icons.schedule_rounded,
                              size: 13, color: Colors.white),
                          const SizedBox(width: 5),
                          Text(
                            freshness!,
                            style: const TextStyle(
                              fontSize: 11,
                              fontWeight: FontWeight.w600,
                              color: Colors.white,
                            ),
                          ),
                        ],
                      ),
                    ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Driver row with call / WhatsApp actions.
class _DriverCard extends StatelessWidget {
  const _DriverCard({required this.vehicle});
  final VehicleDetail vehicle;

  @override
  Widget build(BuildContext context) {
    final name = vehicle.driverName?.trim();
    final hasDriver = name != null && name.isNotEmpty;
    final phone = vehicle.driverPhone?.trim();
    final hasPhone = phone != null && phone.isNotEmpty;

    return SgCard(
      padding: const EdgeInsets.all(14),
      child: Row(
        children: [
          Container(
            width: 46,
            height: 46,
            alignment: Alignment.center,
            decoration: BoxDecoration(
              color: AppColors.primary.withValues(alpha: 0.10),
              shape: BoxShape.circle,
            ),
            child: hasDriver
                ? Text(
                    name.substring(0, 1).toUpperCase(),
                    style: const TextStyle(
                      fontSize: 17,
                      fontWeight: FontWeight.w700,
                      color: AppColors.primary,
                    ),
                  )
                : const Icon(Icons.person_outline_rounded,
                    color: AppColors.primary),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  hasDriver ? name : 'Unassigned',
                  style: TextStyle(
                    fontSize: 15,
                    fontWeight: FontWeight.w700,
                    color: context.sg.textPrimary,
                  ),
                ),
                const SizedBox(height: 1),
                Text(
                  hasPhone ? 'Driver · $phone' : 'No driver phone',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 12,
                    color: context.sg.textSecondary,
                  ),
                ),
              ],
            ),
          ),
          _CommsIcon(
            icon: Icons.call_rounded,
            tooltip: 'Call driver',
            enabled: hasPhone,
            onTap: () => unawaited(launchPhoneCall(phone)),
          ),
          const SizedBox(width: 8),
          _CommsIcon(
            icon: Icons.chat_rounded,
            tooltip: 'WhatsApp driver',
            enabled: hasPhone,
            onTap: () => unawaited(launchWhatsApp(phone)),
          ),
        ],
      ),
    );
  }
}

class _CommsIcon extends StatelessWidget {
  const _CommsIcon({
    required this.icon,
    required this.tooltip,
    required this.enabled,
    required this.onTap,
  });

  final IconData icon;
  final String tooltip;
  final bool enabled;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final color = enabled ? AppColors.primary : context.sg.textMuted;
    return Semantics(
      button: true,
      enabled: enabled,
      label: tooltip,
      child: Material(
        color: Colors.transparent,
        shape: RoundedRectangleBorder(
          side: BorderSide(color: context.sg.border),
          borderRadius: BorderRadius.circular(11),
        ),
        child: InkWell(
          borderRadius: BorderRadius.circular(11),
          onTap: enabled ? onTap : null,
          child: SizedBox(
            width: 40,
            height: 40,
            child: Icon(icon, size: 18, color: color),
          ),
        ),
      ),
    );
  }
}

/// One live-telemetry tile (icon, label, big value).
class _TeleTile extends StatelessWidget {
  const _TeleTile({
    required this.icon,
    required this.label,
    required this.value,
    this.valueColor,
  });

  final IconData icon;
  final String label;
  final String value;
  final Color? valueColor;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: context.sg.card,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: context.sg.border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(icon, size: 15, color: context.sg.textSecondary),
              const SizedBox(width: 6),
              Text(
                label,
                style: TextStyle(
                  fontSize: 11,
                  fontWeight: FontWeight.w600,
                  color: context.sg.textSecondary,
                ),
              ),
            ],
          ),
          const SizedBox(height: 6),
          Text(
            value,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 19,
              fontWeight: FontWeight.w800,
              color: valueColor ?? context.sg.textPrimary,
            ),
          ),
        ],
      ),
    );
  }
}

/// Last known address + coordinates.
class _LocationCard extends StatelessWidget {
  const _LocationCard({required this.vehicle});
  final VehicleDetail vehicle;

  @override
  Widget build(BuildContext context) {
    final addr = vehicle.address?.trim();
    final hasAddr = addr != null && addr.isNotEmpty;
    final lat = vehicle.locationLatitude;
    final lng = vehicle.locationLongitude;
    final coords = (lat != null && lng != null)
        ? '${lat.toStringAsFixed(3)}, ${lng.toStringAsFixed(3)}'
        : null;

    return SgCard(
      padding: const EdgeInsets.all(14),
      child: Row(
        children: [
          Container(
            width: 40,
            height: 40,
            alignment: Alignment.center,
            decoration: BoxDecoration(
              color: AppColors.primary.withValues(alpha: 0.10),
              borderRadius: BorderRadius.circular(11),
            ),
            child: const Icon(Icons.location_on_rounded,
                size: 20, color: AppColors.primary),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  hasAddr ? addr : (coords ?? '—'),
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w600,
                    color: context.sg.textPrimary,
                  ),
                ),
                if (coords != null) ...[
                  const SizedBox(height: 2),
                  Text(
                    '$coords · Last known location',
                    style: TextStyle(
                      fontSize: 11,
                      color: context.sg.textMuted,
                    ),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _VehicleAssignmentActions extends ConsumerStatefulWidget {
  const _VehicleAssignmentActions({required this.vehicle});
  final VehicleDetail vehicle;

  @override
  ConsumerState<_VehicleAssignmentActions> createState() =>
      _VehicleAssignmentActionsState();
}

class _VehicleAssignmentActionsState
    extends ConsumerState<_VehicleAssignmentActions> {
  bool _busy = false;

  VehicleDetail get vehicle => widget.vehicle;

  bool _canAssign(FleetSession? session) {
    if (session == null || session.isGpsOperator) return false;
    return session.hasPermission(FleetPermissions.driverAssign) ||
        session.hasPermission(FleetPermissions.vehicleUpdate);
  }

  void _invalidate({int? driverId}) {
    ref.invalidate(vehicleDetailProvider(vehicle.id));
    ref.invalidate(fleetHubProvider);
    if (driverId != null) {
      ref.invalidate(driverDetailProvider(driverId));
    }
  }

  Future<void> _assign() async {
    if (_busy || !_canAssign(ref.read(fleetSessionProvider))) return;

    final status = vehicle.status.trim().toLowerCase();
    if (status == 'draft' ||
        status == '5' ||
        status == 'retired' ||
        status == '4' ||
        status == 'maintenance' ||
        status == '3') {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              'Vehicle status “${vehicle.status}” cannot be assigned.',
            ),
          ),
        );
      }
      return;
    }

    if (vehicle.driverId != null) {
      final ok = await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: const Text('Reassign driver?'),
          content: Text(
            'This vehicle is assigned to ${vehicle.driverName ?? 'another driver'}. '
            'Continue and transfer?',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(ctx, false),
              child: const Text('Cancel'),
            ),
            FilledButton(
              onPressed: () => Navigator.pop(ctx, true),
              child: const Text('Transfer'),
            ),
          ],
        ),
      );
      if (ok != true || !mounted) return;
    }

    final driverId = await pickDriverId(
      context,
      ref,
      pickerContext: AssignPickerContext.vehicle,
      excludeDriverId: vehicle.driverId,
      requireVerified: true,
    );
    if (driverId == null || !mounted) return;

    setState(() => _busy = true);
    try {
      await ref.read(fleetApiProvider).assignDriver(vehicle.id, driverId);
      _invalidate(driverId: driverId);
      if (vehicle.driverId != null) {
        _invalidate(driverId: vehicle.driverId);
      }
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Driver assigned')),
        );
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _unassign() async {
    final driverId = vehicle.driverId;
    if (_busy ||
        driverId == null ||
        !_canAssign(ref.read(fleetSessionProvider))) {
      return;
    }

    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Unassign driver?'),
        content: Text(
          '${vehicle.driverName ?? 'This driver'} will be removed from ${vehicle.name}.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(ctx, true),
            child: const Text('Unassign'),
          ),
        ],
      ),
    );
    if (ok != true) return;

    setState(() => _busy = true);
    try {
      await ref.read(driversApiProvider).unassignVehicle(driverId);
      _invalidate(driverId: driverId);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Driver unassigned')),
        );
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final session = ref.watch(fleetSessionProvider);
    if (!_canAssign(session)) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.only(top: 12),
      child: Row(
        children: [
          Expanded(
            child: FilledButton.icon(
              onPressed: _busy ? null : _assign,
              icon: _busy
                  ? const SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : const Icon(Icons.person_add_alt_1_outlined),
              label: Text(vehicle.driverId != null ? 'Reassign' : 'Assign'),
            ),
          ),
          if (vehicle.driverId != null) ...[
            const SizedBox(width: 10),
            Expanded(
              child: OutlinedButton.icon(
                onPressed: _busy ? null : _unassign,
                icon: const Icon(Icons.link_off_outlined),
                label: const Text('Unassign'),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class _FuelTab extends ConsumerWidget {
  const _FuelTab({required this.vehicleId});
  final int vehicleId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(vehicleFuelProvider(vehicleId));
    final df = DateFormat('dd MMM yyyy');

    return async.when(
      loading: () => const Center(child: SgBrandLoader()),
      error: (e, _) => _ErrorRetry(
        error: e,
        onRetry: () => ref.invalidate(vehicleFuelProvider(vehicleId)),
      ),
      data: (summary) {
        return ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
          children: [
            SgCard(
              child: Row(
                children: [
                  Expanded(
                    child: _Kpi(
                      'Liters',
                      summary.totalLiters.toStringAsFixed(0),
                    ),
                  ),
                  Expanded(
                    child: _Kpi(
                      'Cost',
                      summary.totalCost.toStringAsFixed(0),
                    ),
                  ),
                  Expanded(
                    child: _Kpi('Fills', '${summary.totalCount}'),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 12),
            if (summary.items.isEmpty)
              const Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: Text('No fuel logs.')),
              )
            else
              ...summary.items.take(12).map(
                (f) {
                  final maxLiters = summary.items
                      .map((e) => e.liters)
                      .fold<double>(0, (a, b) => a > b ? a : b);
                  final frac = maxLiters > 0 ? f.liters / maxLiters : 0;
                  return Padding(
                    padding: const EdgeInsets.only(bottom: 8),
                    child: SgCard(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            '${f.liters.toStringAsFixed(1)} L · PKR ${f.totalCost.toStringAsFixed(0)}',
                            style: const TextStyle(fontWeight: FontWeight.w700),
                          ),
                          const SizedBox(height: 6),
                          LinearProgressIndicator(
                            value: frac.toDouble(),
                            backgroundColor: context.sg.border,
                            color: AppColors.warning,
                          ),
                          const SizedBox(height: 4),
                          Text(
                            '${df.format(f.fuelDate.toLocal())}'
                            '${f.station != null ? ' · ${f.station}' : ''}',
                            style: TextStyle(
                              fontSize: 12,
                              color: context.sg.textSecondary,
                            ),
                          ),
                        ],
                      ),
                    ),
                  );
                },
              ),
            TextButton(
              onPressed: () => context.push('/fuel'),
              child: const Text('Open fuel logs'),
            ),
          ],
        );
      },
    );
  }
}

class _Kpi extends StatelessWidget {
  const _Kpi(this.label, this.value);
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Column(
      children: [
        Text(
          value,
          style: const TextStyle(
            fontSize: 18,
            fontWeight: FontWeight.w800,
            color: AppColors.primary,
          ),
        ),
        Text(
          label,
          style: TextStyle(fontSize: 12, color: context.sg.textMuted),
        ),
      ],
    );
  }
}

class _ErrorRetry extends StatelessWidget {
  const _ErrorRetry({required this.error, required this.onRetry});
  final Object error;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    return SgErrorView(
      message: ErrorHandler.message(error),
      onRetry: onRetry,
    );
  }
}

class _Row extends StatelessWidget {
  const _Row(this.label, this.value);
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 110,
            child: Text(
              label,
              style: TextStyle(
                fontSize: 13,
                color: context.sg.textMuted,
              ),
            ),
          ),
          Expanded(
            child: Text(
              value,
              style: TextStyle(
                fontSize: 13,
                fontWeight: FontWeight.w600,
                color: context.sg.textPrimary,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _DeviceTab extends ConsumerWidget {
  const _DeviceTab({required this.vehicleId});
  final int vehicleId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(vehicleGpsInfoProvider(vehicleId));
    final session = ref.watch(fleetSessionProvider);
    final canCommands = session?.canUseGpsCommands ?? false;

    final df = DateFormat('dd MMM yyyy, HH:mm');
    return async.when(
      loading: () => const Center(child: SgBrandLoader()),
      error: (e, _) => _ErrorRetry(
        error: e,
        onRetry: () => ref.invalidate(vehicleGpsInfoProvider(vehicleId)),
      ),
      data: (info) => ListView(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
        children: [
          const SgSectionTitle('Diagnostics'),
          const SizedBox(height: 8),
          SgCard(
            child: Column(
              children: [
                _Row('Device', info.deviceName ?? info.uniqueId ?? '—'),
                _Row('IMEI / Unique ID', info.uniqueId ?? '—'),
                _Row('SIM', info.simNumber ?? '—'),
                _Row('Model', info.modelName ?? info.brandName ?? '—'),
                _Row('Status', info.gpsOnline ? 'Online' : 'Offline'),
                _Row(
                  'Battery',
                  info.batteryLevel != null
                      ? '${info.batteryLevel!.toStringAsFixed(0)}%'
                      : '—',
                ),
                _Row('GSM signal', '${info.gsmSignal ?? '—'}'),
                _Row(
                  'Last packet',
                  info.lastUpdate != null
                      ? df.format(TenantTime.inZone(info.lastUpdate!))
                      : '—',
                ),
              ],
            ),
          ),
          const SizedBox(height: 12),
          if (canCommands)
            FilledButton.icon(
              onPressed: () => showVehicleCommandsSheet(context, vehicleId),
              icon: const Icon(Icons.power_settings_new),
              label: const Text('Device commands'),
            ),
          const SizedBox(height: 8),
          OutlinedButton.icon(
            onPressed: () => context.push('/fleet/vehicles/$vehicleId/device'),
            icon: const Icon(Icons.sensors),
            label: const Text('Full device health screen'),
          ),
        ],
      ),
    );
  }
}
