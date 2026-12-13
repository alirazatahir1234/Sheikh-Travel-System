import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// Low #26 (first slice): these lints stay on, so a future nobody awaits
/// or an empty catch has to be written on purpose (`unawaited(...)`,
/// `catch (_)`).
void main() {
  test('unawaited_futures and empty_catches are enabled', () {
    final yaml = File('analysis_options.yaml').readAsStringSync();
    expect(yaml, contains('unawaited_futures: true'));
    expect(yaml, contains('empty_catches: true'));
  });

  test('strict analyzer modes and discarded_futures are on (Low #26 rest)', () {
    final yaml = File('analysis_options.yaml').readAsStringSync();
    expect(yaml, contains('strict-casts: true'));
    expect(yaml, contains('strict-inference: true'));
    expect(yaml, contains('strict-raw-types: true'));
    expect(yaml, contains('discarded_futures: true'));
    final pubspec = File('pubspec.yaml').readAsStringSync();
    expect(pubspec, contains('flutter_lints: ^5.0.0'));
  });

  test('CI fails on analyzer warnings', () {
    final ci =
        File('../../.github/workflows/flutter_ci.yml').readAsStringSync();
    expect(ci, isNot(contains('--no-fatal-warnings')));
  });
}
