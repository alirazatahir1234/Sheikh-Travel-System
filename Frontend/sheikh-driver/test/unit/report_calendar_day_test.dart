import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/reports/data/fleet_reports_api.dart';

void main() {
  // M067: report ranges go out as yyyy-MM-dd calendar days, not UTC instants
  // of local midnight that shift onto the wrong day.
  test('formats a calendar day without a timezone day-shift', () {
    // Noon UTC never crosses a day boundary in any tenant zone.
    expect(
      FleetReportsApi.calendarDay(DateTime.utc(2026, 3, 5, 12)),
      '2026-03-05',
    );
    expect(
      FleetReportsApi.calendarDay(DateTime.utc(2026, 12, 1, 12)),
      '2026-12-01',
    );
  });
}
