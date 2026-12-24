import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../data/ev_api.dart';
import '../domain/ev_models.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/constants/app_theme.dart';

final _evStatusProvider = FutureProvider.autoDispose<DriverEvStatus?>((ref) {
  return ref.watch(evApiProvider).fetchStatus();
});

final _docExpiriesProvider =
    FutureProvider.autoDispose<List<VehicleDocExpiry>>((ref) {
  return ref.watch(evApiProvider).fetchDocumentExpiries();
});

class EvChargingScreen extends ConsumerWidget {
  const EvChargingScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final evAsync = ref.watch(_evStatusProvider);
    final docsAsync = ref.watch(_docExpiriesProvider);

    return Scaffold(
      appBar: AppBar(title: Text(context.l10n.evDocuments)),
      body: RefreshIndicator(
        onRefresh: () async {
          ref.invalidate(_evStatusProvider);
          ref.invalidate(_docExpiriesProvider);
          await ref.read(_evStatusProvider.future).catchError((_) => null);
        },
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(16),
          children: [
            evAsync.when(
              data: (ev) {
                if (ev == null) {
                  return Card(
                    child: ListTile(
                      leading: const Icon(Icons.electric_car_outlined),
                      title: Text(context.l10n.noElectricVehicleAssigned),
                      subtitle:
                          Text(context.l10n.batteryViewAppearsWhenYourActive),
                    ),
                  );
                }
                return Card(
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(ev.vehicleName,
                            style: Theme.of(context).textTheme.titleMedium),
                        const SizedBox(height: 8),
                        if (ev.batteryPercent != null) ...[
                          LinearProgressIndicator(
                              value: (ev.batteryPercent! / 100).clamp(0, 1)),
                          const SizedBox(height: 6),
                          Text(context.l10n.batteryEstKm(
                              ev.batteryPercent!.round(),
                              ev.estimatedRangeKm?.round() ??
                                  ev.electricRangeKm?.round() ??
                                  "—")),
                        ] else
                          Text(context.l10n.noLiveBatteryReading),
                        if (ev.rangeAlert)
                          Padding(
                            padding: const EdgeInsets.only(top: 8),
                            child: Row(
                              children: [
                                Icon(Icons.battery_alert,
                                    color:
                                        context.sg.ink(Colors.orange.shade800),
                                    size: 20),
                                const SizedBox(width: 6),
                                // Flexible lets a long Urdu/Arabic warning wrap
                                // instead of overflowing the row.
                                Flexible(
                                  child: Text(
                                    context.l10n.rangeAlertPlanCharging,
                                    style: TextStyle(
                                        color: context.sg
                                            .ink(Colors.orange.shade900)),
                                  ),
                                ),
                              ],
                            ),
                          ),
                        if (ev.nearbyStations.isNotEmpty) ...[
                          const SizedBox(height: 12),
                          Text(context.l10n.chargingStations,
                              style: Theme.of(context).textTheme.labelLarge),
                          ...ev.nearbyStations.map(
                            (s) => ListTile(
                              dense: true,
                              contentPadding: EdgeInsets.zero,
                              leading: const Icon(Icons.ev_station),
                              title: Text(s.name),
                              subtitle: Text(
                                  s.address ?? '${s.latitude}, ${s.longitude}'),
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                );
              },
              loading: () => const Center(child: CircularProgressIndicator()),
              error: (e, _) => Text(
                  context.l10n.couldNotLoadEvStatus(ErrorHandler.message(e))),
            ),
            const SizedBox(height: 16),
            Text(context.l10n.vehicleDocuments,
                style: Theme.of(context).textTheme.titleSmall),
            const SizedBox(height: 8),
            docsAsync.when(
              data: (docs) {
                if (docs.isEmpty) {
                  return Text(context.l10n.noExpiringDocumentsOnYourAssigned);
                }
                return Column(
                  children: docs
                      .map(
                        (d) => ListTile(
                          leading: Icon(
                            d.status == 'Expired'
                                ? Icons.error_outline
                                : Icons.event,
                            color: d.daysRemaining <= 30 ? Colors.orange : null,
                          ),
                          title: Text(d.documentType),
                          subtitle: Text(
                            d.expiryDate != null
                                ? context.l10n.expiresD(
                                    d.expiryDate!
                                        .toLocal()
                                        .toString()
                                        .split(' ')
                                        .first,
                                    d.daysRemaining)
                                : d.status,
                          ),
                        ),
                      )
                      .toList(),
                );
              },
              loading: () => const LinearProgressIndicator(),
              error: (e, _) =>
                  Text(context.l10n.documents2(ErrorHandler.message(e))),
            ),
          ],
        ),
      ),
    );
  }
}
