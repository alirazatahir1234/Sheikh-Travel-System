import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/attendance/domain/attendance_model.dart';
import 'package:sheikh_go_driver/features/drivers/domain/driver_models.dart';
import 'package:sheikh_go_driver/features/drivers/domain/owner_driver_rows.dart';

DriverListItem _driver(
  int id, {
  String name = 'Test Driver',
  String phone = '0300-0000000',
  String status = 'Available',
  bool active = true,
  int? vehicleId,
  String? plate,
  DateTime? licence,
  bool expired = false,
  String? verification = 'Verified',
}) =>
    DriverListItem(
      id: id,
      fullName: name,
      phone: phone,
      licenseNumber: '',
      status: status,
      isActive: active,
      assignedVehicleId: vehicleId,
      assignedVehicleRegistration: plate,
      licenseExpiryDate: licence,
      licenseExpired: expired,
      verificationStatus: verification,
    );

TeamAttendanceRow _clock(int driver, {DateTime? into, DateTime? out}) =>
    TeamAttendanceRow(
      driverId: driver,
      fullName: '',
      attendanceStatus: into == null ? 'Absent' : 'Present',
      attendanceDate: DateTime.utc(2026, 5, 10),
      checkInAt: into,
      checkOutAt: out,
    );

InboxCard _sos({int? driver, int? vehicle}) => InboxCard(
      key: 'sos',
      kind: InboxKind.sos,
      driverId: driver,
      vehicleIds: {if (vehicle != null) vehicle},
    );

void main() {
  final at = DateTime.utc(2026, 5, 10, 8);

  group('one state per driver', () {
    test('not active wins over everything the server says', () {
      expect(
        driverStateOf(_driver(1, active: false, status: 'OnTrip'), true),
        OwnerDriverState.notActive,
      );
    });

    test('suspended, on leave and on a trip win over the clock', () {
      for (final (status, state) in [
        ('Suspended', OwnerDriverState.suspended),
        ('OnLeave', OwnerDriverState.onLeave),
        ('On Leave', OwnerDriverState.onLeave),
        ('OnTrip', OwnerDriverState.onTrip),
      ]) {
        expect(driverStateOf(_driver(1, status: status), true), state);
      }
    });

    test('duty comes from the clock only, never from "Available"', () {
      final d = _driver(1);
      expect(driverStateOf(d, true), OwnerDriverState.onDuty);
      expect(driverStateOf(d, false), OwnerDriverState.offDuty);
      expect(driverStateOf(d, null), isNull);
      expect(driverStateOf(_driver(1, status: 'OffDuty'), null), isNull);
    });

    test('clock-ins of today', () {
      expect(
        dutyByDriver([
          _clock(1, into: at),
          _clock(2, into: at, out: at.add(const Duration(hours: 8))),
          _clock(3),
        ]),
        {1: true, 2: false},
      );
    });
  });

  group('SOS', () {
    test('belongs to the driver who pressed it, not to who has the vehicle',
        () {
      final rows = buildDriverRows(
        [_driver(1, vehicleId: 9), _driver(2)],
        inbox: [_sos(driver: 2, vehicle: 9)],
      );
      expect([
        for (final r in rows) (r.driver.id, r.sos)
      ], [
        (2, true),
        (1, false),
      ]);
    });

    test('without a name goes to the driver of the vehicle', () {
      final rows = buildDriverRows(
        [_driver(1), _driver(2, vehicleId: 9)],
        inbox: [_sos(vehicle: 9)],
      );
      expect([
        for (final r in rows) (r.driver.id, r.sos)
      ], [
        (2, true),
        (1, false),
      ]);
    });

    test('other cards of the same driver are not an SOS', () {
      final rows = buildDriverRows(
        [_driver(1, vehicleId: 9)],
        inbox: const [
          InboxCard(
            key: 'x',
            kind: InboxKind.tooFast,
            driverId: 1,
            vehicleIds: {9},
          ),
        ],
      );
      expect(rows.single.sos, isFalse);
    });

    test('is still found under the state of the driver', () {
      final rows = buildDriverRows(
        [_driver(1, status: 'OnTrip')],
        inbox: [_sos(driver: 1)],
      );
      expect(
        findDrivers(rows, filter: OwnerDriverFilter.onTrip),
        hasLength(1),
      );
    });
  });

  test('order: SOS, on a trip, on duty, the rest, not active and suspended',
      () {
    final rows = buildDriverRows(
      [
        _driver(1, name: 'Aa', active: false),
        _driver(2, name: 'Ab', status: 'Suspended'),
        _driver(3, name: 'zz leave', status: 'OnLeave'),
        _driver(4, name: 'Zz off'),
        _driver(5, name: 'Zz duty'),
        _driver(6, name: 'Zz trip', status: 'OnTrip'),
        _driver(7, name: 'zy trip', status: 'OnTrip'),
        _driver(8, name: 'Zz sos', active: false),
      ],
      duty: {4: false, 5: true},
      inbox: [_sos(driver: 8)],
    );
    expect([for (final r in rows) r.driver.id], [8, 7, 6, 5, 3, 4, 1, 2]);
  });

  group('licence', () {
    final now = DateTime(2026, 5, 10, 15);
    OwnerLicence? on(DateTime? date, {bool expired = false}) =>
        licenceOf(_driver(1, licence: date, expired: expired), now: now);

    test('last day still counts, the day after is out of date', () {
      expect(on(DateTime.utc(2026, 5, 9)), OwnerLicence.ended);
      expect(on(DateTime.utc(2026, 5, 10)), OwnerLicence.endsSoon);
    });

    test('warns 30 days ahead, not 31', () {
      expect(on(DateTime.utc(2026, 6, 9)), OwnerLicence.endsSoon);
      expect(on(DateTime.utc(2026, 6, 10)), isNull);
    });

    test('the date decides over an old flag; without a date the flag does', () {
      expect(on(DateTime.utc(2027), expired: true), isNull);
      expect(on(null, expired: true), OwnerLicence.ended);
      expect(on(null), isNull);
    });

    test('filter finds ended and ending', () {
      final rows = buildDriverRows(
        [
          _driver(1, licence: DateTime.utc(2026)),
          _driver(2, licence: DateTime.utc(2026, 5, 20)),
          _driver(3, licence: DateTime.utc(2028)),
        ],
        now: now,
      );
      expect(
        [
          for (final r in findDrivers(rows, filter: OwnerDriverFilter.licence))
            r.driver.id,
        ],
        [1, 2],
      );
    });
  });

  test('not verified only when the server says so', () {
    bool flag(String? v) =>
        OwnerDriverRow(driver: _driver(1, verification: v)).notVerified;
    expect(flag('Pending'), isTrue);
    expect(flag('UnderReview'), isTrue);
    expect(flag('Verified'), isFalse);
    expect(flag(null), isFalse);
    expect(flag(''), isFalse);
  });

  test('search: name, plate and phone, however they are typed', () {
    final rows = buildDriverRows([
      _driver(1, name: 'Bilal Test', vehicleId: 9, plate: 'LEA-2023-4567'),
      _driver(2, name: 'Kamran Test', phone: '0311 222 3333'),
    ]);
    List<int> find(String q) =>
        [for (final r in findDrivers(rows, query: q)) r.driver.id];
    expect(find('bilal t'), [1]);
    expect(find('lea 2023'), [1]);
    expect(find('0311-222'), [2]);
    expect(find('  '), [1, 2]);
    expect(find('nobody'), isEmpty);
  });
}
