import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../features/auth/data/auth_repository.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../fleet/domain/fleet_status.dart';
import '../../fleet/presentation/vehicle_commands_sheet.dart';
import '../../fleet/presentation/vehicle_detail_screen.dart';
import '../../../core/time/tenant_time.dart';
import '../../../core/l10n/l10n.dart';

class DeviceHealthScreen extends ConsumerWidget {
  const DeviceHealthScreen({super.key, required this.vehicleId});
  final int vehicleId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final gpsAsync = ref.watch(vehicleGpsInfoProvider(vehicleId));
    final session = ref.watch(fleetSessionProvider);
    final canCommands = session?.canUseGpsCommands ?? false;
    final df = DateFormat('dd MMM yyyy, HH:mm');

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.deviceHealth),
        actions: [
          if (canCommands)
            IconButton(
              tooltip: context.l10n.commands,
              icon: const Icon(Icons.power_settings_new_outlined),
              onPressed: () => showVehicleCommandsSheet(context, vehicleId),
            ),
        ],
      ),
      body: gpsAsync.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => SgErrorView(
          message: ErrorHandler.message(e),
          onRetry: () => ref.invalidate(vehicleGpsInfoProvider(vehicleId)),
        ),
        data: (info) {
          final seen = info.lastSeenAt ?? info.lastUpdate;
          // SG-04: once the tracker is offline/stale, do not present cached
          // speed and ignition as current. The raw values are the last ones
          // Traccar saw and could be days old.
          final ageMs = seen == null
              ? double.nan
              : DateTime.now().difference(seen).inMilliseconds.toDouble();
          final isStale = !info.gpsOnline ||
              seen == null ||
              ageMs.isNaN ||
              ageMs > offlineStaleMs;
          return ListView(
            padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
            children: [
              SgSectionTitle(context.l10n.tracker),
              const SizedBox(height: 8),
              SgCard(
                child: Column(
                  children: [
                    _row(context, context.l10n.device,
                        info.deviceName ?? info.uniqueId ?? '—'),
                    _row(context, context.l10n.imeiUniqueId,
                        info.uniqueId ?? '—'),
                    _row(context, context.l10n.model,
                        info.modelName ?? info.brandName ?? '—'),
                    _row(
                        context,
                        context.l10n.status,
                        info.gpsOnline
                            ? context.l10n.online
                            : context.l10n.offline),
                    _row(
                      context,
                      context.l10n.lastSeen2,
                      seen != null ? df.format(TenantTime.inZone(seen)) : '—',
                    ),
                    _row(
                      context,
                      context.l10n.battery,
                      info.batteryLevel != null
                          ? '${info.batteryLevel!.toStringAsFixed(0)}%'
                          : '—',
                    ),
                    _row(context, context.l10n.gsmSignal,
                        '${info.gsmSignal ?? '—'}'),
                    _row(
                      context,
                      context.l10n.speed,
                      isStale
                          ? '—'
                          : '${info.speed?.toStringAsFixed(0) ?? '—'} km/h',
                    ),
                    _row(
                      context,
                      context.l10n.ignition,
                      isStale || info.lastIgnition == null
                          ? '—'
                          : (info.lastIgnition!
                              ? context.l10n.onLabel
                              : context.l10n.offLabel),
                    ),
                    _row(
                      context,
                      context.l10n.odometer,
                      info.totalDistanceKm != null
                          ? '${info.totalDistanceKm!.toStringAsFixed(1)} km'
                          : '—',
                    ),
                    _row(context, context.l10n.address, info.address ?? '—'),
                  ],
                ),
              ),
              const SizedBox(height: 16),
              if (canCommands)
                FilledButton.icon(
                  onPressed: () => showVehicleCommandsSheet(context, vehicleId),
                  icon: const Icon(Icons.terminal_rounded),
                  label: Text(context.l10n.deviceCommands),
                ),
            ],
          );
        },
      ),
    );
  }

  Widget _row(BuildContext context, String label, String value) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: Row(
        children: [
          Expanded(
            child: Text(
              label,
              style: TextStyle(color: context.sg.textSecondary),
            ),
          ),
          Flexible(
            child: Text(
              value,
              textAlign: TextAlign.end,
              style: TextStyle(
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
