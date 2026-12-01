import '../../../core/time/tenant_time.dart';

/// Time windows offered by the history screen and the playback tab. One
/// implementation, so "Yesterday" is the same window on both screens.
enum HistoryRange { hours6, hours24, today, yesterday, days3, days7 }

/// `(from, to)` in UTC for [range]. Day ranges use the company's midnight,
/// not the phone's, and stay correct across a DST change.
(DateTime, DateTime) historyRangeUtc(
  HistoryRange range, {
  DateTime? now,
  String? zoneId,
}) {
  final t = now ?? DateTime.now();
  switch (range) {
    case HistoryRange.hours6:
      return (t.subtract(const Duration(hours: 6)), t);
    case HistoryRange.hours24:
      return (t.subtract(const Duration(hours: 24)), t);
    case HistoryRange.days3:
      return (t.subtract(const Duration(days: 3)), t);
    case HistoryRange.days7:
      return (t.subtract(const Duration(days: 7)), t);
    case HistoryRange.today:
      return (TenantTime.dayBoundsUtc(t, zoneId).$1, t);
    case HistoryRange.yesterday:
      final startToday = TenantTime.dayBoundsUtc(t, zoneId).$1;
      final startYesterday = TenantTime.dayBoundsUtc(
        startToday.subtract(const Duration(minutes: 1)),
        zoneId,
      ).$1;
      return (startYesterday, startToday);
  }
}
