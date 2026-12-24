import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/constants/app_theme.dart';
import '../../../../core/l10n/l10n.dart';
import '../../domain/fleet_display.dart';
import '../../domain/fleet_models.dart';
import '../../domain/gps_freshness.dart';
import 'fleet_status_chip.dart';
import 'live_status_dot.dart';
import 'vehicle_comms_buttons.dart';

/// Vehicle card from the Figma Fleet screen.
///
/// Tap the card → full vehicle detail (all tabs). "Track live" → the Live
/// Tracking screen. Offline / no-GPS vehicles get a warning row and a
/// "Details" button instead. The phone button shows only when the driver has
/// a number on file.
class FleetVehicleTile extends ConsumerWidget {
  const FleetVehicleTile({super.key, required this.vehicle});

  final FleetVehicleLocation vehicle;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final now = ref.watch(fleetClockProvider).valueOrNull ?? DateTime.now();
    final snap = FleetLiveSnapshot.fromLocation(vehicle, now: now);
    final sg = context.sg;
    final l10n = context.l10n;
    final v = vehicle;

    void openDetail() =>
        unawaited(context.push('/fleet/vehicles/${v.vehicleId}'));
    void openLive() =>
        unawaited(context.push('/fleet/vehicles/${v.vehicleId}/live'));

    final phone = v.driverPhone?.trim() ?? '';
    final driver = (v.driverName ?? '').trim();
    final subtitle = [
      (v.companyName ?? '').trim().isNotEmpty
          ? v.companyName!.trim()
          : (v.vehicleType ?? '').trim(),
      v.registrationNumber.trim(),
    ].where((s) => s.isNotEmpty).join(' · ');

    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: DecoratedBox(
        decoration: BoxDecoration(
          borderRadius: BorderRadius.circular(AppRadii.lg),
          boxShadow: [
            BoxShadow(
              color: const Color(0xFF0D3329).withValues(alpha: 0.06),
              blurRadius: 16,
              offset: const Offset(0, 6),
            ),
          ],
        ),
        child: Material(
          color: sg.card,
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(AppRadii.lg),
            side: BorderSide(color: sg.border),
          ),
          clipBehavior: Clip.antiAlias,
          child: InkWell(
            onTap: openDetail,
            child: Padding(
              padding: const EdgeInsets.all(14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  // ── Header: avatar + dot, name, company · plate, chip ──
                  Row(
                    children: [
                      _VehicleAvatar(
                        snapshot: snap,
                        vehicleType: v.vehicleType,
                        semanticLabel: snap.statusWord(l10n),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              v.vehicleName,
                              maxLines: 3,
                              overflow: TextOverflow.ellipsis,
                              style: TextStyle(
                                fontSize: 15.5,
                                fontWeight: FontWeight.w700,
                                color: sg.textPrimary,
                              ),
                            ),
                            if (subtitle.isNotEmpty) ...[
                              const SizedBox(height: 3),
                              Text(
                                subtitle,
                                // The plate comes last: a third line keeps it
                                // whole beside a long status chip.
                                maxLines: 3,
                                overflow: TextOverflow.ellipsis,
                                style: TextStyle(
                                  fontSize: 12,
                                  fontWeight: FontWeight.w500,
                                  color: sg.textSecondary,
                                ),
                              ),
                            ],
                          ],
                        ),
                      ),
                      const SizedBox(width: 8),
                      FleetStatusChip(snapshot: snap),
                    ],
                  ),
                  const SizedBox(height: 12),

                  // ── Body: telemetry tiles (online) or warning (offline) ──
                  if (snap.isLive) ...[
                    _TelemetryRow(vehicle: v, snapshot: snap, now: now),
                    if (cleanAddressLine(v.address) case final address?) ...[
                      const SizedBox(height: 8),
                      Row(
                        children: [
                          Icon(Icons.place_outlined,
                              size: 14, color: sg.textMuted),
                          const SizedBox(width: 4),
                          Expanded(
                            child: Text(
                              address,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: TextStyle(
                                fontSize: 12,
                                fontWeight: FontWeight.w500,
                                color: sg.textSecondary,
                              ),
                            ),
                          ),
                        ],
                      ),
                    ],
                  ] else
                    _WarningRow(snapshot: snap, now: now),
                  const SizedBox(height: 12),

                  // ── Footer: driver + actions ──
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          l10n.driver2(
                              driver.isEmpty ? l10n.notAssigned : driver),
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(
                            fontSize: 12,
                            fontWeight: FontWeight.w600,
                            color: sg.textSecondary,
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      _RoundIconButton(
                        icon: Icons.call_outlined,
                        tooltip: phone.isNotEmpty
                            ? l10n.callDriver
                            : l10n.flNoDriverPhone,
                        onTap: phone.isNotEmpty
                            ? () => unawaited(launchPhoneCall(phone))
                            : null,
                      ),
                      const SizedBox(width: 8),
                      if (snap.isLive && v.hasMapCoords)
                        _PillButton(
                          label: l10n.flTrackLive,
                          icon: Icons.near_me_rounded,
                          filled: true,
                          onTap: openLive,
                        )
                      else
                        _PillButton(
                          label: l10n.flDetails,
                          onTap: openDetail,
                        ),
                    ],
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

IconData fleetVehicleIcon(String? vehicleType) {
  final t = (vehicleType ?? '').toLowerCase();
  if (t.contains('bus') ||
      t.contains('coaster') ||
      t.contains('van') ||
      t.contains('hiace')) {
    return Icons.airport_shuttle_rounded;
  }
  if (t.contains('truck') || t.contains('cargo') || t.contains('loader')) {
    return Icons.local_shipping_rounded;
  }
  if (t.contains('bike') || t.contains('motor')) {
    return Icons.two_wheeler_rounded;
  }
  return Icons.directions_car_filled_rounded;
}

class _VehicleAvatar extends StatelessWidget {
  const _VehicleAvatar({
    required this.snapshot,
    required this.vehicleType,
    required this.semanticLabel,
  });

  final FleetLiveSnapshot snapshot;
  final String? vehicleType;
  final String semanticLabel;

  @override
  Widget build(BuildContext context) {
    final live = snapshot.isLive;
    return SizedBox(
      width: 48,
      height: 48,
      child: Stack(
        clipBehavior: Clip.none,
        children: [
          Container(
            width: 48,
            height: 48,
            decoration: BoxDecoration(
              color: (live ? context.sg.brand : context.sg.textMuted)
                  .withValues(alpha: 0.09),
              borderRadius: BorderRadius.circular(AppRadii.md),
            ),
            child: Icon(
              fleetVehicleIcon(vehicleType),
              size: 24,
              color: live ? context.sg.brand : context.sg.textMuted,
            ),
          ),
          Positioned(
            right: -5,
            bottom: -5,
            child: LiveStatusDot(
              state: snapshot.dot,
              pulse: snapshot.pulse,
              semanticLabel: semanticLabel,
            ),
          ),
        ],
      ),
    );
  }
}

class _TelemetryRow extends StatelessWidget {
  const _TelemetryRow({
    required this.vehicle,
    required this.snapshot,
    required this.now,
  });

  final FleetVehicleLocation vehicle;
  final FleetLiveSnapshot snapshot;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    // Speed hides on a stale fix (SG-04), but the last ignition reading
    // inside the online window still holds — an Idle vehicle reads ON.
    final ign = ignitionValue(vehicle.ignition, snapshot.isLive);
    return Row(
      children: [
        Expanded(
          child: FleetMetricTile(
            label: l10n.speed,
            value: snapshot.speedValue(),
          ),
        ),
        const SizedBox(width: 8),
        Expanded(
          child: FleetMetricTile(
            label: 'GPS',
            value: snapshot.gpsAgeValue(l10n, now: now),
            valueColor: gpsAgeColor(snapshot),
          ),
        ),
        const SizedBox(width: 8),
        Expanded(
          child: FleetMetricTile(
            label: l10n.ignition,
            value: ign.text,
            valueColor: ign.color,
          ),
        ),
      ],
    );
  }
}

class _WarningRow extends StatelessWidget {
  const _WarningRow({required this.snapshot, required this.now});

