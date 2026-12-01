import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/alerts/domain/gps_alert_models.dart';
import 'package:sheikh_go_driver/features/attendance/domain/attendance_model.dart';
import 'package:sheikh_go_driver/features/bookings/domain/booking_models.dart';
import 'package:sheikh_go_driver/features/drivers/domain/driver_models.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/maintenance_models.dart';
import 'package:sheikh_go_driver/features/ops_trips/domain/ops_trip_models.dart';
import 'package:sheikh_go_driver/features/reports/domain/report_models.dart';
import 'package:sheikh_go_driver/features/staff_fuel/domain/staff_fuel_models.dart';

/// Low #28 (rest): the API serializes camelCase, so the models read only
/// camelCase. These samples use the field names the backend DTOs produce.
void main() {
  test('maintenance request', () {
    final r = MaintenanceRequestItem.fromJson({
      'id': 4,
      'requestNumber': 'MR-0004',
      'vehicleId': 9,
      'vehicleName': 'Hiace 12',
    });
    expect(r.id, 4);
    expect(r.requestNumber, 'MR-0004');
    expect(r.vehicleId, 9);
  });

  test('driver list row', () {
    final d = DriverListItem.fromJson({
      'id': 12,
      'fullName': 'Imran Ali',
      'phone': '03001234567',
      'licenseNumber': 'LHR-55',
      'status': 'Active',
      'assignedVehicleId': 9,
    });
    expect(d.id, 12);
    expect(d.phone, '03001234567');
    expect(d.assignedVehicleId, 9);
  });

  test('ops trip row', () {
    final t = OpsTripListItem.fromJson({
      'id': 31,
      'tripNumber': 'TR-31',
      'tripDate': '2026-12-01T00:00:00Z',
      'plannedStart': '2026-12-01T05:00:00Z',
      'status': 'Assigned',
      'driverId': 12,
      'vehicleId': 9,
    });
    expect(t.id, 31);
    expect(t.tripNumber, 'TR-31');
    expect(t.vehicleId, 9);
  });

  test('GPS alert event', () {
    final a = GpsAlertEvent.fromJson({
      'id': 77,
      'vehicleId': 9,
      'eventType': 'overspeed',
      'speed': 112.5,
      'message': 'Over 100 km/h',
      'timestamp': '2026-12-01T05:30:00Z',
    });
    expect(a.id, 77);
    expect(a.eventType, 'overspeed');
    expect(a.speed, 112.5);
  });

  test('booking row', () {
    final b = BookingListItem.fromJson({
      'id': 5,
      'bookingNumber': 'BK-5',
      'customerId': 2,
      'routeId': 3,
      'vehicleId': 9,
      'pickupTime': '2026-12-01T06:00:00Z',
    });
    expect(b.bookingNumber, 'BK-5');
    expect(b.vehicleId, 9);
  });

  test('fleet report', () {
    final r = FleetReport.fromJson({
      'reportType': 'driver',
      'title': 'Driver report',
      'columns': [
        {'key': 'name', 'label': 'Driver', 'format': 'text'},
      ],
      'rows': [
        {'key': 'd1', 'label': 'Imran', 'count': 3, 'totalValue': 12.5},
      ],
      'summary': {'totalDrivers': 1},
    });
    expect(r.title, 'Driver report');
    expect(r.columns.single.label, 'Driver');
    expect(r.summary['totalDrivers'], 1);
  });

  test('staff fuel log', () {
    final f = StaffFuelLog.fromJson({
      'id': 8,
      'vehicleId': 9,
      'liters': 40,
      'pricePerLiter': 280,
      'totalCost': 11200,
      'fuelDate': '2026-12-01T07:00:00Z',
    });
    expect(f.liters, 40);
    expect(f.totalCost, 11200);
  });

  test('team attendance row', () {
    final row = TeamAttendanceRow.fromJson({
      'driverId': 12,
      'fullName': 'Imran Ali',
      'attendanceId': 3,
      'attendanceDate': '2026-12-01',
      'attendanceStatus': 'Present',
      'hoursWorked': 8.5,
    });
    expect(row.driverId, 12);
    expect(row.hoursWorked, 8.5);
  });

  test('no new camel/Pascal fallback pairs in lib/', () {
    // Files changed on open branches still carry theirs; they are cleaned
    // after those branches land. This list may only shrink.
    const pending = {
      'lib/features/auth/domain/auth_models.dart',
      'lib/features/auth/data/auth_api.dart',
      'lib/core/api/api_response.dart',
      'lib/core/api/dio_client.dart',
      'lib/core/time/tenant_time.dart',
      'lib/features/ai/domain/ai_chat_models.dart',
      // FCM data can come from a hand-made Firebase console push.
      'lib/features/notifications/services/notification_deep_link.dart',
      // Offline replay + GPS batch results: defensive casing reads kept until
      // the batch/replay response casing is pinned backend-side.
      'lib/core/offline/offline_sync_service.dart',
      'lib/features/gps/services/gps_upload_result.dart',
    };
    final pair = RegExp(r"\['([a-z]\w*)'\][^;]*?\?\?[^;]*?\['([A-Z]\w*)'\]");
    final offenders = <String>[];
    for (final f in Directory('lib').listSync(recursive: true)) {
      if (f is! File || !f.path.endsWith('.dart')) continue;
      final path = f.path.replaceAll(r'\', '/');
      if (path.contains('/l10n/') || pending.contains(path)) continue;
      for (final m in pair.allMatches(f.readAsStringSync())) {
        if (m.group(2)!.toLowerCase() == m.group(1)!.toLowerCase()) {
          offenders.add('$path: ${m.group(1)} / ${m.group(2)}');
        }
      }
    }
    expect(offenders, isEmpty);
  });
}
