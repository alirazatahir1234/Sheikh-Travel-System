import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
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
                onPressed: () => context.push('/fleet/map'),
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

    return ListView(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
      children: [
        if (vehicle.imageUrl != null && vehicle.imageUrl!.trim().isNotEmpty)
          ClipRRect(
            borderRadius: BorderRadius.circular(AppRadii.md),
            child: Image.network(
              vehicle.imageUrl!,
              height: 160,
              width: double.infinity,
              fit: BoxFit.cover,
              // Decode near display size instead of the original upload.
              cacheWidth: 1080,
              errorBuilder: (_, __, ___) => const SizedBox.shrink(),
            ),
          ),
        if (vehicle.imageUrl != null && vehicle.imageUrl!.trim().isNotEmpty)
          const SizedBox(height: 12),
        SgCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      vehicle.name,
                      style: TextStyle(
                        fontSize: 20,
                        fontWeight: FontWeight.w800,
                        color: context.sg.textPrimary,
                      ),
                    ),
                  ),
                  StatusBadge(status.label, color: color),
                ],
              ),
              const SizedBox(height: 4),
              Text(
                vehicle.registrationNumber,
                style: TextStyle(
                  fontSize: 14,
                  color: context.sg.textSecondary,
                  fontWeight: FontWeight.w600,
                ),
              ),
              if (vehicle.make != null || vehicle.model != null) ...[
                const SizedBox(height: 4),
                Text(
                  [
                    vehicle.make,
                    vehicle.model,
                    if (vehicle.year != null) '${vehicle.year}',
                  ].whereType<String>().where((s) => s.isNotEmpty).join(' · '),
                  style: TextStyle(
                    fontSize: 13,
                    color: context.sg.textMuted,
                  ),
                ),
              ],
            ],
          ),
        ),
        const SizedBox(height: 12),
        VehicleCommsButtons(
          phone: vehicle.driverPhone,
          vehicleLabel: vehicle.name,
          compact: true,
        ),
        const SizedBox(height: 12),
        const SgSectionTitle('Live telemetry'),
        const SizedBox(height: 8),
        SgCard(
          child: Column(
            children: [
              _Row(
                'Speed',
                isStale
                    ? '— (offline)'
                    : live != null
                        ? '${live!.speed.toStringAsFixed(0)} km/h'
                        : vehicle.locationSpeed != null
                            ? '${vehicle.locationSpeed!.toStringAsFixed(0)} km/h'
                            : '—',
              ),
              _Row(
                'Ignition',
                isStale
                    ? '—'
                    : (live?.ignition ?? vehicle.engineIgnition) == null
                        ? '—'
                        : (live?.ignition ?? vehicle.engineIgnition)!
                            ? 'On'
                            : 'Off',
              ),
              _Row(
                'Last comms',
                live?.lastUpdated != null
                    ? df.format(TenantTime.inZone(live!.lastUpdated!))
                    : vehicle.locationLastUpdate != null
                        ? df.format(
                            TenantTime.inZone(vehicle.locationLastUpdate!))
                        : '—',
              ),
              _Row(
                'Battery',
                live?.batteryLevel != null
                    ? '${live!.batteryLevel!.toStringAsFixed(0)}%'
                    : '—',
              ),
              _Row('GSM', live?.gsmSignal != null ? '${live!.gsmSignal}' : '—'),
            ],
          ),
        ),
        const SizedBox(height: 16),
        const SgSectionTitle('Assignment'),
        const SizedBox(height: 8),
        SgCard(
          child: Column(
            children: [
              _Row('Driver', vehicle.driverName ?? 'Unassigned'),
              _Row('Phone', vehicle.driverPhone ?? '—'),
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
        _VehicleAssignmentActions(vehicle: vehicle),
      ],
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