  final FleetLiveSnapshot snapshot;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final noGps = snapshot.isNoGps;
    final String text;
    if (noGps) {
      text = snapshot.status == FleetTrackStatus.neverSeen
          ? l10n.flAwaitingFirstFix
          : l10n.flNoTrackerInstalled;
    } else {
      text = l10n.flNotReportingSince(
        formatRelativeAge(snapshot.lastUpdated, now: now)
            .replaceAll(' ago', ''),
      );
    }
    final fg = context.sg
        .ink(noGps ? const Color(0xFF475569) : const Color(0xFFB42318));
    final bg = noGps
        ? const Color(0xFF94A3B8).withValues(alpha: 0.14)
        : context.sg.danger.withValues(alpha: 0.09);
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(AppRadii.sm),
      ),
      child: Row(
        children: [
          Icon(
            noGps ? Icons.gps_off_rounded : Icons.warning_amber_rounded,
            size: 16,
            color: fg,
          ),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              text,
              maxLines: 2,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontSize: 12,
                fontWeight: FontWeight.w600,
                color: fg,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _RoundIconButton extends StatelessWidget {
  const _RoundIconButton({
    required this.icon,
    required this.tooltip,
    required this.onTap,
  });

  final IconData icon;
  final String tooltip;

  /// Null draws the button greyed out (e.g. no phone on file).
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final enabled = onTap != null;
    return Tooltip(
      message: tooltip,
      child: Semantics(
        button: true,
        enabled: enabled,
        child: Material(
          color: context.sg.card,
          shape: CircleBorder(side: BorderSide(color: context.sg.border)),
          child: InkWell(
            customBorder: const CircleBorder(),
            onTap: onTap,
            child: SizedBox(
              width: 36,
              height: 36,
              child: Icon(
                icon,
                size: 17,
                color: enabled
                    ? context.sg.brand
                    : context.sg.textMuted.withValues(alpha: 0.45),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _PillButton extends StatelessWidget {
  const _PillButton({
    required this.label,
    required this.onTap,
    this.icon,
    this.filled = false,
  });

  final String label;
  final IconData? icon;
  final bool filled;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final sg = context.sg;
    final fg = filled ? Colors.white : sg.textPrimary;
    return Material(
      color: filled ? AppColors.primary : sg.card,
      shape: StadiumBorder(
        side: filled ? BorderSide.none : BorderSide(color: sg.border),
      ),
      child: InkWell(
        customBorder: const StadiumBorder(),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 9),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (icon != null) ...[
                Icon(icon, size: 14, color: fg),
                const SizedBox(width: 6),
              ],
              Text(
                label,
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: FontWeight.w700,
                  color: fg,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
