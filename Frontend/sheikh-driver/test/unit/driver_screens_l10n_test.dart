import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_ar.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations_en.dart';

/// First slice of Low #29: these driver screens take every visible string
/// from the ARB files. New hard-coded `Text('…')` literals fail this test.
const _migrated = [
  'lib/features/sos/presentation/sos_screen.dart',
  'lib/features/attendance/presentation/attendance_screen.dart',
  'lib/features/trips/presentation/trips_screen.dart',
  'lib/features/trips/presentation/trip_detail_screen.dart',
];

void main() {
  test('migrated driver screens have no hard-coded Text literals', () {
    // A string literal right inside Text( … ) that still has words once
    // interpolations (`$dayNum`, `${x.y}`) are removed.
    final literal = RegExp(r'''Text\(\s*(['"])(.*?)\1''', dotAll: true);
    final interpolation = RegExp(r'\$\{[^}]*\}|\$\w+');
    final offenders = <String>[];
    for (final path in _migrated) {
      final src = File(path).readAsStringSync();
      for (final m in literal.allMatches(src)) {
        final text = m.group(2)!.replaceAll(interpolation, '');
        if (!RegExp('[A-Za-z]').hasMatch(text)) continue;
        final line = src.substring(0, m.start).split('\n').length;
        offenders.add('$path:$line');
      }
    }
    expect(offenders, isEmpty);
  });

  test('the new strings exist in English and Arabic', () {
    final en = AppLocalizationsEn();
    final ar = AppLocalizationsAr();
    expect(en.sosTitle, 'Emergency SOS');
    expect(ar.sosTitle, isNot(en.sosTitle));
    expect(en.sosEta(12), 'ETA: ~12 min');
    expect(en.attendanceCorrectTitle('Imran'), 'Correct · Imran');
    expect(ar.attendanceToday, isNot(en.attendanceToday));
    expect(en.tripNotFound, 'Trip not found');
    expect(ar.myTrips, 'رحلاتي');
  });
}
