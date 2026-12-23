import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/maintenance_api.dart';
import '../domain/maintenance_models.dart';

/// Read-only maintenance list for the signed-in driver's primary vehicle.
/// Reached from the inbox push for Type `MaintenanceScheduled` / `MaintenanceDue`.
/// The driver cannot schedule or create work orders — the ERP owns that.
final driverUpcomingMaintenanceProvider =
    FutureProvider.autoDispose<List<MaintenanceScheduleItem>>((ref) async {
  return ref.read(maintenanceApiProvider).listDriverUpcoming();
});

class DriverMaintenanceScreen extends ConsumerWidget {
  const DriverMaintenanceScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(driverUpcomingMaintenanceProvider);
    final df = DateFormat.yMMMd();

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.upcomingServices),
      ),
      body: RefreshIndicator(
        onRefresh: () async =>
            ref.refresh(driverUpcomingMaintenanceProvider.future),
        child: async.when(
          loading: () =>
              const Center(child: CircularProgressIndicator()),
          error: (e, _) => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.all(24),
            children: [
              Center(
                child: Text(
                  ErrorHandler.message(e),
                  style: TextStyle(color: context.sg.textSecondary),
                  textAlign: TextAlign.center,
                ),
              ),
            ],
          ),
          data: (items) {
            if (items.isEmpty) {
              return ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.all(24),
                children: [
                  const SizedBox(height: 48),
                  Icon(
                    Icons.build_circle_outlined,
                    size: 56,
                    color: context.sg.textMuted,
                  ),
                  const SizedBox(height: 12),
                  Center(
                    child: Text(
                      context.l10n.noUpcomingMaintenance,
                      textAlign: TextAlign.center,
                      style: TextStyle(color: context.sg.textSecondary),
                    ),
                  ),
                ],
              );
            }
            return ListView.separated(
              padding: const EdgeInsets.all(16),
              itemCount: items.length,
              separatorBuilder: (_, __) => const SizedBox(height: 10),
              itemBuilder: (_, i) =>
                  _DriverMaintenanceCard(item: items[i], df: df),
            );
          },
        ),
      ),
    );
  }
}

class _DriverMaintenanceCard extends StatelessWidget {
  const _DriverMaintenanceCard({required this.item, required this.df});

  final MaintenanceScheduleItem item;
  final DateFormat df;

  @override
  Widget build(BuildContext context) {
    final meta = <String>[
      if (item.intervalValue > 0) '${item.intervalValue} ${item.intervalType}',
      if (item.dueDate != null)
        '${context.l10n.due} ${df.format(item.dueDate!.toLocal())}',
      if (item.priority.isNotEmpty) item.priority,
    ];
    return Card(
      elevation: 0,
      color: context.sg.card,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(12),
        side: BorderSide(color: context.sg.border),
      ),
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    item.serviceTypeName.isEmpty
                        ? context.l10n.serviceType
                        : item.serviceTypeName,
                    style: const TextStyle(fontWeight: FontWeight.w800),
                  ),
                ),
                if (item.status.isNotEmpty) StatusBadge(item.status),
              ],
            ),
            const SizedBox(height: 4),
            Text(
              item.vehicleName ??
                  item.vehicleRegistration ??
                  context.l10n.vehicle(item.vehicleId),
              style: TextStyle(color: context.sg.textSecondary),
            ),
            if (meta.isNotEmpty) ...[
              const SizedBox(height: 4),
              Text(
                meta.join(' · '),
                style: TextStyle(fontSize: 12, color: context.sg.textMuted),
              ),
            ],
            if (item.lastServiceDate != null) ...[
              const SizedBox(height: 4),
              Text(
                '${context.l10n.lastService} ${df.format(item.lastServiceDate!.toLocal())}',
                style: TextStyle(fontSize: 12, color: context.sg.textMuted),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
