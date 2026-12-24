import '../../../core/l10n/owner_time.dart';
import '../../alerts/domain/owner_inbox.dart';
import '../../attendance/domain/attendance_model.dart';
import 'driver_models.dart';
import 'driver_roster_view.dart';

/// Rules behind the owner's Drivers list. No widgets and no network.

/// The one thing said about a driver, first match wins.
enum OwnerDriverState { notActive, suspended, onLeave, onTrip, onDuty, offDuty }

enum OwnerLicence { ended, endsSoon }

enum OwnerDriverFilter {
  all,
  onTrip(OwnerDriverState.onTrip),
  onDuty(OwnerDriverState.onDuty),
  offDuty(OwnerDriverState.offDuty),
  onLeave(OwnerDriverState.onLeave),
  suspended(OwnerDriverState.suspended),
  notActive(OwnerDriverState.notActive),

  /// Licence out of date, or ends soon.
  licence;

  const OwnerDriverFilter([this.state]);

  final OwnerDriverState? state;

  /// Comes from today's clock-ins, which are loaded apart from the drivers.
  bool get needsDuty => this == onDuty || this == offDuty;
}

class OwnerDriverRow {
  const OwnerDriverRow({
    required this.driver,
    this.sos = false,
    this.state,
    this.licence,
  });

  final DriverListItem driver;

  /// Said instead of [state]. Kept apart, so a driver who pressed SOS on a
  /// trip is still found under "On a trip".
  final bool sos;

  /// Null when nothing is known for sure. "Available" on the server does not
  /// mean on duty, so it is never shown.
  final OwnerDriverState? state;
  final OwnerLicence? licence;

  String? get vehicle => assignedVehicleLabel(driver);

  bool get verified => _code(driver.verificationStatus) == 'verified';

  bool get notVerified => const {'pending', 'underreview', 'rejected'}
      .contains(_code(driver.verificationStatus));

  int get _rank => sos
      ? 0
      : switch (state) {
          OwnerDriverState.onTrip => 1,
          OwnerDriverState.onDuty => 2,
          OwnerDriverState.notActive || OwnerDriverState.suspended => 4,
          _ => 3,
        };
}

/// "On Trip", "OnTrip" and "on_trip" are the same.
String _code(String? status) =>
    (status ?? '').toLowerCase().replaceAll(RegExp(r'[\s_-]'), '');

/// Who clocked in today: true while on duty, false after clocking out.
/// Drivers who did not clock in are left out.
Map<int, bool> dutyByDriver(List<TeamAttendanceRow> rows) => {
      for (final r in rows)
        if (r.checkInAt != null || r.checkOutAt != null)
          r.driverId: r.checkOutAt == null,
    };

OwnerDriverState? driverStateOf(DriverListItem d, bool? duty) {
  if (!d.isActive) return OwnerDriverState.notActive;
  return switch (_code(d.status)) {
    'suspended' => OwnerDriverState.suspended,
    'onleave' => OwnerDriverState.onLeave,
    'ontrip' => OwnerDriverState.onTrip,
    _ => switch (duty) {
        true => OwnerDriverState.onDuty,
        false => OwnerDriverState.offDuty,
        null => null,
      },
  };
}

OwnerLicence? licenceOf(DriverListItem d, {DateTime? now}) {
  // The date decides; the server's flags are from when the list was loaded.
  final date = d.licenseExpiryDate;
  final days = date == null ? null : daysUntil(date, now: now);
  if (days == null ? d.licenseExpired : days < 0) return OwnerLicence.ended;
  if (days == null ? d.licenseExpiringSoon : days <= kPaperSoonDays) {
    return OwnerLicence.endsSoon;
  }
  return null;
}

/// The driver who pressed it, or whoever has the vehicle when the SOS does
/// not say who.
bool _pressedSos(DriverListItem d, InboxCard card) =>
    card.kind == InboxKind.sos &&
    (card.driverId != null
        ? card.driverId == d.id
        : card.vehicleIds.contains(d.assignedVehicleId));

/// SOS first, then on a trip, on duty and the rest; not active and suspended
/// last. By name inside each.
List<OwnerDriverRow> buildDriverRows(
  List<DriverListItem> drivers, {
  Map<int, bool> duty = const {},
  List<InboxCard> inbox = const [],
  DateTime? now,
}) =>
    [
      for (final d in drivers)
        OwnerDriverRow(
          driver: d,
          sos: inbox.any((c) => _pressedSos(d, c)),
          state: driverStateOf(d, duty[d.id]),
          licence: licenceOf(d, now: now),
        ),
    ]..sort((a, b) {
        final r = a._rank.compareTo(b._rank);
        if (r != 0) return r;
        final n = a.driver.fullName
            .toLowerCase()
            .compareTo(b.driver.fullName.toLowerCase());
        return n != 0 ? n : a.driver.id.compareTo(b.driver.id);
      });

/// Rows for the search box (name, plate or phone) and the chosen filter.
List<OwnerDriverRow> findDrivers(
  List<OwnerDriverRow> rows, {
  String query = '',
  OwnerDriverFilter filter = OwnerDriverFilter.all,
}) {
  // "lea 2023" also finds LEA-2023, and "0300 123" finds 0300-123.
  final q = _code(query);
  return [
    for (final r in rows)
      if (switch (filter) {
            OwnerDriverFilter.all => true,
            OwnerDriverFilter.licence => r.licence != null,
            _ => r.state == filter.state,
          } &&
          (q.isEmpty ||
              [r.driver.fullName, r.vehicle, r.driver.phone]
                  .any((t) => _code(t).contains(q))))
        r,
  ];
}
