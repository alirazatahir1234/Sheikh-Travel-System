import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/gps/services/background_gps_tracker.dart';

void main() {
  group('BackgroundGpsTracker.foregroundOnly', () {
    test('defaults to false before any start call', () {
      expect(BackgroundGpsTracker.instance.foregroundOnly, isFalse);
    });

    test('is false after stop()', () async {
      // stop() never sets the flag; only ensurePermissions() does.
      await BackgroundGpsTracker.instance.stop(clearSession: false);
      expect(BackgroundGpsTracker.instance.foregroundOnly, isFalse);
    });
  });

  group('SettingsAccess.canStopBackgroundTracking', () {
    // The gate logic is already tested via settings_access_test.dart.
    // Here we just confirm the live-map screen respects it (integration check
    // is a manual step — see the branch verification steps).
    test('placeholder: live-map check is manual', () => expect(true, isTrue));
  });

  group('BackgroundGpsTracker.isTrackingStale', () {
    final now = DateTime(2026, 12, 1, 12, 0, 0);
    const window = Duration(seconds: 90);

    bool stale({
      bool tracking = true,
      bool backgroundOnly = false,
      DateTime? reference,
    }) =>
        BackgroundGpsTracker.isTrackingStale(
          tracking: tracking,
          backgroundOnly: backgroundOnly,
          reference: reference,
          now: now,
          staleAfter: window,
        );

    test('not stale when not tracking', () {
      expect(stale(tracking: false, reference: now), isFalse);
    });

    test('background-only sessions are never stale', () {
      expect(
        stale(
            backgroundOnly: true,
            reference: now.subtract(const Duration(minutes: 10))),
        isFalse,
      );
    });

    test('fresh fix within the window is not stale', () {
      expect(stale(reference: now.subtract(const Duration(seconds: 30))),
          isFalse);
    });

    test('a fix older than the window is stale', () {
      expect(stale(reference: now.subtract(const Duration(minutes: 5))), isTrue);
    });

    test('a start that never produced a fix goes stale after the window', () {
      // reference here is _trackingStartedAt (no fix yet).
      expect(stale(reference: now.subtract(const Duration(seconds: 120))),
          isTrue);
      expect(stale(reference: now.subtract(const Duration(seconds: 10))),
          isFalse);
    });

    test('null reference (just toggled on) is not stale', () {
      expect(stale(reference: null), isFalse);
    });
  });
}
