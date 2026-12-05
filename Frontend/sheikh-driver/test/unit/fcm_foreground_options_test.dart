import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

void main() {
  test('iOS foreground pushes show only the in-app banner (Low #14)', () {
    final src = File('lib/features/notifications/services/fcm_service.dart')
        .readAsStringSync();
    final call = RegExp(
      r'setForegroundNotificationPresentationOptions\(([^)]*)\)',
    ).firstMatch(src);
    expect(call, isNotNull);
    expect(call!.group(1), contains('alert: false'));
    // Every foreground message still raises the in-app banner.
    expect(src, contains('_foregroundController.add('));
  });
}
