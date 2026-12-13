import '../domain/fleet_models.dart';

enum FleetStatusFilterOption {
  all,
  online,
  moving,
  idle,
  parked,
  offline,

  /// Live tracker, but ignition missing / GPS fix invalid — see resolveFleetStatus.
  unknown,
}

/// Order of the Fleet hub vehicle list ("Sort: …").
enum FleetSortOption { status, name, lastUpdate, speed }

enum FleetIgnitionFilter { all, on, off, unknown }

enum FleetSignalFilter { all, good, weak, offline }

enum FleetDriverFilter { all, assigned, unassigned }

enum FleetAlertFilter { all, withAlerts, noAlerts }

/// Multi-dimensional vehicle list filters for Fleet hub / live map.
class FleetVehicleFilters {
  const FleetVehicleFilters({
    this.status = FleetStatusFilterOption.all,
    this.ignition = FleetIgnitionFilter.all,
    this.signal = FleetSignalFilter.all,
    this.driver = FleetDriverFilter.all,
    this.alerts = FleetAlertFilter.all,
  });

  static const empty = FleetVehicleFilters();

  final FleetStatusFilterOption status;
  final FleetIgnitionFilter ignition;
  final FleetSignalFilter signal;
  final FleetDriverFilter driver;
  final FleetAlertFilter alerts;

  bool get isDefault =>
      status == FleetStatusFilterOption.all &&
      ignition == FleetIgnitionFilter.all &&
      signal == FleetSignalFilter.all &&
      driver == FleetDriverFilter.all &&
      alerts == FleetAlertFilter.all;

  int get activeCount {
    var n = 0;
    if (status != FleetStatusFilterOption.all) n++;
    if (ignition != FleetIgnitionFilter.all) n++;
    if (signal != FleetSignalFilter.all) n++;
    if (driver != FleetDriverFilter.all) n++;
    if (alerts != FleetAlertFilter.all) n++;
    return n;
  }

  FleetVehicleFilters copyWith({
    FleetStatusFilterOption? status,
    FleetIgnitionFilter? ignition,
    FleetSignalFilter? signal,
    FleetDriverFilter? driver,
    FleetAlertFilter? alerts,
  }) {
    return FleetVehicleFilters(
      status: status ?? this.status,
      ignition: ignition ?? this.ignition,
      signal: signal ?? this.signal,
      driver: driver ?? this.driver,
      alerts: alerts ?? this.alerts,
    );
  }

  bool matches(FleetVehicleLocation v) {
    if (!_matchesStatus(v)) return false;
    if (!_matchesIgnition(v)) return false;
    if (!_matchesSignal(v)) return false;
    if (!_matchesDriver(v)) return false;
    if (!_matchesAlerts(v)) return false;
    return true;
  }

  bool _matchesStatus(FleetVehicleLocation v) {
    switch (status) {
      case FleetStatusFilterOption.all:
        return true;
      case FleetStatusFilterOption.online:
        return v.status == FleetTrackStatus.moving ||
            v.status == FleetTrackStatus.idle ||
            v.status == FleetTrackStatus.parked ||
            v.status == FleetTrackStatus.sos ||
            v.status == FleetTrackStatus.unknown;
      case FleetStatusFilterOption.moving:
        return v.status == FleetTrackStatus.moving;
      case FleetStatusFilterOption.idle:
        return v.status == FleetTrackStatus.idle;
      case FleetStatusFilterOption.parked:
        return v.status == FleetTrackStatus.parked;
      case FleetStatusFilterOption.offline:
        return v.status == FleetTrackStatus.offline ||
            v.status == FleetTrackStatus.neverSeen;
      case FleetStatusFilterOption.unknown:
        return v.status == FleetTrackStatus.unknown;
    }
  }

  /// Ignition / GSM readings only count while the tracker is reporting.
  /// An offline vehicle's last-known "ignition ON" or "good signal" is not
  /// its state now — the card shows "—" for it, so the filter must agree.
  static bool _telemetryTrusted(FleetVehicleLocation v) =>
      v.status != FleetTrackStatus.offline &&
      v.status != FleetTrackStatus.neverSeen &&
      v.hasMapCoords;

  bool _matchesIgnition(FleetVehicleLocation v) {
    final ign = _telemetryTrusted(v) ? v.ignition : null;
    switch (ignition) {
      case FleetIgnitionFilter.all:
        return true;
      case FleetIgnitionFilter.on:
        return ign == true;
      case FleetIgnitionFilter.off:
        return ign == false;
      case FleetIgnitionFilter.unknown:
        return ign == null;
    }
  }

