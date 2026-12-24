import 'dart:async';
import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../features/auth/data/auth_repository.dart';
import '../../../shared/widgets/sg_fit_text.dart';
import '../../ai/presentation/widgets/ai_assistant_fab.dart';
import '../../gps_operator/data/geofence_api.dart';
import '../domain/fleet_models.dart';
import '../domain/gps_freshness.dart';
import 'fleet_hub_notifier.dart';
import 'fleet_vehicle_filters.dart';
import 'vehicle_commands_sheet.dart';
import '../services/fleet_realtime_service.dart';
import 'widgets/fleet_kpi_strip.dart';
import 'widgets/pulse_vehicle_overlay.dart';
import 'widgets/vehicle_live_map_sheet.dart';
import 'widgets/vehicle_pulse_icons.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../../core/l10n/l10n.dart';

class FleetLiveMapScreen extends ConsumerStatefulWidget {
  const FleetLiveMapScreen({super.key});

  @override
  ConsumerState<FleetLiveMapScreen> createState() => _FleetLiveMapScreenState();
}

class _FleetLiveMapScreenState extends ConsumerState<FleetLiveMapScreen> {
  GoogleMapController? _map;
  int? _selectedId;
  bool _initialFitDone = false;
  bool _userMovedCamera = false;
  bool _programmaticCamera = false;
  bool _follow = false;
  List<GpsGeofenceItem> _geofences = const [];
  // Geofence shapes are parsed once when the list loads, not re-decoded from
  // GeoJSON on every rebuild / camera-move frame.
  Set<Circle> _geofenceCircleCache = const {};
  Set<Polygon> _geofencePolygonCache = const {};
  MapType _mapType = MapType.normal;
  double _devicePixelRatio = 2;
  final Map<FleetTrackStatus, BitmapDescriptor> _icons = {};
  final Map<FleetTrackStatus, BitmapDescriptor> _selectedIcons = {};
  bool _iconsReady = false;
  LatLng? _lastFollowPos;
  // The selected-vehicle pulse position follows the camera. Holding it in a
  // ValueNotifier lets a camera move repaint only the pulse overlay, instead
  // of setState rebuilding the whole map and every marker each frame.
  final ValueNotifier<Offset?> _pulseScreenPos = ValueNotifier<Offset?>(null);
  final GlobalKey _mapStackKey = GlobalKey();
  bool _pulseSyncScheduled = false;
  // KPI panel overlays the top of the map; its measured bottom edge becomes the
  // map's top padding so fit/centre never park a vehicle underneath it.
  static const _kpiPanelTop = 8.0;
  final GlobalKey _kpiPanelKey = GlobalKey();
  double _kpiPanelBottom = 0;
  bool _kpiMeasureScheduled = false;

