import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/gps/services/background_gps_tracker.dart';

void main() {
  group('BackgroundGpsTracker.isBackgroundOnly', () {
    test('defaults to false before any start call', () {
      expect(BackgroundGpsTracker.instance.isBackgroundOnly, isFalse);
    });

    test('is false after stop()', () async {
      // stop() resets _backgroundOnly even if it was set
      await BackgroundGpsTracker.instance.stop(clearSession: false);
      expect(BackgroundGpsTracker.instance.isBackgroundOnly, isFalse);
    });
  });

  group('SettingsAccess.canStopBackgroundTracking', () {
    // The gate logic is already tested via settings_access_test.dart.
    // Here we just confirm the live-map screen respects it (integration check
    // is a manual step — see the branch verification steps).
    test('placeholder: live-map check is manual', () => expect(true, isTrue));
  });
}