  bool _matchesSignal(FleetVehicleLocation v) {
    // Same 0–5 scale as the ERP signal bars: 1 = weak, 2+ = fair/good.
    final gsm = _telemetryTrusted(v) ? v.gsmSignal : null;
    switch (signal) {
      case FleetSignalFilter.all:
        return true;
      case FleetSignalFilter.good:
        return (gsm ?? 0) >= 2;
      case FleetSignalFilter.weak:
        return gsm == 1;
      case FleetSignalFilter.offline:
        return gsm == null || gsm == 0;
    }
  }

  bool _matchesDriver(FleetVehicleLocation v) {
    final assigned = v.driverName != null && v.driverName!.trim().isNotEmpty;
    switch (driver) {
      case FleetDriverFilter.all:
        return true;
      case FleetDriverFilter.assigned:
        return assigned;
      case FleetDriverFilter.unassigned:
        return !assigned;
    }
  }

  bool _matchesAlerts(FleetVehicleLocation v) {
    final has = _hasAlert(v);
    switch (alerts) {
      case FleetAlertFilter.all:
        return true;
      case FleetAlertFilter.withAlerts:
        return has;
      case FleetAlertFilter.noAlerts:
        return !has;
    }
  }

  static bool _hasAlert(FleetVehicleLocation v) {
    if (v.status == FleetTrackStatus.sos) return true;
    if (v.alarmType != null && v.alarmType!.trim().isNotEmpty) return true;
    if (v.serviceAlert != null && v.serviceAlert!.trim().isNotEmpty) {
      return true;
    }
    return false;
  }

  /// Maps a KPI chip tap to a status filter option.
  static FleetStatusFilterOption fromKpiStatus(FleetTrackStatus? status) {
    if (status == null) return FleetStatusFilterOption.online;
    return switch (status) {
      FleetTrackStatus.moving => FleetStatusFilterOption.moving,
      FleetTrackStatus.idle => FleetStatusFilterOption.idle,
      FleetTrackStatus.parked => FleetStatusFilterOption.parked,
      FleetTrackStatus.offline ||
      FleetTrackStatus.neverSeen =>
        FleetStatusFilterOption.offline,
      FleetTrackStatus.unknown => FleetStatusFilterOption.unknown,
      FleetTrackStatus.sos => FleetStatusFilterOption.online,
    };
  }
}

/// Free-text match for the Fleet search box: name, plate, driver, company
/// and vehicle type. Blank query matches everything.
bool matchesFleetSearch(FleetVehicleLocation v, String query) {
  final q = query.trim().toLowerCase();
  if (q.isEmpty) return true;
  bool has(String? s) => s != null && s.toLowerCase().contains(q);
  return has(v.vehicleName) ||
      has(v.registrationNumber) ||
      has(v.driverName) ||
      has(v.companyName) ||
      has(v.vehicleType);
}

/// Status order for "Sort: Status" — what needs attention first, then the
/// vehicles that are on the road, then the quiet ones.
int fleetStatusRank(FleetTrackStatus s) => switch (s) {
      FleetTrackStatus.sos => 0,
      FleetTrackStatus.moving => 1,
      FleetTrackStatus.idle => 2,
      FleetTrackStatus.parked => 3,
      FleetTrackStatus.unknown => 4,
      FleetTrackStatus.offline => 5,
      FleetTrackStatus.neverSeen => 6,
    };

/// Returns a new sorted list; the input is not modified. Ties fall back to
/// the newest GPS fix, then the name, so the order is stable between refreshes.
List<FleetVehicleLocation> sortFleetVehicles(
  List<FleetVehicleLocation> list,
  FleetSortOption option,
) {
  int byName(FleetVehicleLocation a, FleetVehicleLocation b) =>
      a.vehicleName.toLowerCase().compareTo(b.vehicleName.toLowerCase());
  int byNewest(FleetVehicleLocation a, FleetVehicleLocation b) {
    final at = a.lastUpdated, bt = b.lastUpdated;
    if (at == null && bt == null) return 0;
    if (at == null) return 1;
    if (bt == null) return -1;
    return bt.compareTo(at);
  }

  int compare(FleetVehicleLocation a, FleetVehicleLocation b) {
    final primary = switch (option) {
      FleetSortOption.status =>
        fleetStatusRank(a.status).compareTo(fleetStatusRank(b.status)),
      FleetSortOption.name => byName(a, b),
      FleetSortOption.lastUpdate => byNewest(a, b),
      FleetSortOption.speed => b.speed.compareTo(a.speed),
    };
    if (primary != 0) return primary;
    final fresh = byNewest(a, b);
    if (fresh != 0) return fresh;
    return byName(a, b);
  }

  return [...list]..sort(compare);
}
