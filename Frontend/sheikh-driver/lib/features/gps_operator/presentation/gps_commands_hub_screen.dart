import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../auth/data/auth_repository.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/vehicle_commands_sheet.dart';
import '../../../shared/widgets/sg_brand_loader.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';

class GpsCommandsHubScreen extends ConsumerWidget {
  const GpsCommandsHubScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(fleetSessionProvider);
    if (session == null || !session.canUseGpsCommands) {
      return Scaffold(
        backgroundColor:
            context.sg.on(const Color(0xFFF2F7F6), context.sg.surface),
        appBar: AppBar(
          title: Text(context.l10n.gpsCommands2),
          backgroundColor: AppColors.primary,
          foregroundColor: Colors.white,
        ),
        body: Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Text(
              context.l10n.deviceCommandsAreRestrictedToSuper,
              textAlign: TextAlign.center,
            ),
          ),
        ),
      );
    }

    final hubAsync = ref.watch(fleetHubProvider);
    final top = MediaQuery.paddingOf(context).top;

    return Scaffold(
      backgroundColor:
          context.sg.on(const Color(0xFFF2F7F6), context.sg.surface),
      body: Column(
        children: [
          Container(
            width: double.infinity,
            padding: EdgeInsets.fromLTRB(16, top + 12, 16, 18),
            decoration: const BoxDecoration(
              gradient: LinearGradient(
                begin: Alignment.topLeft,
                end: Alignment.bottomRight,
                colors: [AppColors.primary, AppColors.primaryDark],
              ),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  context.l10n.gpsCommands2,
                  style: const TextStyle(
                    color: Colors.white,
                    fontSize: 24,
                    fontWeight: FontWeight.w800,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  context.l10n.selectVehicleToManageGpsCommands,
                  style:
                      const TextStyle(color: Color(0xFFE0F2F1), fontSize: 13.5),
                ),
              ],
            ),
          ),
          Expanded(
            child: hubAsync.when(
              loading: () => const Center(child: SgBrandLoader()),
              error: (e, _) => Center(child: Text(ErrorHandler.message(e))),
              data: (hub) {
                final vehicles = hub.locations;
                if (vehicles.isEmpty) {
                  return Center(child: Text(context.l10n.noVehiclesWithGps));
                }
                return ListView.separated(
                  padding: const EdgeInsets.fromLTRB(16, 16, 16, 100),
                  itemCount: vehicles.length,
                  separatorBuilder: (_, __) => const SizedBox(height: 10),
                  itemBuilder: (context, i) {
                    final v = vehicles[i];
                    return _VehiclePickCard(
                      vehicle: v,
                      onTap: () =>
                          showVehicleCommandsSheet(context, v.vehicleId),
                    );
                  },
                );
              },
            ),
          ),
        ],
      ),
    );
  }
}

class _VehiclePickCard extends StatelessWidget {
  const _VehiclePickCard({required this.vehicle, required this.onTap});

  final FleetVehicleLocation vehicle;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final online = vehicle.status == FleetTrackStatus.moving ||
        vehicle.status == FleetTrackStatus.idle ||
        vehicle.status == FleetTrackStatus.parked ||
        vehicle.status == FleetTrackStatus.sos ||
        vehicle.status == FleetTrackStatus.unknown;
    final plate = vehicle.registrationNumber.trim().isNotEmpty
        ? vehicle.registrationNumber
        : vehicle.vehicleName;
    final sub = [
      if (vehicle.vehicleName != plate) vehicle.vehicleName,
      if (vehicle.vehicleType != null && vehicle.vehicleType!.isNotEmpty)
        vehicle.vehicleType!,
    ].join(' • ');

    return Material(
      color: context.sg.on(Colors.white, context.sg.card),
      borderRadius: BorderRadius.circular(16),
      elevation: 1,
      shadowColor: Colors.black12,
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(16),
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Row(
            children: [
              Container(
                width: 48,
                height: 48,
                decoration: BoxDecoration(
                  color: context.sg.on(const Color(0xFFCCFBF1),
                      context.sg.brand.withValues(alpha: 0.14)),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: Icon(
                  Icons.local_shipping_outlined,
                  color: context.sg.ink(AppColors.primaryDark),
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    SgFitText(
                      child: Text(
                        plate,
                        softWrap: true,
                        style: TextStyle(
                          fontWeight: FontWeight.w800,
                          fontSize: 15,
                          color: context.sg.on(
                              const Color(0xFF172033), context.sg.textPrimary),
                        ),
                      ),
                    ),
                    if (sub.isNotEmpty) ...[
                      const SizedBox(height: 2),
                      Text(
                        sub,
                        softWrap: true,
                        style: TextStyle(
                          fontSize: 12,
                          color: context.sg.on(const Color(0xFF64748B),
                              context.sg.textSecondary),
                        ),
                      ),
                    ],
                  ],
                ),
              ),
              const SizedBox(width: 8),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                decoration: BoxDecoration(
                  color: online
                      ? context.sg.on(const Color(0xFFDCFCE7),
                          context.sg.success.withValues(alpha: 0.14))
                      : context.sg
                          .on(const Color(0xFFF1F5F9), context.sg.chipBg),
                  borderRadius: BorderRadius.circular(999),
                ),
                child: Text(
                  online ? context.l10n.online : context.l10n.offline,
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w700,
                    color: online
                        ? context.sg
                            .on(const Color(0xFF16A34A), context.sg.success)
                        : context.sg.on(
                            const Color(0xFF64748B), context.sg.textSecondary),
                  ),
                ),
              ),
              const SizedBox(width: 4),
              Icon(Icons.chevron_right,
                  color: context.sg
                      .on(const Color(0xFF94A3B8), context.sg.textMuted)),
            ],
          ),
        ),
      ),
    );
  }
}
