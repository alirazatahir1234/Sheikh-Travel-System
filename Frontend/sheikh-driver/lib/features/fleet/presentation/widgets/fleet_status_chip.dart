import 'package:flutter/material.dart';

import '../../../../core/constants/app_theme.dart';
import '../../../../core/l10n/l10n.dart';
import '../../../../shared/widgets/sg_fit_text.dart';
import '../../domain/fleet_models.dart';
import '../../domain/gps_freshness.dart';
import '../../domain/gps_freshness_state.dart';
import 'live_status_dot.dart';

/// How one vehicle should look right now: dot, chip, colours and wording.
/// Shared by the Fleet list card and the Live Tracking screen so both always
/// agree, and kept free of widgets so it can be unit-tested.
class FleetLiveSnapshot {
  const FleetLiveSnapshot._({
    required this.status,
    required this.dot,
    required this.pulse,
    required this.isOffline,
    required this.isNoGps,
    required this.isStale,
    required this.displaySpeed,
    required this.lastUpdated,
  });

  /// [hasCoords] — the row has a valid last-known position.
  /// [now] — injected so ages tick with the screen clock.
  factory FleetLiveSnapshot.of({
    required FleetTrackStatus status,
    required DateTime? lastUpdated,
    required bool hasCoords,
    double speed = 0,
    bool? ignition,
    bool isGpsValid = true,
    DateTime? now,
  }) {
    final noGps = status == FleetTrackStatus.neverSeen ||
        (status == FleetTrackStatus.offline && lastUpdated == null);
    final offline =
        !noGps && (status == FleetTrackStatus.offline || !hasCoords);
    final freshness = gpsFreshnessOf(lastUpdated, now: now);
    final stale = !offline && !noGps && freshness != GpsFreshness.live;
    final dot = noGps
        ? LiveDotState.noGps
        : offline
            ? LiveDotState.offline
            : liveDotStateFor(status);
    return FleetLiveSnapshot._(
      status: status,
      dot: dot,
      pulse: !stale && liveDotCanPulse(dot),
      isOffline: offline,
      isNoGps: noGps,
      isStale: stale,
      displaySpeed: (offline || noGps)
          ? 0
          : displaySpeedKmh(
              speed: speed,
              ignition: ignition,
              status: status,
              isGpsValid: isGpsValid,
            ),
      lastUpdated: lastUpdated,
    );
  }

  factory FleetLiveSnapshot.fromLocation(
    FleetVehicleLocation v, {
    DateTime? now,
  }) =>
      FleetLiveSnapshot.of(
        status: v.status,
        lastUpdated: v.lastUpdated,
        hasCoords: hasValidFleetCoords(v.latitude, v.longitude),
        speed: v.speed,
        ignition: v.ignition,
        isGpsValid: v.isGpsValid,
        now: now,
      );

  final FleetTrackStatus status;
  final LiveDotState dot;

  /// Blink + rings. Off for stale fixes, Offline and No GPS.
  final bool pulse;
  final bool isOffline;
  final bool isNoGps;

  /// Online, but the last fix is older than the 2-minute live window.
  final bool isStale;
  final double displaySpeed;
  final DateTime? lastUpdated;

  bool get isLive => !isOffline && !isNoGps;

  Color get color => liveDotColor(dot);

  /// Readable text colour on a 12% tint of [color] (amber needs darkening).
  Color get textColor => switch (dot) {
        LiveDotState.idle => const Color(0xFFB45309),
        LiveDotState.noGps => const Color(0xFF475569),
        LiveDotState.online => const Color(0xFF15803D),
        _ => color,
      };

  /// Short status word: Moving / Idle / Parked / Unknown / SOS / Offline / No GPS.
  String statusWord(AppLocalizations l10n) {
    if (isNoGps) return l10n.flNoGps;
    if (isOffline) return l10n.offline;
    return switch (status) {
      FleetTrackStatus.moving => l10n.moving,
      FleetTrackStatus.idle => l10n.idle,
      FleetTrackStatus.parked => l10n.parked,
      FleetTrackStatus.sos => 'SOS',
      FleetTrackStatus.unknown => l10n.online,
      FleetTrackStatus.offline => l10n.offline,
      FleetTrackStatus.neverSeen => l10n.flNoGps,
    };
  }

