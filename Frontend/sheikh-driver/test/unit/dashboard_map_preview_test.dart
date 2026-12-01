import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

void main() {
  test('dashboard map preview shows no cached speed as current (SG-04)', () {
    // The preview is not tappable; its info window could never open and it
    // printed the last speed with no freshness state (Low #21).
    final src = File(
      'lib/features/dashboard/presentation/widgets/dashboard_widgets.dart',
    ).readAsStringSync();
    final start = src.indexOf('class _LiveMapPreviewCardState');
    final end = src.indexOf('\nclass ', start + 1);
    final preview = src.substring(start, end);
    expect(preview, isNot(contains('InfoWindow(')));
    expect(preview, isNot(contains("km/h'")));
  });
}
