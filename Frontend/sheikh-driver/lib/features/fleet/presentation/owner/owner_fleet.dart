import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../alerts/domain/owner_inbox.dart';
import '../../../alerts/presentation/owner_inbox_notifier.dart';
import '../../domain/fleet_models.dart';
import '../fleet_hub_notifier.dart';

/// Vehicles with a card on the to-do list; [sos]: only with an open SOS.
/// Changes only when the set does, not with every inbox update.
final carsOnListProvider =
    Provider.autoDispose.family<Set<int>, bool>((ref, sos) {
  final ids = ref.watch(
    ownerInboxProvider.select((s) {
      final cars = {
        for (final c in s.cards)
          if (!sos || c.kind == InboxKind.sos) ...c.vehicleIds,
      };
      return (cars.toList()..sort()).join(',');
    }),
  );
  return {
    for (final id in ids.split(','))
      if (id.isNotEmpty) int.parse(id),
  };
});

/// The vehicles as the owner screens show them. The tracker says SOS in one
/// message only; for the owner the vehicle stays red until the SOS is closed,
/// so Vehicles, Map and Alerts say the same.
final ownerFleetProvider =
    Provider.autoDispose<AsyncValue<FleetHubState>>((ref) {
  final fleet = ref.watch(fleetHubProvider);
  final sos = ref.watch(carsOnListProvider(true));
  if (sos.isEmpty) return fleet;
  return fleet.whenData(
    (hub) => hub.copyWith(
      locations: [
        for (final v in hub.locations)
          sos.contains(v.vehicleId)
              ? v.copyWith(status: FleetTrackStatus.sos)
              : v,
      ],
    ),
  );
});