  /// Chip text, e.g. "Moving · 10 km/h". A stale fix never shows a speed —
  /// it reads "Moving · Stale" instead (SG-04).
  String chipLabel(AppLocalizations l10n) {
    final word = statusWord(l10n);
    if (!isLive) return word;
    if (isStale) return '$word · ${l10n.flStale}';
    if (status == FleetTrackStatus.moving && displaySpeed > 0) {
      return '$word · ${displaySpeed.toStringAsFixed(0)} km/h';
    }
    return word;
  }

  /// Value for a "Speed" tile: blank when the reading cannot be trusted.
  String speedValue() {
    if (!isLive || isStale) return '—';
    if (status == FleetTrackStatus.unknown) return '—';
    return '${displaySpeed.toStringAsFixed(0)} km/h';
  }

  /// "Live" inside the 2-minute window, otherwise the age ("6m ago").
  String gpsAgeValue(AppLocalizations l10n, {DateTime? now}) {
    if (lastUpdated == null) return '—';
    if (isLive && !isStale) return l10n.live;
    return formatRelativeAge(lastUpdated, now: now);
  }
}

/// Rounded status chip from the Figma vehicle card ("● Moving · 10 km/h").
class FleetStatusChip extends StatelessWidget {
  const FleetStatusChip({super.key, required this.snapshot});

  final FleetLiveSnapshot snapshot;

  @override
  Widget build(BuildContext context) {
    final color = context.sg.ink(snapshot.color);
    return Container(
      // As wide as its text, but the vehicle name beside it always keeps the
      // larger share of a narrow card.
      constraints: BoxConstraints(
        maxWidth: MediaQuery.sizeOf(context).width * 0.38,
      ),
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.12),
        borderRadius: BorderRadius.circular(AppRadii.pill),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            width: 7,
            height: 7,
            decoration: BoxDecoration(color: color, shape: BoxShape.circle),
          ),
          const SizedBox(width: 6),
          Flexible(
            child: SgFitText(
              child: Text(
                snapshot.chipLabel(context.l10n),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontSize: 11.5,
                  fontWeight: FontWeight.w700,
                  color: context.sg.on(snapshot.textColor, color),
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// Small grey-green tile used for telemetry ("SPEED / 10 km/h").
class FleetMetricTile extends StatelessWidget {
  const FleetMetricTile({
    super.key,
    required this.label,
    required this.value,
    this.valueColor,
    this.icon,
  });

  final String label;
  final String value;
  final Color? valueColor;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final text = Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      mainAxisSize: MainAxisSize.min,
      children: [
        SgFitText(
          child: Text(
            label.toUpperCase(),
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 9.5,
              fontWeight: FontWeight.w700,
              letterSpacing: 0.6,
              color: p.textMuted,
            ),
          ),
        ),
        const SizedBox(height: 2),
        SgFitText(
          child: Text(
            value,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w700,
              color: p.ink(valueColor ?? p.textPrimary),
            ),
          ),
        ),
      ],
    );
    return Container(
      padding:
          EdgeInsets.symmetric(horizontal: 10, vertical: icon == null ? 8 : 11),
      decoration: BoxDecoration(
        color: p.chipBg.withValues(alpha: 0.55),
        borderRadius: BorderRadius.circular(AppRadii.sm),
      ),
      child: icon == null
          ? text
          : Row(
              children: [
                Icon(icon, size: 18, color: context.sg.brand),
                const SizedBox(width: 10),
                Expanded(child: text),
              ],
            ),
    );
  }
}

/// ON in green, OFF / unknown neutral.
({String text, Color? color}) ignitionValue(bool? ignition, bool trusted) {
  if (!trusted || ignition == null) return (text: '—', color: null);
  return ignition
      ? (text: 'ON', color: const Color(0xFF15803D))
      : (text: 'OFF', color: null);
}

/// Amber for an aging fix, red when offline, default otherwise.
Color? gpsAgeColor(FleetLiveSnapshot s) {
  if (s.isOffline) return AppColors.error;
  if (s.isStale) return const Color(0xFFB45309);
  if (s.isLive) return const Color(0xFF15803D);
  return null;
}
