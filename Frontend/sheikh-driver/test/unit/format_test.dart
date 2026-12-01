import 'package:flutter_test/flutter_test.dart';
import 'package:intl/intl.dart';
import 'package:sheikh_go_driver/core/format/format.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_ar.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_en.dart';

void main() {
  group('formatPkr', () {
    test('matches the cards it replaced', () {
      expect(formatPkr(950), 'PKR 950');
      expect(formatPkr(12500), 'PKR 12,500');
      expect(formatPkr(1250000), 'PKR 1.3M');
      expect(formatPkr(0), 'PKR 0');
    });
  });

  group('formatRelativeTime', () {
    final now = DateTime(2026, 12, 1, 12);
    String rel(Duration ago, {DateFormat? older}) =>
        formatRelativeTime(now.subtract(ago), now: now, olderFormat: older);

    test('one wording everywhere', () {
      expect(rel(const Duration(seconds: 20)), 'just now');
      expect(rel(const Duration(minutes: 5)), '5 min ago');
      expect(rel(const Duration(hours: 3)), '3 h ago');
      expect(rel(const Duration(days: 2)), '2 d ago');
    });

    test('a date after a week, in the caller format', () {
      expect(rel(const Duration(days: 9)), '22 Nov');
      expect(
        rel(const Duration(days: 9), older: DateFormat('dd MMM · HH:mm')),
        '22 Nov · 12:00',
      );
    });

    test('UTC input is compared in local time', () {
      final utc = now.toUtc().subtract(const Duration(minutes: 7));
      expect(formatRelativeTime(utc, now: now), '7 min ago');
    });

    test('a clock-skewed future time reads as just now', () {
      expect(rel(const Duration(minutes: -3)), 'just now');
    });

    test('localized when strings are passed', () {
      final ago = now.subtract(const Duration(minutes: 5));
      expect(
        formatRelativeTime(ago, now: now, l10n: AppLocalizationsEn()),
        '5 min ago',
      );
      expect(
        formatRelativeTime(ago, now: now, l10n: AppLocalizationsAr()),
        'منذ 5 دقيقة',
      );
    });
  });
}
