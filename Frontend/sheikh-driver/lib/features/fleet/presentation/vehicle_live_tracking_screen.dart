import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../domain/fleet_display.dart';
import '../domain/fleet_models.dart';
import '../domain/fleet_status.dart';
import '../domain/gps_freshness.dart';
import 'fleet_hub_notifier.dart';
import 'vehicle_detail_screen.dart' show vehicleGpsInfoProvider;
import 'vehicle_live_tracking_notifier.dart';
import 'widgets/fleet_status_chip.dart';
import 'widgets/live_status_dot.dart';
import 'widgets/pulse_vehicle_overlay.dart';
import 'widgets/vehicle_comms_buttons.dart';
import 'widgets/vehicle_pulse_icons.dart';

/// Live Tracking — Figma "02 · Vehicle — Live Tracking".
///
/// Full-screen map with today's route, a pulsing vehicle marker that follows
/// the live feed, and a bottom sheet with status, telemetry (speed, last GPS,
/// ignition, device battery), today's trip summary and actions (call driver,
/// route history, vehicle details).
///
/// Position comes from the Fleet hub's realtime roster (SignalR / poll), then
/// the vehicle's GPS snapshot, then the vehicle record — first one with a
/// valid fix wins.
class VehicleLiveTrackingScreen extends ConsumerStatefulWidget {
  const VehicleLiveTrackingScreen({super.key, required this.vehicleId});

  final int vehicleId;

  @override
  ConsumerState<VehicleLiveTrackingScreen> createState() =>
      _VehicleLiveTrackingScreenState();
}

