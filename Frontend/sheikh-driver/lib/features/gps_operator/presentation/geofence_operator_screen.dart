import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/platform_company_filter.dart';
import '../../fleet/presentation/widgets/geofence_distance.dart';
import '../data/geofence_api.dart';
import '../domain/geofence_models.dart';
import 'geofence_detail_sheet.dart';
import 'geofence_editor_screen.dart';
import '../../../core/l10n/l10n.dart';

enum _ZoneView { list, map }

class GeofenceOperatorScreen extends ConsumerStatefulWidget {
  const GeofenceOperatorScreen({super.key});

  @override
  ConsumerState<GeofenceOperatorScreen> createState() =>
      _GeofenceOperatorScreenState();
}

class _GeofenceOperatorScreenState
    extends ConsumerState<GeofenceOperatorScreen> {
  List<GpsGeofenceItem> _rows = const [];
  List<GeofenceVehicleState> _states = const [];
  bool _loading = true;
  String? _error;
  String? _disabledMessage;
  int? _vehicleId;
  String? _areaType;
  bool? _isActive;
  _ZoneView _view = _ZoneView.list;
  final _search = TextEditingController();
  GoogleMapController? _map;

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  @override
  void dispose() {
    _search.dispose();
    // The GoogleMap widget disposes its own controller; just drop ours.
    _map = null;
    super.dispose();
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    final api = ref.read(geofenceApiProvider);
    try {
      final rows = await api.list(
        search: _search.text,
        areaType: _areaType,
        isActive: _isActive,
        vehicleId: _vehicleId,
      );
      List<GeofenceVehicleState> states = const [];
      try {
        states = await api.states(vehicleId: _vehicleId);
      } catch (_) {
        // Status falls back to client-side geometry when state is unavailable.
      }
      if (!mounted) return;
      setState(() {
        _rows = rows;
        _states = states;
        _disabledMessage = null;
      });
      _fitMap();
    } on GeofencingDisabledException catch (e) {
      if (mounted) setState(() => _disabledMessage = e.message);
    } catch (e) {
      if (mounted) setState(() => _error = ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  bool get _canManage {
    final s = ref.read(fleetSessionProvider);
    if (s == null) return false;
    return s.hasPermission(FleetPermissions.gpsGeofenceManage) ||
        s.hasPermission(FleetPermissions.gpsDeviceManage);
  }

  /// Super Admin with "All companies" selected: no tenant header is sent, so
  /// a new zone would land in the wrong company. Pick one first.
  bool get _allCompaniesMode {
    final s = ref.watch(fleetSessionProvider);
    return s?.canCrossTenantVehicles == true &&
        ref.watch(platformCompanyFilterProvider) == null;
  }

  /// Server state first (all shapes, debounced); client geometry as fallback.
  _ZoneStatus? _statusFor(GpsGeofenceItem g, FleetVehicleLocation? v) {
    if (_vehicleId == null) return null;
    final server = _states
        .where((s) => s.geofenceId == g.id && s.vehicleId == _vehicleId)
        .firstOrNull;
    if (server != null) {
      return _ZoneStatus(server.isInside, server.lastPositionUtc);
    }
    if (v == null || !v.hasMapCoords) return null;
    final inside = isInsideGeofence(v.latitude!, v.longitude!, g);
    return inside == null ? null : _ZoneStatus(inside, v.lastUpdated);
  }

  Future<void> _openEditor([GpsGeofenceItem? existing]) async {
    final saved = await Navigator.of(context).push<bool>(
      MaterialPageRoute(builder: (_) => GeofenceEditorScreen(existing: existing)),
    );
    if (saved == true) unawaited(_load());
  }

  void _openDetails(GpsGeofenceItem g) {
    unawaited(showGeofenceDetailSheet(
      context,
      zone: g,
      canManage: _canManage,
      onEdit: () => _openEditor(g),
    ));
  }

  void _fitMap() {
    final map = _map;
    if (map == null || _rows.isEmpty) return;
    double? minLat, maxLat, minLng, maxLng;
    void add(double lat, double lng) {
      minLat = minLat == null || lat < minLat! ? lat : minLat;
      maxLat = maxLat == null || lat > maxLat! ? lat : maxLat;
      minLng = minLng == null || lng < minLng! ? lng : minLng;
      maxLng = maxLng == null || lng > maxLng! ? lng : maxLng;
    }

    for (final g in _rows) {
      if (g.isCircle) {
        final pad = g.radiusMeters / 111000;
        add(g.centerLat - pad, g.centerLng - pad);
        add(g.centerLat + pad, g.centerLng + pad);
      } else {
        for (final p in geofenceShapePoints(g.geoJson)) {
          add(p.lat, p.lng);
        }
      }
    }
    if (minLat == null) return;
    // A controller from a map that has since been switched away from throws;
    // the error is harmless, the camera simply is not moved.
    unawaited(map
        .animateCamera(
          CameraUpdate.newLatLngBounds(
            LatLngBounds(
              southwest: LatLng(minLat!, minLng!),
              northeast: LatLng(maxLat! + 1e-5, maxLng! + 1e-5),
            ),
            48,
          ),
        )
        .catchError((Object _) {}));
  }

  @override
  Widget build(BuildContext context) {
    final hub = ref.watch(fleetHubProvider).valueOrNull;
    final vehicles = hub?.locations ?? const <FleetVehicleLocation>[];
    final selected = _vehicleId == null
        ? null
        : vehicles.where((v) => v.vehicleId == _vehicleId).firstOrNull;

    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.geofences),
        actions: [
          if (_disabledMessage == null)
            IconButton(
              tooltip: _view == _ZoneView.list ? context.l10n.mapView : context.l10n.listView,
              onPressed: () => setState(() {
                // Leaving the map disposes its controller; never reuse it.
                if (_view == _ZoneView.map) _map = null;
                _view =
                    _view == _ZoneView.list ? _ZoneView.map : _ZoneView.list;
              }),
              icon: Icon(
                _view == _ZoneView.list
                    ? Icons.map_outlined
                    : Icons.view_list_rounded,
              ),
            ),
          IconButton(
            tooltip: context.l10n.refresh,
            onPressed: _load,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      floatingActionButton: _disabledMessage == null && _canManage
          ? (_allCompaniesMode
              ? FloatingActionButton.extended(
                  onPressed: null,
                  backgroundColor: context.sg.divider,
                  foregroundColor: context.sg.textMuted,
                  icon: const Icon(Icons.apartment_rounded),
                  label: Text(context.l10n.geofencePickCompanyFirst),
                )
              : FloatingActionButton.extended(
                  onPressed: () => _openEditor(),
                  icon: const Icon(Icons.add_location_alt_outlined),
                  label: Text(context.l10n.newZone),
                ))
          : null,
      body: _disabledMessage != null
          ? SgEmptyState(
              icon: Icons.lock_outline_rounded,
              title: context.l10n.geofencingAddOnNotEnabled,
              subtitle: _disabledMessage,
              actionLabel: context.l10n.checkAgain,
              onAction: _load,
            )
          : Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                _filters(vehicles),
                if (selected != null && selected.hasMapCoords)
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
                    child: SgCard(
                      child: Text(
                        _vehicleSummary(selected),
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          fontSize: 13,
                          color: context.sg.textSecondary,
                        ),
                      ),
                    ),
                  ),
                Expanded(child: _body(selected)),
              ],
            ),
    );
  }

  Widget _filters(List<FleetVehicleLocation> vehicles) {
    Widget chip<T>(String label, T value, T current, ValueChanged<T> set) {
      return Padding(
        padding: const EdgeInsetsDirectional.only(end: 8),
        child: ChoiceChip(
          label: Text(label),
          selected: value == current,
          onSelected: (_) {
            set(value);
            unawaited(_load());
          },
        ),
      );
    }

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              Expanded(
                child: TextField(
                  controller: _search,
                  textInputAction: TextInputAction.search,
                  onSubmitted: (_) => _load(),
                  decoration: InputDecoration(
                    isDense: true,
                    hintText: context.l10n.searchZones,
                    prefixIcon: const Icon(Icons.search_rounded),
                    border: const OutlineInputBorder(),
                    suffixIcon: _search.text.isEmpty
                        ? null
                        : IconButton(
                            icon: const Icon(Icons.close_rounded),
                            onPressed: () {
                              _search.clear();
                              unawaited(_load());
                            },
                          ),
                  ),
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: DropdownButtonFormField<int?>(
                  initialValue: _vehicleId,
                  isExpanded: true,
                  decoration: InputDecoration(
                    isDense: true,
                    labelText: context.l10n.vehicleIdLabel,
                    border: const OutlineInputBorder(),
                  ),
                  items: [
                    DropdownMenuItem(value: null, child: Text(context.l10n.all)),
                    ...vehicles.map(
                      (v) => DropdownMenuItem(
                        value: v.vehicleId,
                        child: Text(
                          '${v.vehicleName} · ${v.registrationNumber}',
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                    ),
                  ],
                  onChanged: (v) {
                    setState(() => _vehicleId = v);
                    unawaited(_load());
                  },
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: [
                chip<String?>(context.l10n.allShapes, null, _areaType, (v) => _areaType = v),
                chip<String?>(context.l10n.circle, 'circle', _areaType, (v) => _areaType = v),
                chip<String?>(context.l10n.polygon, 'polygon', _areaType, (v) => _areaType = v),
                chip<String?>(context.l10n.rectangle, 'rectangle', _areaType, (v) => _areaType = v),
                const SizedBox(width: 8),
                chip<bool?>(context.l10n.anyStatus, null, _isActive, (v) => _isActive = v),
                chip<bool?>(context.l10n.active, true, _isActive, (v) => _isActive = v),
                chip<bool?>(context.l10n.inactive, false, _isActive, (v) => _isActive = v),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _body(FleetVehicleLocation? selected) {
    if (_loading && _rows.isEmpty) return const Center(child: SgBrandLoader());
    if (_error != null) return SgErrorView(message: _error!, onRetry: _load);
    if (_view == _ZoneView.map) return _mapView(selected);
    if (_rows.isEmpty) {
      return SgEmptyState(
        icon: Icons.fence_outlined,
        title: context.l10n.noGeofencesMatch,
        subtitle: _canManage
            ? context.l10n.adjustFiltersOrTapNewZone
            : context.l10n.adjustFiltersOrAskAdminTo,
      );
    }
    return RefreshIndicator(
      onRefresh: _load,
      child: ListView.builder(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: EdgeInsets.fromLTRB(
          16,
          12,
          16,
          88 + MediaQuery.paddingOf(context).bottom,
        ),
        itemCount: _rows.length,
        itemBuilder: (_, i) => _zoneTile(_rows[i], selected),
      ),
    );
  }

  Widget _zoneTile(GpsGeofenceItem g, FleetVehicleLocation? selected) {
    final p = context.sg;
    final status = _statusFor(g, selected);
    final insideCount =
        _states.where((s) => s.geofenceId == g.id && s.isInside).length;
    final l10n = context.l10n;
    final shape = geofenceShapeLabel(g, l10n);
    final subtitle = [
      shape,
      if ((g.category ?? '').isNotEmpty) g.category!,
      if (_vehicleId == null) l10n.geofenceInsideCount(insideCount),
      if (status != null)
        l10n.geofencePositionAge(
          formatFreshness(status.positionUtc, l10n: l10n),
        ),
    ].join(' · ');

    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: ListTile(
        onTap: () => _openDetails(g),
        leading: Icon(
          g.isCircle
              ? Icons.radio_button_unchecked
              : (g.isCorridor ? Icons.route_outlined : Icons.pentagon_outlined),
          color: g.isActive ? AppColors.primary : p.textMuted,
        ),
        title: Text(
          g.name,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
          style: TextStyle(color: g.isActive ? p.textPrimary : p.textMuted),
        ),
        subtitle: Text(
          subtitle,
          maxLines: 2,
          overflow: TextOverflow.ellipsis,
          style: TextStyle(color: p.textSecondary),
        ),
        trailing: !g.isActive
            ? StatusBadge(context.l10n.inactive, color: p.textMuted)
            : status == null
                ? Icon(Icons.chevron_right_rounded, color: p.textMuted)
                : StatusBadge(
                    status.label,
                    color: status.stale
                        ? AppColors.warning
                        : (status.inside ? AppColors.success : p.textMuted),
                  ),
      ),
    );
  }

  Widget _mapView(FleetVehicleLocation? selected) {
    final circles = <Circle>{};
    final polygons = <Polygon>{};
    final polylines = <Polyline>{};
    for (final g in _rows) {
      final color = g.isActive ? AppColors.primary : context.sg.textMuted;
      if (g.isCorridor) {
        polylines.addAll(geofenceCorridorPolylines(
          id: 'gfl${g.id}',
          line: [
            for (final p in parseGeofenceLine(g.geoJson)) LatLng(p.lat, p.lng),
          ],
          color: color,
          onTap: () => _openDetails(g),
        ));
      } else if (g.isCircle) {
        if (g.radiusMeters <= 0) continue;
        circles.add(
          Circle(
            circleId: CircleId('gf${g.id}'),
            center: LatLng(g.centerLat, g.centerLng),
            radius: g.radiusMeters,
            fillColor: color.withValues(alpha: 0.14),
            strokeColor: color.withValues(alpha: 0.7),
            strokeWidth: 2,
            consumeTapEvents: true,
            onTap: () => _openDetails(g),
          ),
        );
      } else {
        final ring = parseGeofenceRing(g.geoJson);
        if (ring.length < 3) continue;
        polygons.add(
          Polygon(
            polygonId: PolygonId('gfp${g.id}'),
            points: [for (final p in ring) LatLng(p.lat, p.lng)],
            fillColor: color.withValues(alpha: 0.14),
            strokeColor: color.withValues(alpha: 0.7),
            strokeWidth: 2,
            consumeTapEvents: true,
            onTap: () => _openDetails(g),
          ),
        );
      }
    }

    final vehicles =
        ref.read(fleetHubProvider).valueOrNull?.locations ?? const [];
    final markers = <Marker>{
      for (final v in vehicles.where((v) => v.hasMapCoords))
        Marker(
          markerId: MarkerId('v${v.vehicleId}'),
          position: LatLng(v.latitude!, v.longitude!),
          icon: BitmapDescriptor.defaultMarkerWithHue(
            v.vehicleId == selected?.vehicleId
                ? BitmapDescriptor.hueAzure
                : BitmapDescriptor.hueRed,
          ),
          zIndexInt: v.vehicleId == selected?.vehicleId ? 2 : 1,
          infoWindow: InfoWindow(
            title: v.registrationNumber,
            snippet: context.l10n.geofenceUpdatedAge(
              formatFreshness(v.lastUpdated, l10n: context.l10n),
            ),
          ),
        ),
    };

    final first = _rows.firstOrNull;
    return Stack(
      children: [
        GoogleMap(
          initialCameraPosition: CameraPosition(
            target: first != null
                ? LatLng(first.centerLat, first.centerLng)
                : const LatLng(31.5204, 74.3587),
            zoom: 11,
          ),
          circles: circles,
          polygons: polygons,
          polylines: polylines,
          markers: markers,
          myLocationButtonEnabled: false,
          mapToolbarEnabled: false,
          onMapCreated: (c) {
            _map = c;
            _fitMap();
          },
        ),
        if (_loading)
          const Positioned(
            top: 12,
            left: 0,
            right: 0,
            child: Center(child: SgBrandLoader()),
          ),
        if (_rows.isEmpty && !_loading)
          Positioned(
            left: 16,
            right: 16,
            top: 12,
            child: SgCard(
              child: Text(
                context.l10n.noGeofencesMatchCurrentFilters,
                style: TextStyle(color: context.sg.textSecondary),
              ),
            ),
          ),
      ],
    );
  }

  String _vehicleSummary(FleetVehicleLocation v) {
    final inside = _rows
        .where((g) => g.isActive && _statusFor(g, v)?.inside == true)
        .map((g) => g.name)
        .toList();
    final l10n = context.l10n;
    final fresh = l10n.geofencePositionFull(
      formatFreshness(v.lastUpdated, l10n: l10n),
    );
    if (inside.isNotEmpty) {
      return l10n.geofenceInsideZones(inside.join(', '), fresh);
    }
    final nearest = nearestCircleGeofence(
      lat: v.latitude!,
      lng: v.longitude!,
      fences: _rows.where((g) => g.isActive).toList(),
    );
    if (nearest == null) return context.l10n.notInsideAnyZone(fresh);
    return context.l10n.notInsideAnyZoneNearestCircle(nearest.name, nearest.distanceMeters.toStringAsFixed(0), fresh);
  }
}

class _ZoneStatus {
  const _ZoneStatus(this.inside, this.positionUtc);
  final bool inside;
  final DateTime? positionUtc;

  bool get stale =>
      positionUtc == null ||
      DateTime.now().toUtc().difference(positionUtc!.toUtc()) >
          geofenceStaleAfter;

  String get label => stale
      ? (inside ? L10n.current.geofenceInsideStale : L10n.current.outsideStale)
      : (inside ? L10n.current.inside : L10n.current.outside);
}
