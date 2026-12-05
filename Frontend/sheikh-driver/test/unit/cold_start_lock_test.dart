import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/providers/locale_provider.dart';

/// Low #7: with biometric lock on, the dashboard showed for up to ~400 ms
/// (and its requests fired) before the lock appeared.
void main() {
  test('after restore: locked only with the lock on and a session', () {
    expect(coldStartUnlocked(biometricLock: true, hasSession: true), isFalse);
    expect(coldStartUnlocked(biometricLock: true, hasSession: false), isTrue);
    expect(coldStartUnlocked(biometricLock: false, hasSession: true), isTrue);
    expect(coldStartUnlocked(biometricLock: false, hasSession: false), isTrue);
  });

  test('main() starts the app locked when the lock is on', () {
    final main = File('lib/main.dart').readAsStringSync();
    expect(
      main,
      contains('appUnlockedProvider.overrideWith((ref) => !biometricLock)'),
    );
  });
}