  static const _fallbackCamera = CameraPosition(
    target: LatLng(24.8607, 67.0011), // Karachi — only when no vehicles
    zoom: 11,
  );

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      _devicePixelRatio = MediaQuery.devicePixelRatioOf(context);
      unawaited(_loadIcons());
    });
    unawaited(_loadGeofences());
  }

  Future<void> _loadIcons() async {
    VehiclePulseIcons.clearCache();
    final next = <FleetTrackStatus, BitmapDescriptor>{};
    final selected = <FleetTrackStatus, BitmapDescriptor>{};
    for (final s in FleetTrackStatus.values) {
      next[s] = await VehiclePulseIcons.iconFor(
        s,
        devicePixelRatio: _devicePixelRatio,
      );
      selected[s] = await VehiclePulseIcons.iconFor(
        s,
        devicePixelRatio: _devicePixelRatio,
        selected: true,
      );
    }
    if (!mounted) return;
    setState(() {
      _icons
        ..clear()
        ..addAll(next);
      _selectedIcons
        ..clear()
        ..addAll(selected);
      _iconsReady = true;
    });
  }

  Future<void> _loadGeofences() async {
    try {
      final rows = await ref.read(geofenceApiProvider).list();
      if (!mounted) return;
      final active = rows.where((g) => g.isActive).toList();
      setState(() {
        _geofences = active;
        // Parse the GeoJSON rings and build the shape sets once here.
        _geofenceCircleCache = _buildGeofenceCircles();
        _geofencePolygonCache = _buildGeofencePolygons();
      });
    } catch (_) {
      // Overlay only: no geofences (or the add-on is off) leaves the map as is.
    }
  }

  Set<Circle> _buildGeofenceCircles() {
    return _geofences
        .where((g) => g.isCircle && g.radiusMeters > 0)
        .map(
          (g) => Circle(
            circleId: CircleId('gf${g.id}'),
            center: LatLng(g.centerLat, g.centerLng),
            radius: g.radiusMeters,
            fillColor: AppColors.primary.withValues(alpha: 0.12),
            strokeColor: AppColors.primary.withValues(alpha: 0.55),
            strokeWidth: 2,
          ),
        )
        .toSet();
  }

  Set<Polygon> _buildGeofencePolygons() {
    final out = <Polygon>{};
    for (final g in _geofences.where((x) => x.isPolygon)) {
      final points = _parseGeoJsonRing(g.geoJson);
      if (points.length < 3) continue;
      out.add(
        Polygon(
          polygonId: PolygonId('gfp${g.id}'),
          points: points,
          fillColor: AppColors.primary.withValues(alpha: 0.12),
          strokeColor: AppColors.primary.withValues(alpha: 0.55),
          strokeWidth: 2,
        ),
      );
    }
    return out;
  }

  /// Best-effort GeoJSON Polygon / MultiPolygon / Feature outer-ring parser.
  List<LatLng> _parseGeoJsonRing(String? geoJson) {
    final raw = geoJson?.trim();
    if (raw == null || raw.isEmpty) return const [];
    try {
      final decoded = jsonDecode(raw);
      List<dynamic>? ring;
      if (decoded is Map) {
        final geom = decoded['geometry'] is Map
            ? Map<String, dynamic>.from(decoded['geometry'] as Map)
            : decoded;
        final type = (geom['type'] ?? '').toString().toLowerCase();
        final coords = geom['coordinates'];
        if (type == 'polygon' && coords is List && coords.isNotEmpty) {
          ring = coords.first is List ? coords.first as List : null;
        } else if (type == 'multipolygon' &&
            coords is List &&
            coords.isNotEmpty) {
          final firstPoly = coords.first;
          if (firstPoly is List && firstPoly.isNotEmpty) {
            ring = firstPoly.first is List ? firstPoly.first as List : null;
          }
        } else if (coords is List &&
            coords.isNotEmpty &&
            coords.first is List) {
          // Bare coordinates array fallback.
          ring = coords.first as List;
        }
      } else if (decoded is List && decoded.isNotEmpty) {
        ring = decoded.first is List ? decoded.first as List : decoded;
      }
      if (ring == null) return const [];
      final points = <LatLng>[];
      for (final c in ring) {
        if (c is! List || c.length < 2) continue;
        final lng = (c[0] as num?)?.toDouble();
        final lat = (c[1] as num?)?.toDouble();
        if (lat == null || lng == null) continue;
        points.add(LatLng(lat, lng));
      }
      return points;
    } catch (_) {
      return const [];
    }
  }

  /// Hide the AI bubble while the vehicle card owns the bottom-right corner.
  void _syncAiFab(bool cardOpen) {
    final notifier = ref.read(aiFabSuppressedProvider.notifier);
    if (notifier.state != cardOpen) notifier.state = cardOpen;
  }

  @override
  void deactivate() {
    // Leaving the map: give the bubble back to other tabs. Deferred, since a
    // provider must not change while the widget tree is being finalised.
    final notifier = ref.read(aiFabSuppressedProvider.notifier);
    Future.microtask(() => notifier.state = false);
    super.deactivate();
  }

  @override
  void dispose() {
    _pulseScreenPos.dispose();
    _map?.dispose();
    super.dispose();
  }

  BitmapDescriptor _iconFor(FleetTrackStatus status, {required bool selected}) {
    final map = selected ? _selectedIcons : _icons;
    return map[status] ??
        _icons[status] ??
        BitmapDescriptor.defaultMarkerWithHue(BitmapDescriptor.hueAzure);
  }

  /// Map pins: every vehicle with last-known coords (search applied).
  ///
  /// Connection "Online" must not hide offline last-known pins — that filter is
  /// for the fleet list KPIs. Activity chips (Moving/Idle/Parked) and Offline
  /// still narrow pins when explicitly selected.
  List<FleetVehicleLocation> _pinLocations(FleetHubState hub) {
    var list = hub.locations.where((v) => v.hasMapCoords).toList();
    final q = hub.search.trim().toLowerCase();
    if (q.isNotEmpty) {
      list = list
          .where(
            (v) =>
                v.vehicleName.toLowerCase().contains(q) ||
                v.registrationNumber.toLowerCase().contains(q) ||
                (v.driverName?.toLowerCase().contains(q) ?? false),
          )
          .toList();
    }
    switch (hub.statusFilter) {
      case FleetStatusFilterOption.all:
        // Show online + offline last-known positions by default.
        return list;
      case FleetStatusFilterOption.online:
      case FleetStatusFilterOption.unknown:
      case FleetStatusFilterOption.moving:
      case FleetStatusFilterOption.idle:
      case FleetStatusFilterOption.parked:
      case FleetStatusFilterOption.offline:
        return list.where(hub.filters.matches).toList();
    }
  }

  Set<Marker> _markers(List<FleetVehicleLocation> locations) {
    return locations.map(
      (v) {
        final selected = v.vehicleId == _selectedId;
        final rotates = VehiclePulseIcons.rotatesWithHeading(v.status);
        return Marker(
          markerId: MarkerId('v${v.vehicleId}'),
          position: LatLng(v.latitude!, v.longitude!),
          rotation: rotates ? (v.heading ?? 0) : 0,
          flat: true,
          anchor: const Offset(0.5, 0.5),
          zIndexInt: selected ? 10 : 1,
          icon: _iconFor(v.status, selected: selected),
          infoWindow: InfoWindow.noText,
          onTap: () => _selectVehicle(v.vehicleId),
        );
      },
    ).toSet();
  }

  Future<void> _zoomBy(double delta) async {
    final map = _map;
    if (map == null) return;
    _programmaticCamera = true;
    try {
      await map.animateCamera(CameraUpdate.zoomBy(delta));
    } catch (_) {
    } finally {
      Future<void>.delayed(const Duration(milliseconds: 400), () {
        _programmaticCamera = false;
      });
    }
  }

  void _schedulePulseSync(LatLng? target) {
    if (_pulseSyncScheduled) return;
    _pulseSyncScheduled = true;
    WidgetsBinding.instance.addPostFrameCallback((_) async {
      _pulseSyncScheduled = false;
      if (!mounted) return;
      final offset = await mapLatLngToOverlayOffset(
        map: _map,
        target: target,
        stackKey: _mapStackKey,
        devicePixelRatio: _devicePixelRatio,
      );
      if (!mounted) return;
      // Only the pulse overlay listens to this — no full rebuild on camera move.
      _pulseScreenPos.value = offset;
    });
  }

  void _selectVehicle(int id) {
    _pulseScreenPos.value = null;
    setState(() {
      _selectedId = id;
      _follow = true;
      _userMovedCamera = false;
    });
    final hub = ref.read(fleetHubProvider).valueOrNull;
    final v = hub?.locations.where((e) => e.vehicleId == id).firstOrNull;
    if (v?.hasMapCoords == true) {
      final ll = LatLng(v!.latitude!, v.longitude!);
      unawaited(_centerOn(ll, zoom: 15));
      _schedulePulseSync(ll);
    }
  }

  Color _connectionColor() {
    final hub = ref.read(fleetHubProvider).valueOrNull;
    final status = hub?.realtimeStatus ?? 'disconnected';
    if (status == 'connected') return AppColors.success;
    if (status == 'reconnecting') return AppColors.warning;
    if (status == 'no_token') return context.sg.textMuted;
    return AppColors.error;
  }

  /// Prefer SignalR last event, then freshest GPS / fleet refresh from hub.
  DateTime? get _lastSyncAt {
    final hub = ref.read(fleetHubProvider).valueOrNull;
    final signalrAt = FleetRealtimeService.instance.lastLocationAt;
    final pollAt = hub?.lastGpsAt ?? hub?.lastFleetRefreshAt;
    if (signalrAt == null) return pollAt;
    if (pollAt == null) return signalrAt;
    return signalrAt.isAfter(pollAt) ? signalrAt : pollAt;
  }

  CameraPosition _initialCamera(List<FleetVehicleLocation> locations) {
    final pts = locations
        .where((v) => v.hasMapCoords)
        .map((v) => LatLng(v.latitude!, v.longitude!))
        .toList();
    if (pts.isEmpty) return _fallbackCamera;
    if (pts.length == 1) {
      return CameraPosition(target: pts.first, zoom: 14);
    }
    var sumLat = 0.0;
    var sumLng = 0.0;
    for (final p in pts) {
      sumLat += p.latitude;
      sumLng += p.longitude;
    }
    return CameraPosition(
      target: LatLng(sumLat / pts.length, sumLng / pts.length),
      zoom: 11,
    );
  }

  Future<void> _animateCamera(CameraUpdate update) async {
    final map = _map;
    if (map == null || !mounted) return;
    _programmaticCamera = true;
    try {
      await map.animateCamera(update);
    } catch (_) {
    } finally {
      Future<void>.delayed(const Duration(milliseconds: 400), () {
        _programmaticCamera = false;
      });
    }
  }

  Future<void> _fitBounds(List<FleetVehicleLocation> locations) async {
    final map = _map;
    if (map == null || _initialFitDone || _userMovedCamera) return;
    final pts = locations
        .where((v) => v.hasMapCoords)
        .map((v) => LatLng(v.latitude!, v.longitude!))
        .toList();
    if (pts.isEmpty) return;
    if (pts.length == 1) {
      await _animateCamera(CameraUpdate.newLatLngZoom(pts.first, 14));
    } else {
      var minLat = pts.first.latitude;
      var maxLat = pts.first.latitude;
      var minLng = pts.first.longitude;
      var maxLng = pts.first.longitude;
      for (final p in pts) {
        minLat = minLat < p.latitude ? minLat : p.latitude;
        maxLat = maxLat > p.latitude ? maxLat : p.latitude;
        minLng = minLng < p.longitude ? minLng : p.longitude;
        maxLng = maxLng > p.longitude ? maxLng : p.longitude;
      }
      await _animateCamera(
        CameraUpdate.newLatLngBounds(
          LatLngBounds(
            southwest: LatLng(minLat, minLng),
            northeast: LatLng(maxLat, maxLng),
          ),
          56,
        ),
      );
    }
    _initialFitDone = true;
  }

  Future<void> _centerOn(LatLng target, {double? zoom}) async {
    if (zoom != null) {
      await _animateCamera(CameraUpdate.newLatLngZoom(target, zoom));
    } else {
      await _animateCamera(CameraUpdate.newLatLng(target));
    }
  }

  void _maybeFollowSelected(List<FleetVehicleLocation> visible) {
    if (!_follow || _selectedId == null) return;
    final selected =
        visible.where((v) => v.vehicleId == _selectedId).firstOrNull;
    if (selected?.hasMapCoords != true) return;
    final pos = LatLng(selected!.latitude!, selected.longitude!);
    final last = _lastFollowPos;
    if (last != null &&
        (last.latitude - pos.latitude).abs() < 0.00001 &&
        (last.longitude - pos.longitude).abs() < 0.00001) {
      return;
    }
    _lastFollowPos = pos;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || !_follow) return;
      unawaited(_centerOn(pos));
    });
  }

  Future<void> _openExternalNav(FleetVehicleLocation v) async {
    if (!v.hasMapCoords) return;
    final uri = Uri.parse(
      'https://www.google.com/maps/search/?api=1&query=${v.latitude},${v.longitude}',
    );
    if (await canLaunchUrl(uri)) {
      await launchUrl(uri, mode: LaunchMode.externalApplication);
    }
  }

  Future<void> _searchVehicle(List<FleetVehicleLocation> visible) async {
    final picked = await showDialog<int>(
      context: context,
      builder: (ctx) => SimpleDialog(
        title: Text(context.l10n.findVehicle),
        children: visible
            .map(
              (v) => SimpleDialogOption(
                onPressed: () => Navigator.pop(ctx, v.vehicleId),
                child: Text('${v.vehicleName} · ${v.registrationNumber}'),
              ),
            )
            .toList(),
      ),
    );
    if (picked != null) _selectVehicle(picked);
  }

  Future<void> _manualRefresh({bool refit = false}) async {
    if (refit) {
      _initialFitDone = false;
      _userMovedCamera = false;
    }
    await ref.read(fleetHubProvider.notifier).refresh();
    if (refit && mounted) {
      final hub = ref.read(fleetHubProvider).valueOrNull;
      if (hub != null) unawaited(_fitBounds(_pinLocations(hub)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(fleetHubProvider);
    final session = ref.watch(fleetSessionProvider);
    final canCommands = session?.canUseGpsCommands ?? false;

    ref.listen<AsyncValue<FleetHubState>>(fleetHubProvider, (prev, next) {
      final hub = next.valueOrNull;
      if (hub == null) return;
      final pins = _pinLocations(hub);
      _maybeFollowSelected(pins);
      if (_selectedId != null) {
        final sel = pins.where((v) => v.vehicleId == _selectedId).firstOrNull;
        if (sel?.hasMapCoords == true) {
          _schedulePulseSync(LatLng(sel!.latitude!, sel.longitude!));
        }
      }
    });

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Row(
          children: [
            // At a large font the title gives way first: the chip says how
            // fresh the positions are.
            Flexible(
              flex: 2,
              child: SgFitText(
                minScale: 0.6,
                child: Text(context.l10n.liveMap2, maxLines: 1),
              ),
            ),
            const SizedBox(width: 8),
            Flexible(
              flex: 3,
              child: Tooltip(
                message: () {
                  final hub = async.valueOrNull;
                  final status =
                      hub?.realtimeStatus ?? context.l10n.disconnected;
                  final sync = _lastSyncAt;
                  final age = sync == null
                      ? context.l10n.noSyncYet
                      : context.l10n
                          .sAgo(DateTime.now().difference(sync).inSeconds);
                  return context.l10n.realtimeLastUpdate(status, age);
                }(),
                child: Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
                  decoration: BoxDecoration(
                    color: _connectionColor().withValues(alpha: 0.12),
                    borderRadius: BorderRadius.circular(999),
                    border: Border.all(
                      color: _connectionColor().withValues(alpha: 0.4),
                    ),
                  ),
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Icon(Icons.circle, size: 8, color: _connectionColor()),
                      const SizedBox(width: 5),
                      Flexible(
                        child: SgFitText(
                          minScale: 0.6,
                          child: Text(
                            () {
                              final label =
                                  switch (async.valueOrNull?.realtimeStatus) {
                                'connected' => 'Live',
                                'reconnecting' => 'Reconnecting',
                                _ => 'Offline',
                              };
                              // Age of the freshest fix, so "Live" never hides
                              // that trackers report every few minutes when parked.
                              final sync = _lastSyncAt;
                              return sync == null
                                  ? label
                                  : '$label · ${formatRelativeAge(sync)}';
                            }(),
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontSize: 11,
                              fontWeight: FontWeight.w700,
                              color: _connectionColor(),
                            ),
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
            if (async.valueOrNull?.isRefreshing == true) ...[
              const SizedBox(width: 10),
              const SizedBox(
                width: 14,
                height: 14,
                child: CircularProgressIndicator(strokeWidth: 2),
              ),
            ],
          ],
        ),
        actions: [
          IconButton(
            tooltip:
                _follow ? context.l10n.stopFollow : context.l10n.followVehicle,
            // Crosshair = camera follows the selected vehicle; struck = off.
            icon: Icon(
              _follow ? Icons.gps_fixed_rounded : Icons.gps_not_fixed_rounded,
              color: _follow ? AppColors.primary : null,
            ),
            onPressed: _selectedId == null
                ? null
                : () {
                    setState(() {
                      _follow = !_follow;
                      if (_follow) _userMovedCamera = false;
                    });
                    if (_follow) {
                      final hub = async.valueOrNull;
                      final v = hub == null
                          ? null
                          : _pinLocations(hub)
                              .where((e) => e.vehicleId == _selectedId)
                              .firstOrNull;
                      if (v?.hasMapCoords == true) {
                        unawaited(
                          _centerOn(
                            LatLng(v!.latitude!, v.longitude!),
                            zoom: 15,
                          ),
                        );
                      }
                    }
                  },
          ),
          IconButton(
            tooltip: context.l10n.refreshFit,
            icon: const Icon(Icons.refresh_rounded),
            onPressed: () => unawaited(_manualRefresh(refit: true)),
          ),
        ],
      ),
      body: async.when(
        loading: () => async.hasValue
            ? _buildMapBody(
                async.requireValue,
                canCommands: canCommands,
              )
            : const Center(child: SgBrandLoader()),
        error: (e, _) => SgErrorView(
          message: ErrorHandler.message(e),
          onRetry: () => unawaited(_manualRefresh(refit: true)),
        ),
        data: (hub) => _buildMapBody(hub, canCommands: canCommands),
      ),
    );
  }

  void _scheduleKpiPanelMeasure() {
    if (_kpiMeasureScheduled) return;
    _kpiMeasureScheduled = true;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      _kpiMeasureScheduled = false;
      if (!mounted) return;
      final box = _kpiPanelKey.currentContext?.findRenderObject() as RenderBox?;
      if (box == null || !box.hasSize) return;
      final bottom = _kpiPanelTop + box.size.height;
      if ((bottom - _kpiPanelBottom).abs() < 1) return;
      final firstMeasure = _kpiPanelBottom == 0;
      setState(() => _kpiPanelBottom = bottom);
      // The first fit may have run before the padding existed — redo it once.
      if (firstMeasure && !_userMovedCamera) {
        _initialFitDone = false;
        final hub = ref.read(fleetHubProvider).valueOrNull;
        if (hub != null) unawaited(_fitBounds(_pinLocations(hub)));
      }
    });
  }

  Widget _buildMapBody(
    FleetHubState hub, {
    required bool canCommands,
  }) {
    _scheduleKpiPanelMeasure();
    final cardOpen = _selectedId != null;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _syncAiFab(cardOpen);
    });
    final visible = _pinLocations(hub);
    final markers = _iconsReady ? _markers(visible) : <Marker>{};
    final selected = _selectedId == null
        ? null
        : visible.where((v) => v.vehicleId == _selectedId).firstOrNull ??
            hub.locations.where((v) => v.vehicleId == _selectedId).firstOrNull;

    // Full-bleed map with overlay KPI + controls (ERP-style large flexible layout).
    return Stack(
      key: _mapStackKey,
      children: [
        Positioned.fill(
          child: GoogleMap(
            initialCameraPosition: _initialCamera(visible),
            markers: markers,
            padding: EdgeInsets.only(top: _kpiPanelBottom),
            circles: _geofenceCircleCache,
            polygons: _geofencePolygonCache,
            mapType: _mapType,
            myLocationButtonEnabled: false,
            zoomControlsEnabled: false,
            mapToolbarEnabled: false,
            compassEnabled: true,
            onMapCreated: (c) {
              _map = c;
              unawaited(_fitBounds(visible));
              if (selected?.hasMapCoords == true) {
                _schedulePulseSync(
                  LatLng(selected!.latitude!, selected.longitude!),
                );
              }
            },
            onCameraMove: (_) {
              if (selected?.hasMapCoords == true) {
                _schedulePulseSync(
                  LatLng(selected!.latitude!, selected.longitude!),
                );
              }
            },
            onCameraMoveStarted: () {
              if (!_programmaticCamera) {
                _userMovedCamera = true;
                if (_follow) {
                  setState(() => _follow = false);
                }
              }
            },
            onTap: (_) {
              _pulseScreenPos.value = null;
              setState(() {
                _selectedId = null;
                _follow = false;
                _lastFollowPos = null;
              });
            },
          ),
        ),
        if (selected != null && selected.hasMapCoords)
          ValueListenableBuilder<Offset?>(
            valueListenable: _pulseScreenPos,
            builder: (_, pos, __) => PulseVehicleOverlay(
              screenPosition: pos,
              status: selected.status,
              headingDegrees: selected.heading ?? 0,
              visible: true,
              // Rings only — Google marker keeps the ERP glyph (matches ERP pulse HTML).
              showDisc: false,
              discRadius: 16,
            ),
          ),
        if (visible.isEmpty)
          Positioned.fill(
            child: IgnorePointer(
              ignoring: hub.loadError == null,
              child: Center(
                child: Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 24),
                  child: Card(
                    child: Padding(
                      padding: const EdgeInsets.all(16),
                      child: hub.loadError == null
                          ? Text(context.l10n.noVehiclesWithGpsPositions0)
                          : Column(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                Icon(
                                  switch (ErrorHandler.classifyMessage(
                                      hub.loadError)) {
                                    ApiErrorKind.unauthorized =>
                                      Icons.lock_clock_outlined,
                                    ApiErrorKind.forbidden =>
                                      Icons.lock_outline_rounded,
                                    _ => Icons.cloud_off_outlined,
                                  },
                                  color: AppColors.error,
                                  size: 28,
                                ),
                                const SizedBox(height: 8),
                                Text(
                                  hub.loadError!,
                                  textAlign: TextAlign.center,
                                  style: TextStyle(
                                    color: context.sg.textSecondary,
                                    fontSize: 13,
                                  ),
                                ),
                                const SizedBox(height: 8),
                                TextButton.icon(
                                  onPressed: () =>
                                      unawaited(_manualRefresh(refit: true)),
                                  icon: const Icon(Icons.refresh_rounded,
                                      size: 18),
                                  label: Text(context.l10n.retry),
                                ),
                              ],
                            ),
                    ),
                  ),
                ),
              ),
            ),
          ),
        Positioned(
          top: _kpiPanelTop,
          left: 0,
          right: 0,
          child: Material(
            key: _kpiPanelKey,
            // Theme-aware glass strip (audit: no hardcoded white on Android/iOS).
            color: context.sg.card.withValues(alpha: 0.94),
            elevation: 1,
            child: Padding(
              padding: const EdgeInsets.only(top: 8, bottom: 10),
              child: FleetKpiStrip(
                kpis: hub.kpis,
                selected: hub.statusFilter,
                onSelect: (s) {
                  _initialFitDone = false;
                  _userMovedCamera = false;
                  ref.read(fleetHubProvider.notifier).setStatusFilter(s);
                  WidgetsBinding.instance.addPostFrameCallback((_) {
                    if (!mounted) return;
                    final next = ref.read(fleetHubProvider).valueOrNull;
                    if (next != null) {
                      unawaited(_fitBounds(_pinLocations(next)));
                    }
                  });
                },
              ),
            ),
          ),
        ),
        // Zoom cluster stays top-right so the bottom vehicle card never covers it.
        Positioned(
          right: 12,
          // Below the KPI panel — at a fixed 78 the buttons covered the chips.
          top: (_kpiPanelBottom > 0 ? _kpiPanelBottom : 78) + 12,
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              _MapFab(
                icon: Icons.add,
                tooltip: context.l10n.zoomIn,
                onPressed: () => unawaited(_zoomBy(1)),
              ),
              const SizedBox(height: 8),
              _MapFab(
                icon: Icons.remove,
                tooltip: context.l10n.zoomOut,
                onPressed: () => unawaited(_zoomBy(-1)),
              ),
              const SizedBox(height: 8),
              _MapFab(
                icon: Icons.layers_outlined,
                tooltip: context.l10n.mapType,
                onPressed: () => setState(() {
                  _mapType = _mapType == MapType.normal
                      ? MapType.hybrid
                      : MapType.normal;
                }),
              ),
              const SizedBox(height: 8),
              _MapFab(
                icon: Icons.search_rounded,
                tooltip: context.l10n.searchVehicle,
                onPressed: () => _searchVehicle(visible),
              ),
            ],
          ),
        ),
        if (selected != null)
          Positioned(
            left: 12,
            right: 12,
            bottom: 12,
            child: TweenAnimationBuilder<double>(
              key: ValueKey(selected.vehicleId),
              tween: Tween(begin: 0, end: 1),
              duration: const Duration(milliseconds: 220),
              curve: Curves.easeOutCubic,
              builder: (context, t, child) {
                return Opacity(
                  opacity: t.clamp(0.0, 1.0),
                  child: Transform.translate(
                    offset: Offset(0, (1 - t) * 18),
                    child: child,
                  ),
                );
              },
              child: VehicleLiveMapSheet(
                vehicle: selected,
                follow: _follow,
                canCommands: canCommands,
                onFollowToggle: () => setState(() {
                  _follow = !_follow;
                  if (_follow) _userMovedCamera = false;
                }),
                onCenter: () {
                  if (selected.hasMapCoords) {
                    unawaited(
                      _centerOn(
                        LatLng(selected.latitude!, selected.longitude!),
                        zoom: 15,
                      ),
                    );
                  }
                },
                onNavigate: () => _openExternalNav(selected),
                onCommands: canCommands
                    ? () => showVehicleCommandsSheet(
                          context,
                          selected.vehicleId,
                        )
                    : null,
                onClose: () {
                  _pulseScreenPos.value = null;
                  setState(() {
                    _selectedId = null;
                    _follow = false;
                    _lastFollowPos = null;
                  });
                },
              ),
            ),
          ),
      ],
    );
  }
}

class _MapFab extends StatelessWidget {
  const _MapFab({
    required this.icon,
    required this.tooltip,
    required this.onPressed,
  });

  final IconData icon;
  final String tooltip;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    return Material(
      color: context.sg.card,
      elevation: 4,
      shadowColor: Colors.black54,
      shape: const CircleBorder(),
      child: InkWell(
        customBorder: const CircleBorder(),
        onTap: onPressed,
        child: Tooltip(
          message: tooltip,
          child: SizedBox(
            width: 44,
            height: 44,
            child: Icon(icon, size: 22, color: context.sg.textPrimary),
          ),
        ),
      ),
    );
  }
}
