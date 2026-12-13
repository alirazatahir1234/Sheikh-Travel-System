import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/l10n/l10n.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/fleet_status_chip.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/live_status_dot.dart';

void main() {
  final now = DateTime.utc(2026, 12, 13, 8, 0);
  final l10n = L10n.current;

  FleetLiveSnapshot snap(
    FleetTrackStatus status, {
    Duration? age = const Duration(seconds: 20),
    bool hasCoords = true,
    double speed = 0,
    bool? ignition = true,
  }) =>
      FleetLiveSnapshot.of(
        status: status,
        lastUpdated: age == null ? null : now.subtract(age),
        hasCoords: hasCoords,
        speed: speed,
        ignition: ignition,
        now: now,
      );

  test('fresh moving vehicle pulses and shows its speed', () {
    final s = snap(FleetTrackStatus.moving, speed: 42);
    expect(s.dot, LiveDotState.moving);
    expect(s.pulse, isTrue);
    expect(s.isStale, isFalse);
    expect(s.chipLabel(l10n), 'Moving · 42 km/h');
    expect(s.speedValue(), '42 km/h');
    expect(s.gpsAgeValue(l10n, now: now), 'Live');
  });

  test('stale fix (SG-04) never shows a speed or pulses', () {
    // 6 minutes old — still "moving" by status, but outside the live window.
    final s = snap(
      FleetTrackStatus.moving,
      speed: 10,
      age: const Duration(minutes: 6),
    );
    expect(s.isStale, isTrue);
    expect(s.pulse, isFalse);
    expect(s.chipLabel(l10n), 'Moving · Stale');
    expect(s.speedValue(), '—');
    expect(s.gpsAgeValue(l10n, now: now), '6m ago');
  });

  test('parked and unknown read as Online on the dot, own word on the chip',
      () {
    expect(snap(FleetTrackStatus.parked, ignition: false).dot,
        LiveDotState.online);
    expect(snap(FleetTrackStatus.parked).chipLabel(l10n), 'Parked');
    expect(snap(FleetTrackStatus.unknown).dot, LiveDotState.online);
    expect(snap(FleetTrackStatus.unknown).speedValue(), '—');
  });

  test('offline with a last fix is red, static and has no speed', () {
    final s = snap(FleetTrackStatus.offline, age: const Duration(days: 3));
    expect(s.isOffline, isTrue);
    expect(s.dot, LiveDotState.offline);
    expect(s.pulse, isFalse);
    expect(s.chipLabel(l10n), 'Offline');
    expect(s.speedValue(), '—');
  });

  test('never seen / no timestamp is "No GPS", not "Offline"', () {
    expect(snap(FleetTrackStatus.neverSeen, hasCoords: false).dot,
        LiveDotState.noGps);
    final noTracker = snap(FleetTrackStatus.offline, age: null);
    expect(noTracker.isNoGps, isTrue);
    expect(noTracker.chipLabel(l10n), 'No GPS');
  });

  test('a live status without coordinates is treated as offline', () {
    final s = snap(FleetTrackStatus.idle, hasCoords: false);
    expect(s.isOffline, isTrue);
    expect(s.isLive, isFalse);
  });

  test('SOS pulses red', () {
    final s = snap(FleetTrackStatus.sos);
    expect(s.dot, LiveDotState.sos);
    expect(s.pulse, isTrue);
    expect(s.chipLabel(l10n), 'SOS');
  });
}
