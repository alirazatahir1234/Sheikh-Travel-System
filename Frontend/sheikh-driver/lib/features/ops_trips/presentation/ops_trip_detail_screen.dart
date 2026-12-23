import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../features/bookings/presentation/dispatch_pickers.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/ops_trips_api.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import 'ops_trips_notifier.dart';
import 'widgets/client_link_sheet.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';

class OpsTripDetailScreen extends ConsumerWidget {
  const OpsTripDetailScreen({super.key, required this.tripId});
  final int tripId;

  Future<void> _assignDriver(BuildContext context, WidgetRef ref) async {
    final driverId = await pickDriverId(
      context,
      ref,
      pickerContext: AssignPickerContext.trip,
    );
    if (driverId == null) return;
    try {
      await ref.read(opsTripsApiProvider).assignDriver(tripId, driverId);
      ref.invalidate(opsTripDetailProvider(tripId));
      unawaited(ref.read(opsTripsProvider.notifier).refresh());
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.l10n.driverAssigned)),
        );
      }
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ErrorHandler.message(e))));
      }
    }
  }

  Future<void> _assignVehicle(BuildContext context, WidgetRef ref) async {
    final vehicleId = await pickVehicleId(
      context,
      ref,
      pickerContext: AssignPickerContext.trip,
    );
    if (vehicleId == null) return;
    try {
      await ref.read(opsTripsApiProvider).assignVehicle(tripId, vehicleId);
      ref.invalidate(opsTripDetailProvider(tripId));
      unawaited(ref.read(opsTripsProvider.notifier).refresh());
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.l10n.vehicleAssigned)),
        );
      }
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ErrorHandler.message(e))));
      }
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(opsTripDetailProvider(tripId));
    final df = DateFormat('dd MMM yyyy, HH:mm');
    final canShareWithCustomer = ref
            .watch(fleetSessionProvider)
            ?.hasPermission(FleetPermissions.tripAssign) ??
        false;

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(title: Text(context.l10n.tripDetail)),
      body: async.when(
        loading: () => const Center(child: SgBrandLoader()),
        error: (e, _) => Center(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(ErrorHandler.message(e)),
              FilledButton(
                onPressed: () => ref.invalidate(opsTripDetailProvider(tripId)),
                child: Text(context.l10n.retry),
              ),
            ],
          ),
        ),
        data: (t) => ListView(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
          children: [
            SgCard(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          t.tripNumber,
                          style: const TextStyle(
                            fontSize: 18,
                            fontWeight: FontWeight.w800,
                          ),
                        ),
                      ),
                      StatusBadge(t.status),
                    ],
                  ),
                  if (t.tripName.isNotEmpty) ...[
                    const SizedBox(height: 4),
                    Text(t.tripName),
                  ],
                  const SizedBox(height: 8),
                  Text(
                    t.customerName ?? context.l10n.customer2,
                    style: TextStyle(
                      fontWeight: FontWeight.w600,
                      color: context.sg.textSecondary,
                    ),
                  ),
                  Text(
                    df.format(t.plannedStart.toLocal()),
                    style: TextStyle(
                      fontSize: 12,
                      color: context.sg.textMuted,
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 12),
            SgSectionTitle(context.l10n.route),
            const SizedBox(height: 8),
            SgCard(
              child: Column(
                children: [
                  _Row(context.l10n.pickup, t.pickupAddress ?? '—'),
                  _Row(context.l10n.destination, t.destinationAddress ?? '—'),
                  _Row(context.l10n.route, t.routeName ?? '—'),
                  _Row(context.l10n.type, t.tripType),
                  _Row(context.l10n.priority, t.priority),
                  _Row(context.l10n.passengers, '${t.passengerCount}'),
                ],
              ),
            ),
            const SizedBox(height: 12),
            SgSectionTitle(context.l10n.assignment),
            const SizedBox(height: 8),
            SgCard(
              child: Column(
                children: [
                  _Row(
                    context.l10n.driver,
                    t.driverName ?? context.l10n.unassigned,
                    onTap: t.driverId != null
                        ? () => context.push('/more/drivers/${t.driverId}')
                        : null,
                  ),
                  _Row(
                    context.l10n.vehicleIdLabel,
                    t.vehicleName ?? context.l10n.unassigned,
                    onTap: t.vehicleId != null
                        ? () => context.push('/fleet/vehicles/${t.vehicleId}')
                        : null,
                  ),
                  _Row('GPS',
                      t.gpsOnline ? context.l10n.online : context.l10n.offline),
                  _Row(context.l10n.openAlerts, '${t.openAlertCount}'),
                  if (t.driverNotes != null && t.driverNotes!.isNotEmpty)
                    _Row(context.l10n.attendanceNotes, t.driverNotes!),
                ],
              ),
            ),
            const SizedBox(height: 12),
            Row(
              children: [
                Expanded(
                  child: OutlinedButton.icon(
                    onPressed: () => _assignDriver(context, ref),
                    icon: const Icon(Icons.person_add_alt_1_outlined),
                    label: Text(context.l10n.assignDriver),
                  ),
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: OutlinedButton.icon(
                    onPressed: () => _assignVehicle(context, ref),
                    icon: const Icon(Icons.local_shipping_outlined),
                    label: Text(context.l10n.assignVehicle),
                  ),
                ),
              ],
            ),
            if (canShareWithCustomer) ...[
              const SizedBox(height: 8),
              OutlinedButton.icon(
                onPressed: () => showClientLinkSheet(context, tripId),
                icon: const Icon(Icons.share_location_outlined),
                label: Text(context.l10n.clientLinkTitle),
              ),
            ],
            if (t.timeline.isNotEmpty) ...[
              const SizedBox(height: 12),
              SgSectionTitle(context.l10n.timeline),
              const SizedBox(height: 8),
              SgCard(
                child: Column(
                  children: [
                    for (final e in t.timeline)
                      ListTile(
                        dense: true,
                        contentPadding: EdgeInsets.zero,
                        title: Text(
                          e.toStatus,
                          style: const TextStyle(fontWeight: FontWeight.w600),
                        ),
                        subtitle: Text(
                          [
                            df.format(e.changedAtUtc.toLocal()),
                            if (e.changedBy != null) e.changedBy!,
                            if (e.note != null) e.note!,
                          ].join(' · '),
                          style: const TextStyle(fontSize: 12),
                        ),
                      ),
                  ],
                ),
              ),
            ],
            if (t.openAlertCount > 0) ...[
              const SizedBox(height: 16),
              OutlinedButton.icon(
                onPressed: () => context.push('/alerts'),
                icon: const Icon(Icons.warning_amber_rounded),
                label: Text(context.l10n.viewAlerts(t.openAlertCount)),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _Row extends StatelessWidget {
  const _Row(this.label, this.value, {this.onTap});
  final String label;
  final String value;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    return InkWell(
      onTap: onTap,
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 6),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            SizedBox(
              width: 110,
              child: Text(
                label,
                style: TextStyle(fontSize: 13, color: context.sg.textMuted),
              ),
            ),
            Expanded(
              child: Text(
                value,
                style: TextStyle(
                  fontSize: 13,
                  fontWeight: FontWeight.w600,
                  color: onTap != null ? AppColors.primary : null,
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
