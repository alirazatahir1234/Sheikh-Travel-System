import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/time/tenant_time.dart';
import 'package:sheikh_go_driver/features/fleet/domain/gps_freshness.dart';
import 'package:sheikh_go_driver/features/fleet/domain/history_range.dart';

void main() {
  setUp(TenantTime.resetForTest);

  // 1 Dec 2026, 10:30 in Pakistan (UTC+5).
  final now = DateTime.utc(2026, 12, 1, 5, 30);

  group('historyRangeUtc (Low #20: one implementation for both screens)', () {
    test('Today runs from the company midnight to now', () {
      final (from, to) = historyRangeUtc(HistoryRange.today, now: now);
      expect(from, DateTime.utc(2026, 11, 30, 19));
      expect(to, now);
    });

    test('Yesterday is the whole previous company day', () {
      final (from, to) = historyRangeUtc(HistoryRange.yesterday, now: now);
      expect(from, DateTime.utc(2026, 11, 29, 19));
      expect(to, DateTime.utc(2026, 11, 30, 19));
    });

    test('Yesterday follows the company zone, not the phone', () {
      TenantTime.setCompanyTimeZone('Asia/Dubai'); // UTC+4
      final (from, to) = historyRangeUtc(HistoryRange.yesterday, now: now);
      expect(from, DateTime.utc(2026, 11, 29, 20));
      expect(to, DateTime.utc(2026, 11, 30, 20));
    });

    test('Yesterday across a DST change is 23 hours, not 24', () {
      // Europe/London springs forward on 29 Mar 2026.
      final afterDst = DateTime.utc(2026, 3, 30, 12);
      final (from, to) = historyRangeUtc(
        HistoryRange.yesterday,
        now: afterDst,
        zoneId: 'Europe/London',
      );
      expect(to.difference(from), const Duration(hours: 23));
    });

    test('rolling windows end now', () {
      expect(historyRangeUtc(HistoryRange.hours6, now: now).$1,
          now.subtract(const Duration(hours: 6)));
      expect(historyRangeUtc(HistoryRange.hours24, now: now).$1,
          now.subtract(const Duration(hours: 24)));
      expect(historyRangeUtc(HistoryRange.days3, now: now).$1,
          now.subtract(const Duration(days: 3)));
      expect(historyRangeUtc(HistoryRange.days7, now: now).$2, now);
    });
  });

  group('formatLiveFreshness (SG-04)', () {
    test('Live within 2 minutes', () {
      expect(
        formatLiveFreshness(now.subtract(const Duration(seconds: 40)),
            now: now),
        'Live · Updated 40s ago',
      );
    });
    test('plain age until the offline threshold', () {
      expect(
        formatLiveFreshness(now.subtract(const Duration(minutes: 7)), now: now),
        'Updated 7m ago',
      );
    });
    test('flagged as stale after 10 minutes', () {
      expect(
        formatLiveFreshness(now.subtract(const Duration(hours: 2)), now: now),
        'GPS may be stale · Updated 2h ago',
      );
    });
    test('no fix yet', () {
      expect(formatLiveFreshness(null), 'Awaiting GPS');
    });
  });
}
