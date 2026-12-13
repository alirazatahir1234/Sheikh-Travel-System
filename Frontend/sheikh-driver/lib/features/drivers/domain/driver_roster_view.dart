import 'driver_models.dart';

/// Pure helpers behind the Drivers screen (health card, roster score rings,
/// "Needs attention"). Kept free of Flutter so they are unit-testable.

/// Ranking rows keyed by driver id, so each roster row can show its score.
/// The ranking is the top-N list, so drivers outside it have no entry.
Map<int, DriverRankItem> rankByDriverId(List<DriverRankItem> ranking) => {
      for (final r in ranking)
        if (r.driverId > 0) r.driverId: r,
    };

/// Mean overall score of the ranked drivers, or null when none are ranked.
int? averageDriverScore(List<DriverRankItem> ranking) {
  if (ranking.isEmpty) return null;
  final sum = ranking.fold<int>(0, (a, r) => a + r.score);
  return (sum / ranking.length).round();
}

/// The tier word of a ranking ("Fair" from "Fair · Safety 78 · Compliance 51").
String scoreTier(DriverRankItem item) {
  final first = item.rating.split('·').first.trim();
  return first;
}

/// Score band used for the ring colour.
enum DriverScoreBand { good, fair, poor }

DriverScoreBand scoreBand(int score) {
  if (score >= 80) return DriverScoreBand.good;
  if (score >= 60) return DriverScoreBand.fair;
  return DriverScoreBand.poor;
}

bool _isSuspended(DriverListItem d) =>
    d.status.trim().toLowerCase() == 'suspended';

/// Suspended drivers who still hold a vehicle — the vehicle cannot be
/// dispatched until it is reassigned, so they head "Needs attention".
List<DriverListItem> suspendedButAssigned(List<DriverListItem> drivers) => [
      for (final d in drivers)
        if (_isSuspended(d) &&
            ((d.assignedVehicleRegistration?.trim().isNotEmpty ?? false) ||
                d.assignedVehicleId != null))
          d,
    ];

/// Plate (or vehicle name) a driver is assigned to, or null.
String? assignedVehicleLabel(DriverListItem d) {
  final plate = d.assignedVehicleRegistration?.trim();
  if (plate != null && plate.isNotEmpty) return plate;
  final name = d.assignedVehicleName?.trim();
  if (name != null && name.isNotEmpty) return name;
  return null;
}