class _VehicleLiveTrackingScreenState
    extends ConsumerState<VehicleLiveTrackingScreen> {
  static const _sheetInitial = 0.46;
  static const _sheetMin = 0.24;
  static const _sheetMax = 0.88;

  /// Today's trail and summary are re-fetched this often while open.
  static const _historyRefresh = Duration(minutes: 2);

  GoogleMapController? _map;
  final _stackKey = GlobalKey();
  final _pulsePos = ValueNotifier<Offset?>(null);
  final _sheetExtent = ValueNotifier<double>(_sheetInitial);

  bool _follow = true;
  bool _programmaticMove = false;
  bool _pulseSyncScheduled = false;
  LatLng? _lastFollowed;
  LatLng? _currentPos;
  MapType _mapType = MapType.normal;

  BitmapDescriptor? _icon;
  FleetTrackStatus? _iconStatus;
  Timer? _historyTimer;

  @override
  void initState() {
    super.initState();
    _historyTimer = Timer.periodic(_historyRefresh, (_) {
      if (!mounted) return;
      ref.invalidate(vehicleTodayTrailProvider(widget.vehicleId));
      ref.invalidate(vehicleTodaySummaryProvider(widget.vehicleId));
    });
  }

  @override
  void dispose() {
    _historyTimer?.cancel();
    _pulsePos.dispose();
    _sheetExtent.dispose();
    super.dispose();
  }

  void _ensureIcon(FleetTrackStatus status) {
    if (_iconStatus == status) return;
    _iconStatus = status;
    final dpr = MediaQuery.devicePixelRatioOf(context);
    unawaited(
      VehiclePulseIcons.iconFor(status, devicePixelRatio: dpr).then((icon) {
        if (!mounted || _iconStatus != status) return;
        setState(() => _icon = icon);
      }),
    );
  }

  void _schedulePulseSync() {
    if (_pulseSyncScheduled) return;
    _pulseSyncScheduled = true;
    WidgetsBinding.instance.addPostFrameCallback((_) async {
      _pulseSyncScheduled = false;
      if (!mounted) return;
      final offset = await mapLatLngToOverlayOffset(
        map: _map,
        target: _currentPos,
        stackKey: _stackKey,
      );
      if (!mounted) return;
      _pulsePos.value = offset;
    });
  }

  Future<void> _centerOn(LatLng target, {bool animate = true}) async {
    final map = _map;
    if (map == null) return;
    _programmaticMove = true;
    _lastFollowed = target;
    final update = CameraUpdate.newLatLng(target);
    try {
      if (animate) {
        await map.animateCamera(update);
      } else {
        await map.moveCamera(update);
      }
    } catch (_) {
      // Map disposed mid-animation — nothing to do.
    }
  }

  void _maybeFollow(LatLng pos) {
    if (!_follow || _map == null) return;
    final last = _lastFollowed;
    if (last != null &&
        (last.latitude - pos.latitude).abs() < 0.000005 &&
        (last.longitude - pos.longitude).abs() < 0.000005) {
      return;
    }
    // Mark now so rebuilds before the frame do not queue the same move twice.
    _lastFollowed = pos;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) unawaited(_centerOn(pos));
    });
  }

  void _back() {
    if (context.canPop()) {
      context.pop();
    } else {
      context.go('/fleet');
    }
  }

  @override
  Widget build(BuildContext context) {
    final id = widget.vehicleId;
    final l10n = context.l10n;
    final hubAsync = ref.watch(fleetHubProvider);
    final live = hubAsync.valueOrNull?.locations
        .where((v) => v.vehicleId == id)
        .firstOrNull;
    final detailAsync = ref.watch(vehicleDetailProvider(id));
    final detail = detailAsync.valueOrNull;
    final gpsAsync = ref.watch(vehicleGpsInfoProvider(id));
    final gps = gpsAsync.valueOrNull;
    final now = ref.watch(fleetClockProvider).valueOrNull ?? DateTime.now();
    final session = ref.watch(fleetSessionProvider);
    final canHistory =
        session?.hasPermission(FleetPermissions.gpsView) ?? false;

    // ── Resolve the best current position + telemetry ──
    LatLng? pos;
    if (live != null && hasValidFleetCoords(live.latitude, live.longitude)) {
      pos = LatLng(live.latitude!, live.longitude!);
    } else if (gps != null &&
        hasValidFleetCoords(gps.latitude, gps.longitude)) {
      pos = LatLng(gps.latitude!, gps.longitude!);
    } else if (detail != null &&
        hasValidFleetCoords(
            detail.locationLatitude, detail.locationLongitude)) {
      pos = LatLng(detail.locationLatitude!, detail.locationLongitude!);
    }
    final lastUpdated =
        live?.lastUpdated ?? gps?.lastUpdate ?? detail?.locationLastUpdate;
    final speed = live?.speed ?? gps?.speed ?? detail?.locationSpeed ?? 0.0;
    final ignition =
        live?.ignition ?? gps?.lastIgnition ?? detail?.engineIgnition;
    final status = live?.status ??
        resolveFleetStatus(
          speed: speed,
          ignition: ignition,
          lastUpdated: lastUpdated,
          hasGps: pos != null,
        );
    final snap = FleetLiveSnapshot.of(
      status: status,
      lastUpdated: lastUpdated,
      hasCoords: pos != null,
      speed: speed,
      ignition: ignition,
      isGpsValid: live?.isGpsValid ?? true,
      now: now,
    );

    final name = (live?.vehicleName ?? detail?.name ?? '').trim().isNotEmpty
        ? (live?.vehicleName ?? detail!.name).trim()
        : 'Vehicle #$id';
    final plate =
        (live?.registrationNumber ?? detail?.registrationNumber ?? '').trim();

    final stillLoading =
        hubAsync.isLoading || detailAsync.isLoading || gpsAsync.isLoading;
    if (pos == null) {
      return _NoPositionScaffold(
        title: plate.isEmpty ? name : '$plate · $name',
        loading: stillLoading,
        onBack: _back,
        onDetails: () => context.push('/fleet/vehicles/$id'),
      );
    }

    final LatLng position = pos;
    _currentPos = position;
    _ensureIcon(status);
    _maybeFollow(position);
    _schedulePulseSync();

    final trail = canHistory
        ? (ref.watch(vehicleTodayTrailProvider(id)).valueOrNull ??
            const <LatLng>[])
        : const <LatLng>[];
    final drawnTrail = trailWithLivePoint(trail, position);
    final heading = live?.heading ?? gps?.heading ?? 0.0;
    final rotates = VehiclePulseIcons.rotatesWithHeading(status);
    final media = MediaQuery.of(context);
    final height = media.size.height;
    final topInset = media.padding.top;

    final dark = Theme.of(context).brightness == Brightness.dark;
    return AnnotatedRegion<SystemUiOverlayStyle>(
      // Map tiles are light: keep status-bar icons readable over them.
      value: dark || _mapType != MapType.normal
          ? SystemUiOverlayStyle.light
          : SystemUiOverlayStyle.dark,
      child: Scaffold(
        backgroundColor: context.sg.surface,
        body: Stack(
          key: _stackKey,
          children: [
            Positioned.fill(
              child: GoogleMap(
                initialCameraPosition:
                    CameraPosition(target: position, zoom: 15.5),
                padding: EdgeInsets.only(
                  top: topInset + 64,
                  bottom: height * _sheetInitial - 24,
                ),
                mapType: _mapType,
                zoomControlsEnabled: false,
                myLocationButtonEnabled: false,
                mapToolbarEnabled: false,
                compassEnabled: false,
                markers: {
                  Marker(
                    markerId: MarkerId('v$id'),
                    position: position,
                    icon: _icon ??
                        BitmapDescriptor.defaultMarkerWithHue(
                          BitmapDescriptor.hueAzure,
                        ),
                    anchor: const Offset(0.5, 0.5),
                    flat: true,
                    rotation: rotates ? heading : 0.0,
                    zIndexInt: 3,
                  ),
                },
                polylines: {
                  if (drawnTrail.length >= 2)
                    Polyline(
                      polylineId: const PolylineId('today'),
                      points: drawnTrail,
                      color: AppColors.primary,
                      width: 5,
                      jointType: JointType.round,
                      startCap: Cap.roundCap,
                      endCap: Cap.roundCap,
                    ),
                },
                circles: {
                  if (drawnTrail.length >= 2)
                    Circle(
                      circleId: const CircleId('start'),
                      center: drawnTrail.first,
                      radius: 7,
                      fillColor: AppColors.primary,
                      strokeColor: Colors.white,
                      strokeWidth: 3,
                      zIndex: 2,
                    ),
                },
                onMapCreated: (c) {
                  _map = c;
                  _lastFollowed = position;
                  _schedulePulseSync();
                },
                onCameraMoveStarted: () {
                  // A user gesture pauses follow until "recenter" is tapped.
                  if (!_programmaticMove && _follow) {
                    setState(() => _follow = false);
                  }
                },
                onCameraMove: (_) => _schedulePulseSync(),
                onCameraIdle: () {
                  _programmaticMove = false;
                  _schedulePulseSync();
                },
              ),
            ),

            // Pulse rings around the marker while the fix is live.
            Positioned.fill(
              child: ValueListenableBuilder<Offset?>(
                valueListenable: _pulsePos,
                builder: (_, p, __) => PulseVehicleOverlay(
                  screenPosition: p,
                  status: status,
                  headingDegrees: heading,
                  visible: snap.pulse,
                  showDisc: false,
                  discRadius: 16,
                ),
              ),
            ),

            // Top bar: back · title pill (→ details) · map type.
            Positioned(
              top: topInset + 10,
              left: 16,
              right: 16,
              child: Row(
                children: [
                  _MapCircleButton(
                    icon: Icons.arrow_back_rounded,
                    tooltip: l10n.back,
                    onTap: _back,
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Center(
                      child: _TitlePill(
                        snapshot: snap,
                        text: plate.isEmpty ? name : '$plate · $name',
                        onTap: () => context.push('/fleet/vehicles/$id'),
                      ),
                    ),
                  ),
                  const SizedBox(width: 10),
                  _MapCircleButton(
                    icon: _mapType == MapType.normal
                        ? Icons.layers_outlined
                        : Icons.map_outlined,
                    tooltip: 'Map type',
                    onTap: () => setState(() {
                      _mapType = _mapType == MapType.normal
                          ? MapType.hybrid
                          : MapType.normal;
                    }),
                  ),
                ],
              ),
            ),

            // Recenter / follow — rides just above the sheet.
            ValueListenableBuilder<double>(
              valueListenable: _sheetExtent,
              builder: (_, extent, child) => Positioned(
                right: 16,
                bottom: height * extent + 12,
                child: child!,
              ),
              child: _MapCircleButton(
                icon: _follow
                    ? Icons.navigation_rounded
                    : Icons.my_location_rounded,
                tooltip: l10n.flRecenter,
                iconColor: context.sg.brand,
                size: 46,
                onTap: () {
                  setState(() => _follow = true);
                  unawaited(_centerOn(position));
                },
              ),
            ),

            NotificationListener<DraggableScrollableNotification>(
              onNotification: (n) {
                _sheetExtent.value = n.extent;
                return false;
              },
              child: DraggableScrollableSheet(
                initialChildSize: _sheetInitial,
                minChildSize: _sheetMin,
                maxChildSize: _sheetMax,
                snap: true,
                snapSizes: const [_sheetInitial],
                builder: (ctx, controller) => _LiveSheet(
                  controller: controller,
                  vehicleId: id,
                  live: live,
                  detail: detail,
                  gps: gps,
                  snapshot: snap,
                  ignition: ignition,
                  now: now,
                  canHistory: canHistory,
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _LiveSheet extends ConsumerWidget {
  const _LiveSheet({
    required this.controller,
    required this.vehicleId,
    required this.live,
    required this.detail,
    required this.gps,
    required this.snapshot,
    required this.ignition,
    required this.now,
    required this.canHistory,
  });

  final ScrollController controller;
  final int vehicleId;
  final FleetVehicleLocation? live;
  final VehicleDetail? detail;
  final VehicleGpsInfo? gps;
  final FleetLiveSnapshot snapshot;
  final bool? ignition;
  final DateTime now;
  final bool canHistory;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = context.l10n;
    final sg = context.sg;
    final snap = snapshot;

    final name = (live?.vehicleName ?? detail?.name ?? '').trim();
    final company = (live?.companyName ?? '').trim();
    final plate =
        (live?.registrationNumber ?? detail?.registrationNumber ?? '').trim();
    final makeModel = [detail?.make, detail?.model]
        .whereType<String>()
        .map((s) => s.trim())
        .where((s) => s.isNotEmpty)
        .join(' ');
    final type = makeModel.isNotEmpty
        ? makeModel
        : (live?.vehicleType ?? detail?.vehicleType ?? '').trim();
    final driver = _firstNonEmpty(live?.driverName, detail?.driverName);
    final phone = _firstNonEmpty(live?.driverPhone, detail?.driverPhone);
    final battery =
        live?.batteryLevel ?? gps?.batteryLevel ?? detail?.batteryLevel;
    final address = cleanAddressLine(
      _firstNonEmpty(live?.address, gps?.address) ?? detail?.address,
    );
    final ign = ignitionValue(ignition, snap.isLive);

    final statusLine = [
      snap.statusWord(l10n),
      if (plate.isNotEmpty) plate,
      if (type.isNotEmpty) type,
    ].join(' · ');

    final summaryAsync =
        canHistory ? ref.watch(vehicleTodaySummaryProvider(vehicleId)) : null;
    final summary = summaryAsync?.valueOrNull;
    final summaryPending = summaryAsync?.isLoading ?? false;
    String sv(String Function(TripAnalyticsSummary s) f) =>
        summary != null ? f(summary) : (summaryPending ? '…' : '—');

    return DecoratedBox(
      decoration: BoxDecoration(
        color: sg.card,
        borderRadius: const BorderRadius.vertical(top: Radius.circular(24)),
        boxShadow: [
          BoxShadow(
            color: Colors.black.withValues(alpha: 0.10),
            blurRadius: 18,
            offset: const Offset(0, -4),
          ),
        ],
      ),
      child: ListView(
        controller: controller,
        padding: EdgeInsets.fromLTRB(
          18,
          10,
          18,
          MediaQuery.paddingOf(context).bottom + 20,
        ),
        children: [
          Center(
            child: Container(
              width: 36,
              height: 4,
              decoration: BoxDecoration(
                color: sg.border,
                borderRadius: BorderRadius.circular(2),
              ),
            ),
          ),
          const SizedBox(height: 14),

          // ── Title + status ──
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      [
                        name.isEmpty ? 'Vehicle #$vehicleId' : name,
                        if (company.isNotEmpty) company,
                      ].join(' · '),
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 17,
                        fontWeight: FontWeight.w700,
                        color: sg.textPrimary,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Row(
                      children: [
                        Container(
                          width: 8,
                          height: 8,
                          decoration: BoxDecoration(
                            color: snap.color,
                            shape: BoxShape.circle,
                          ),
                        ),
                        const SizedBox(width: 6),
                        Expanded(
                          child: Text(
                            statusLine,
                            maxLines: 2,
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
                    const SizedBox(height: 2),
                    Text(
                      l10n.driver2(driver ?? l10n.notAssigned),
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 12,
                        fontWeight: FontWeight.w500,
                        color: sg.textSecondary,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(width: 8),
              FleetStatusChip(snapshot: snap),
            ],
          ),

          if (snap.isOffline) ...[
            const SizedBox(height: 12),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
              decoration: BoxDecoration(
                color: context.sg.danger.withValues(alpha: 0.09),
                borderRadius: BorderRadius.circular(AppRadii.sm),
              ),
              child: Row(
                children: [
                  Icon(Icons.warning_amber_rounded,
                      size: 16, color: context.sg.ink(const Color(0xFFB42318))),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(
                      l10n.flOfflineHint,
                      style: TextStyle(
                        fontSize: 12,
                        fontWeight: FontWeight.w600,
                        color: context.sg.ink(const Color(0xFFB42318)),
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
          const SizedBox(height: 14),

          // ── Telemetry 2×2 ──
          Row(
            children: [
              Expanded(
                child: FleetMetricTile(
                  icon: Icons.speed_rounded,
                  label: l10n.speed,
                  value: snap.speedValue(),
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: FleetMetricTile(
                  icon: Icons.gps_fixed_rounded,
                  label: l10n.flLastGps,
                  value: snap.gpsAgeValue(l10n, now: now),
                  valueColor: gpsAgeColor(snap),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Row(
            children: [
              Expanded(
                child: FleetMetricTile(
                  icon: Icons.bolt_rounded,
                  label: l10n.ignition,
                  value: ign.text,
                  valueColor: ign.color,
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: FleetMetricTile(
                  icon: Icons.battery_charging_full_rounded,
                  label: l10n.flDeviceBattery,
                  value: battery != null
                      ? '${battery.clamp(0, 100).toStringAsFixed(0)}%'
                      : '—',
                ),
              ),
            ],
          ),

          if (address != null) ...[
            const SizedBox(height: 12),
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Icon(Icons.place_outlined, size: 16, color: sg.textMuted),
                const SizedBox(width: 6),
                Expanded(
                  child: Text(
                    address,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      fontSize: 12.5,
                      fontWeight: FontWeight.w500,
                      color: sg.textSecondary,
                    ),
                  ),
                ),
              ],
            ),
          ],

          // ── Today's trip summary ──
          if (canHistory) ...[
            const SizedBox(height: 14),
            SgEqualHeightGrid(
              columns: 3,
              children: [
                _SummaryTile(
                  label: l10n.flTodayDistance,
                  value: sv((s) => formatTripKm(s.distanceKm)),
                ),
                _SummaryTile(
                  label: l10n.flStops,
                  value: sv((s) => '${s.stopCount}'),
                ),
                _SummaryTile(
                  label: l10n.flDriveTime,
                  value: sv((s) => formatDriveMinutes(s.drivingMinutes)),
                ),
              ],
            ),
          ],
          const SizedBox(height: 16),

          // ── Actions ──
          Row(
            children: [
              Expanded(
                child: OutlinedButton.icon(
                  onPressed: phone == null
                      ? null
                      : () => unawaited(launchPhoneCall(phone)),
                  icon: const Icon(Icons.call_outlined, size: 17),
                  label: SgFitText(
                    minScale: 0.6,
                    child: Text(
                      phone == null ? l10n.flNoDriverPhone : l10n.callDriver,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                    ),
                  ),
                  style: OutlinedButton.styleFrom(
                    foregroundColor: sg.textPrimary,
                    side: BorderSide(color: sg.border),
                    padding:
                        const EdgeInsets.symmetric(horizontal: 8, vertical: 13),
                    shape: RoundedRectangleBorder(
                      borderRadius: BorderRadius.circular(AppRadii.md),
                    ),
                  ),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: FilledButton.icon(
                  onPressed: () => context.push(
                    canHistory
                        ? '/fleet/vehicles/$vehicleId/history?preset=today'
                        : '/fleet/vehicles/$vehicleId',
                  ),
                  icon: Icon(
                    canHistory ? Icons.route_rounded : Icons.info_outline,
                    size: 17,
                  ),
                  label: SgFitText(
                    child: Text(
                      canHistory ? l10n.flRouteHistory : l10n.flVehicleDetails,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                    ),
                  ),
                  style: FilledButton.styleFrom(
                    backgroundColor: AppColors.primary,
                    foregroundColor: Colors.white,
                    padding:
                        const EdgeInsets.symmetric(horizontal: 8, vertical: 13),
                    shape: RoundedRectangleBorder(
                      borderRadius: BorderRadius.circular(AppRadii.md),
                    ),
                  ),
                ),
              ),
            ],
          ),
          if (canHistory)
            Center(
              child: TextButton(
                onPressed: () => context.push('/fleet/vehicles/$vehicleId'),
                child: Text('${l10n.flVehicleDetails} →'),
              ),
            ),
        ],
      ),
    );
  }

  static String? _firstNonEmpty(String? a, String? b) {
    final x = a?.trim();
    if (x != null && x.isNotEmpty) return x;
    final y = b?.trim();
    if (y != null && y.isNotEmpty) return y;
    return null;
  }
}

class _SummaryTile extends StatelessWidget {
  const _SummaryTile({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    final sg = context.sg;
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
      decoration: BoxDecoration(
        color: sg.card,
        borderRadius: BorderRadius.circular(AppRadii.sm),
        border: Border.all(color: sg.border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          SgFitText(
            child: Text(
              label.toUpperCase(),
              maxLines: 2,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontSize: 9,
                fontWeight: FontWeight.w700,
                letterSpacing: 0.5,
                color: sg.textMuted,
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
                color: sg.textPrimary,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _TitlePill extends StatelessWidget {
  const _TitlePill({
    required this.snapshot,
    required this.text,
    required this.onTap,
  });

  final FleetLiveSnapshot snapshot;
  final String text;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final sg = context.sg;
    return Material(
      color: sg.card,
      elevation: 3,
      shadowColor: Colors.black26,
      shape: const StadiumBorder(),
      child: InkWell(
        customBorder: const StadiumBorder(),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(10, 8, 14, 8),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              LiveStatusDot(
                state: snapshot.dot,
                pulse: snapshot.pulse,
                size: 18,
              ),
              const SizedBox(width: 8),
              Flexible(
                child: Text(
                  text,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w700,
                    color: sg.textPrimary,
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _MapCircleButton extends StatelessWidget {
  const _MapCircleButton({
    required this.icon,
    required this.tooltip,
    required this.onTap,
    this.iconColor,
    this.size = 42,
  });

  final IconData icon;
  final String tooltip;
  final VoidCallback onTap;
  final Color? iconColor;
  final double size;

  @override
  Widget build(BuildContext context) {
    return Tooltip(
      message: tooltip,
      child: Material(
        color: context.sg.card,
        elevation: 3,
        shadowColor: Colors.black26,
        shape: const CircleBorder(),
        child: InkWell(
          customBorder: const CircleBorder(),
          onTap: onTap,
          child: SizedBox(
            width: size,
            height: size,
            child: Icon(
              icon,
              size: 20,
              color: iconColor ?? context.sg.textPrimary,
            ),
          ),
        ),
      ),
    );
  }
}

class _NoPositionScaffold extends StatelessWidget {
  const _NoPositionScaffold({
    required this.title,
    required this.loading,
    required this.onBack,
    required this.onDetails,
  });

  final String title;
  final bool loading;
  final VoidCallback onBack;
  final VoidCallback onDetails;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        leading: IconButton(
          icon: const Icon(Icons.arrow_back_rounded),
          tooltip: context.l10n.back,
          onPressed: onBack,
        ),
        title: Text(title, maxLines: 1, overflow: TextOverflow.ellipsis),
      ),
      body: loading
          ? const Center(child: SgBrandLoader())
          : SgEmptyState(
              icon: Icons.gps_off_rounded,
              title: context.l10n.flNoPositionYet,
              subtitle: context.l10n.trackerMayBeOfflineOrAwaiting,
              actionLabel: context.l10n.flVehicleDetails,
              onAction: onDetails,
            ),
    );
  }
}
