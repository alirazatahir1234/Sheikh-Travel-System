import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/widgets/geofence_distance.dart';
import '../data/geofence_api.dart';
import '../domain/geofence_models.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/ui_text.dart';

enum _Shape { circle, polygon, rectangle }

/// Create / edit a zone on the map, with vehicle assignment and Entry/Exit
/// alerts saved in the same request so a new zone alerts immediately.
class GeofenceEditorScreen extends ConsumerStatefulWidget {
  const GeofenceEditorScreen({super.key, this.existing});

  final GpsGeofenceItem? existing;

  @override
  ConsumerState<GeofenceEditorScreen> createState() =>
      _GeofenceEditorScreenState();
}

class _GeofenceEditorScreenState extends ConsumerState<GeofenceEditorScreen> {
  static const _categories = [
    'General',
    'Parking',
    'Depot',
    'Customer site',
    'Restricted',
  ];

  final _form = GlobalKey<FormState>();
  late final TextEditingController _name;
  late final TextEditingController _description;
  late String _category;
  late bool _isActive;
  late bool _alertOnEnter;
  late bool _alertOnExit;
  late _Shape _shape;
  LatLng? _center;
  double _radius = 300;
  List<LatLng> _vertices = [];
  LatLng? _rectStart;
  Set<int> _vehicleIds = {};
  GeofenceAssignmentsLoad _assignmentsLoad = GeofenceAssignmentsLoad.notStarted;
  bool _saving = false;
  GoogleMapController? _map;

  /// Corridor centre line (read-only: corridors are edited on the web).
  List<LatLng> _corridorLine = const [];

  bool get _isEdit => widget.existing != null;
  bool get _loadingAssignments =>
      _assignmentsLoad == GeofenceAssignmentsLoad.loading;

  /// Corridors open read-only so the shape is never silently turned into a
  /// polygon (and its width lost) by a save from the app.
  bool get _readOnly => widget.existing?.isCorridor == true;

  bool get _saveBlocked =>
      _readOnly ||
      geofenceSaveBlockedByAssignments(isEdit: _isEdit, load: _assignmentsLoad);

  @override
  void initState() {
    super.initState();
    final g = widget.existing;
    _name = TextEditingController(text: g?.name ?? '');
    _description = TextEditingController(text: g?.description ?? '');
    _category = (g?.category ?? '').trim().isEmpty ? 'General' : g!.category!;
    _isActive = g?.isActive ?? true;
    _alertOnEnter = g == null || g.alertOnEnter;
    _alertOnExit = g == null || g.alertOnExit;
    if (g != null && g.isCorridor) {
      _shape = _Shape.polygon;
      _corridorLine = [
        for (final p in parseGeofenceLine(g.geoJson)) LatLng(p.lat, p.lng),
      ];
    } else if (g == null || g.isCircle) {
      _shape = _Shape.circle;
      if (g != null) {
        _center = LatLng(g.centerLat, g.centerLng);
        if (g.radiusMeters > 0) _radius = g.radiusMeters;
      }
    } else {
      final ring = parseGeofenceRing(g.geoJson);
      _vertices = [for (final p in ring) LatLng(p.lat, p.lng)];
      _shape = g.areaType.toLowerCase().contains('rect') && ring.length == 4
          ? _Shape.rectangle
          : _Shape.polygon;
    }
    if (g != null && !_readOnly) unawaited(_loadAssignments(g.id));
  }

  Future<void> _loadAssignments(int id) async {
    setState(() => _assignmentsLoad = GeofenceAssignmentsLoad.loading);
    try {
      final rows = await ref.read(geofenceApiProvider).assignments(id);
      if (!mounted) return;
      setState(() {
        _vehicleIds = {
          for (final a in rows)
            if (a.vehicleId != null) a.vehicleId!,
        };
        _assignmentsLoad = GeofenceAssignmentsLoad.loaded;
      });
    } catch (_) {
      // Saving then sends vehicleIds: null — the web's assignments are kept.
      if (mounted) {
        setState(() => _assignmentsLoad = GeofenceAssignmentsLoad.failed);
      }
    }
  }

  @override
  void dispose() {
    _map = null;
    _name.dispose();
    _description.dispose();
    super.dispose();
  }

  /// Fit the camera to the zone being edited (circle bbox from its radius,
  /// polygon / corridor bbox from its points).
  void _fitToZone() {
    final g = widget.existing;
    if (g == null) return;
    final pts = <LatLng>[];
    var padMeters = 0.0;
    if (_corridorLine.isNotEmpty) {
      pts.addAll(_corridorLine);
      padMeters = (g.corridorWidthMeters ?? 0) / 2;
    } else if (_shape == _Shape.circle && _center != null) {
      pts.add(_center!);
      padMeters = _radius;
    } else {
      pts.addAll(_vertices);
    }
    if (pts.isEmpty) return;
    var minLat = pts.first.latitude, maxLat = minLat;
    var minLng = pts.first.longitude, maxLng = minLng;
    for (final p in pts) {
      minLat = math.min(minLat, p.latitude);
      maxLat = math.max(maxLat, p.latitude);
      minLng = math.min(minLng, p.longitude);
      maxLng = math.max(maxLng, p.longitude);
    }
    final dLat = padMeters / 111320;
    final cosLat = math.cos((minLat + maxLat) / 2 * math.pi / 180).abs();
    final dLng = padMeters / (111320 * math.max(cosLat, 0.01));
    final bounds = LatLngBounds(
      southwest: LatLng(minLat - dLat, minLng - dLng),
      northeast: LatLng(maxLat + dLat + 1e-5, maxLng + dLng + 1e-5),
    );
    // Wait a frame so the map has its size; newLatLngBounds throws before.
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final map = _map;
      if (map == null || !mounted) return;
      unawaited(map
          .animateCamera(CameraUpdate.newLatLngBounds(bounds, 48))
          .catchError((Object _) {}));
    });
  }

  LatLng get _initialTarget {
    if (_center != null) return _center!;
    if (_vertices.isNotEmpty) return _vertices.first;
    if (_corridorLine.isNotEmpty) return _corridorLine.first;
    final hub = ref.read(fleetHubProvider).valueOrNull;
    final v = hub?.locations.where((l) => l.hasMapCoords).firstOrNull;
    if (v != null) return LatLng(v.latitude!, v.longitude!);
    return const LatLng(31.5204, 74.3587);
  }

  void _setShape(_Shape s) {
    setState(() {
      _shape = s;
      _rectStart = null;
      if (s == _Shape.rectangle && _vertices.length != 4) _vertices = [];
    });
  }

  void _onMapTap(LatLng p) {
    setState(() {
      switch (_shape) {
        case _Shape.circle:
          _center = p;
        case _Shape.polygon:
          _vertices = [..._vertices, p];
        case _Shape.rectangle:
          if (_rectStart == null) {
            _rectStart = p;
            _vertices = [];
          } else {
            final a = _rectStart!;
            _vertices = [
              LatLng(a.latitude, a.longitude),
              LatLng(a.latitude, p.longitude),
              LatLng(p.latitude, p.longitude),
              LatLng(p.latitude, a.longitude),
            ];
            _rectStart = null;
          }
      }
    });
  }

  void _moveVertex(int i, LatLng p) {
    setState(() {
      if (_shape == _Shape.rectangle && _vertices.length == 4) {
        // Keep the rectangle axis-aligned: drag a corner, opposite stays fixed.
        final o = _vertices[(i + 2) % 4];
        _vertices = [
          LatLng(o.latitude, o.longitude),
          LatLng(o.latitude, p.longitude),
          LatLng(p.latitude, p.longitude),
          LatLng(p.latitude, o.longitude),
        ];
      } else {
        _vertices = [..._vertices]..[i] = p;
      }
    });
  }

  List<({double lat, double lng})> get _ring =>
      [for (final v in _vertices) (lat: v.latitude, lng: v.longitude)];

  String get _hint => switch (_shape) {
        _Shape.circle => _center == null
            ? context.l10n.tapMapToPlaceCentre
            : context.l10n.dragPinToMoveSliderSets,
        _Shape.polygon => _vertices.length < 3
            ? context.l10n.tapToAddPoints3Minimum(_vertices.length)
            : context.l10n.shapeClosedPointsDragPointsTo(_vertices.length),
        _Shape.rectangle => _rectStart != null
            ? context.l10n.tapOppositeCorner
            : (_vertices.isEmpty
                ? context.l10n.tapOneCornerThenOppositeCorner
                : context.l10n.dragCornerToResize),
      };

  Future<void> _save() async {
    if (_saveBlocked) return;
    if (!_form.currentState!.validate()) return;
    final geometryError = validateGeofenceGeometry(
      circle: _shape == _Shape.circle,
      radiusMeters: _radius,
      hasCenter: _center != null,
      vertices: _ring,
    );
    if (geometryError != null) {
      _snack(geometryError);
      return;
    }
    final description = _description.text.trim();
    final circle = _shape == _Shape.circle;
    final draft = GeofenceDraft(
      name: _name.text.trim(),
      category: _category,
      areaType: _shape.name,
      centerLat: circle ? _center!.latitude : 0,
      centerLng: circle ? _center!.longitude : 0,
      radiusMeters: circle ? _radius : 0,
      geoJson: circle ? null : geofenceRingToGeoJson(_ring),
      description: description.isEmpty ? null : description,
      color: widget.existing?.color,
      isActive: _isActive,
      alertOnEnter: _alertOnEnter,
      alertOnExit: _alertOnExit,
      vehicleIds: geofenceVehicleIdsForSave(
        isEdit: _isEdit,
        load: _assignmentsLoad,
        selected: _vehicleIds,
      ),
    );

    setState(() => _saving = true);
    try {
      final api = ref.read(geofenceApiProvider);
      if (_isEdit) {
        await api.update(widget.existing!.id, draft);
      } else {
        await api.create(draft);
      }
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      if (mounted) _snack(ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  Future<void> _delete() async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(context.l10n.deleteZone),
        content: Text(
          context.l10n.andItsAssignmentsAndAlertRules(widget.existing!.name),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: Text(context.l10n.cancel),
          ),
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            style: TextButton.styleFrom(foregroundColor: AppColors.error),
            child: Text(context.l10n.delete),
          ),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    setState(() => _saving = true);
    try {
      await ref.read(geofenceApiProvider).delete(widget.existing!.id);
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      if (mounted) _snack(ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  void _snack(String message) => ScaffoldMessenger.of(context)
      .showSnackBar(SnackBar(content: Text(message)));

  Future<void> _pickVehicles(List<FleetVehicleLocation> vehicles) async {
    final picked = await showModalBottomSheet<Set<int>>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      backgroundColor: context.sg.card,
      builder: (_) => _VehiclePicker(vehicles: vehicles, selected: _vehicleIds),
    );
    if (picked != null) setState(() => _vehicleIds = picked);
  }

  /// Other coverage (all vehicles / branches / departments / drivers) that
  /// still monitors the zone when no vehicle is picked.
  List<String> get _otherCoverage {
    final g = widget.existing;
    return g == null
        ? const []
        : geofenceCoverageParts(g, context.l10n, includeVehicles: false);
  }

  bool get _vehiclesWarn => _readOnly
      ? geofenceIsUnassigned(widget.existing!)
      : _assignmentsLoad == GeofenceAssignmentsLoad.failed ||
          (!_loadingAssignments &&
              _vehicleIds.isEmpty &&
              _otherCoverage.isEmpty);

  String _vehiclesSubtitle() {
    final l = context.l10n;
    if (_readOnly) {
      final parts = geofenceCoverageParts(widget.existing!, l);
      return parts.isEmpty ? l.noneSelectedZoneWillNotBe : parts.join(' · ');
    }
    if (_loadingAssignments ||
        (_isEdit && _assignmentsLoad == GeofenceAssignmentsLoad.notStarted)) {
      return l.loading;
    }
    if (_assignmentsLoad == GeofenceAssignmentsLoad.failed) {
      return l.geofenceAssignmentsNotLoaded;
    }
    if (_vehicleIds.isNotEmpty) return l.selected(_vehicleIds.length);
    final other = _otherCoverage;
    return other.isEmpty
        ? l.noneSelectedZoneWillNotBe
        : l.geofenceAlsoWatches(other.join(' · '));
  }

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final categories = {..._categories, _category}.toList();
    final vehicles =
        ref.watch(fleetHubProvider).valueOrNull?.locations ?? const [];
    final shapeClosed = _vertices.length >= 3;

    return Scaffold(
      backgroundColor: p.surface,
      appBar: AppBar(
        title: Text(_isEdit ? context.l10n.editZone : context.l10n.newZone),
        actions: [
          if (_isEdit)
            IconButton(
              tooltip: context.l10n.deleteZone2,
              onPressed: _saving ? null : _delete,
              icon: const Icon(Icons.delete_outline_rounded),
            ),
          TextButton(
            onPressed: _saving || _saveBlocked ? null : _save,
            child: _saving
                ? const SizedBox(
                    width: 18,
                    height: 18,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                : Text(context.l10n.save),
          ),
        ],
      ),
      body: Column(
        children: [
          Expanded(
            flex: 5,
            child: Stack(
              children: [
                GoogleMap(
                  initialCameraPosition:
                      CameraPosition(target: _initialTarget, zoom: 14),
                  onMapCreated: (c) {
                    _map = c;
                    _fitToZone();
                  },
                  onTap: _readOnly ? null : _onMapTap,
                  myLocationButtonEnabled: false,
                  mapToolbarEnabled: false,
                  circles: {
                    if (_shape == _Shape.circle && _center != null)
                      Circle(
                        circleId: const CircleId('draft'),
                        center: _center!,
                        radius: _radius,
                        fillColor: AppColors.primary.withValues(alpha: 0.16),
                        strokeColor: AppColors.primary,
                        strokeWidth: 2,
                      ),
                  },
                  polygons: {
                    if (_shape != _Shape.circle && shapeClosed)
                      Polygon(
                        polygonId: const PolygonId('draft'),
                        points: _vertices,
                        fillColor: AppColors.primary.withValues(alpha: 0.16),
                        strokeColor: AppColors.primary,
                        strokeWidth: 2,
                      ),
                  },
                  polylines: {
                    if (_corridorLine.length >= 2)
                      ...geofenceCorridorPolylines(
                        id: 'draft',
                        line: _corridorLine,
                        color: AppColors.primary,
                      ),
                    if (_shape == _Shape.polygon && _vertices.length == 2)
                      Polyline(
                        polylineId: const PolylineId('draft-edge'),
                        points: _vertices,
                        color: AppColors.primary,
                        width: 2,
                      ),
                  },
                  markers: {
                    if (_shape == _Shape.circle && _center != null)
                      Marker(
                        markerId: const MarkerId('c'),
                        position: _center!,
                        draggable: true,
                        onDragEnd: (p) => setState(() => _center = p),
                      ),
                    if (_shape == _Shape.rectangle && _rectStart != null)
                      Marker(
                        markerId: const MarkerId('r0'),
                        position: _rectStart!,
                      ),
                    if (_shape != _Shape.circle)
                      for (var i = 0; i < _vertices.length; i++)
                        Marker(
                          markerId: MarkerId('v$i'),
                          position: _vertices[i],
                          draggable: true,
                          alpha: 0.85,
                          onDragEnd: (p) => _moveVertex(i, p),
                        ),
                  },
                ),
                Positioned(
                  left: 12,
                  right: 12,
                  top: 12,
                  child: Material(
                    color: p.card,
                    elevation: 2,
                    borderRadius: BorderRadius.circular(12),
                    child: Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 12,
                        vertical: 8,
                      ),
                      child: Text(
                        _readOnly
                            ? context.l10n.geofenceCorridorEditOnWeb
                            : _hint,
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(color: p.textSecondary, fontSize: 13),
                      ),
                    ),
                  ),
                ),
              ],
            ),
          ),
          Expanded(
            flex: 6,
            child: Form(
              key: _form,
              child: ListView(
                padding: EdgeInsets.fromLTRB(
                  16,
                  12,
                  16,
                  16 + MediaQuery.paddingOf(context).bottom,
                ),
                children: [
                  if (_readOnly)
                    Text(
                      '${geofenceShapeLabel(widget.existing!, context.l10n)} · '
                      '${context.l10n.geofenceCorridorEditOnWeb}',
                      style: const TextStyle(color: AppColors.warning),
                    ),
                  if (!_readOnly)
                  SegmentedButton<_Shape>(
                    showSelectedIcon: false,
                    segments: [
                      ButtonSegment(
                        value: _Shape.circle,
                        label: Text(context.l10n.circle),
                        icon: const Icon(Icons.radio_button_unchecked),
                      ),
                      ButtonSegment(
                        value: _Shape.polygon,
                        label: Text(context.l10n.polygon),
                        icon: const Icon(Icons.pentagon_outlined),
                      ),
                      ButtonSegment(
                        value: _Shape.rectangle,
                        label: Text(context.l10n.rect),
                        icon: const Icon(Icons.crop_square_rounded),
                      ),
                    ],
                    selected: {_shape},
                    onSelectionChanged: (s) => _setShape(s.first),
                  ),
                  const SizedBox(height: 12),
                  if (_readOnly)
                    const SizedBox.shrink()
                  else if (_shape == _Shape.circle) ...[
                    Text(
                      context.l10n.radiusM(_radius.toStringAsFixed(0)),
                      style: TextStyle(color: p.textSecondary),
                    ),
                    Slider(
                      // Log scale up to the 50 km server cap.
                      value: geofenceRadiusToSlider(_radius),
                      label: '${_radius.toStringAsFixed(0)} m',
                      onChanged: (v) => setState(
                        () => _radius = geofenceSliderToRadius(v),
                      ),
                    ),
                  ] else
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        if (_shape == _Shape.polygon)
                          OutlinedButton.icon(
                            onPressed: _vertices.isEmpty
                                ? null
                                : () => setState(() => _vertices =
                                    _vertices.sublist(0, _vertices.length - 1)),
                            icon: const Icon(Icons.undo_rounded),
                            label: Text(context.l10n.undoPoint),
                          ),
                        OutlinedButton.icon(
                          onPressed: _vertices.isEmpty && _rectStart == null
                              ? null
                              : () => setState(() {
                                    _vertices = [];
                                    _rectStart = null;
                                  }),
                          icon: const Icon(Icons.delete_outline_rounded),
                          label: Text(context.l10n.clearShape),
                        ),
                      ],
                    ),
                  const SizedBox(height: 12),
                  TextFormField(
                    controller: _name,
                    readOnly: _readOnly,
                    maxLength: 100,
                    decoration: InputDecoration(
                      labelText: context.l10n.zoneName,
                      border: const OutlineInputBorder(),
                    ),
                    validator: (v) => (v ?? '').trim().isEmpty
                        ? context.l10n.zoneNameIsRequired
                        : null,
                  ),
                  const SizedBox(height: 8),
                  DropdownButtonFormField<String>(
                    initialValue: _category,
                    isExpanded: true,
                    decoration: InputDecoration(
                      labelText: context.l10n.category,
                      border: const OutlineInputBorder(),
                    ),
                    items: [
                      for (final c in categories)
                        DropdownMenuItem(
                          value: c,
                          child: Text(trUi(context.l10n, c)),
                        ),
                    ],
                    onChanged: _readOnly
                        ? null
                        : (v) => setState(() => _category = v ?? _category),
                  ),
                  const SizedBox(height: 12),
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    leading: const Icon(Icons.directions_car_outlined),
                    title: Text(context.l10n.vehiclesToWatch),
                    subtitle: Text(
                      _vehiclesSubtitle(),
                      style: TextStyle(
                        color: _vehiclesWarn ? AppColors.warning : p.textSecondary,
                      ),
                    ),
                    trailing: Icon(
                      _assignmentsLoad == GeofenceAssignmentsLoad.failed
                          ? Icons.refresh_rounded
                          : Icons.chevron_right_rounded,
                    ),
                    onTap: _readOnly || _loadingAssignments
                        ? null
                        : _assignmentsLoad == GeofenceAssignmentsLoad.failed
                            ? () => unawaited(
                                  _loadAssignments(widget.existing!.id),
                                )
                            : () => _pickVehicles(vehicles),
                  ),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(context.l10n.alertOnEnter),
                    value: _alertOnEnter,
                    onChanged:
                        _readOnly ? null : (v) => setState(() => _alertOnEnter = v),
                  ),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(context.l10n.alertOnExit),
                    value: _alertOnExit,
                    onChanged:
                        _readOnly ? null : (v) => setState(() => _alertOnExit = v),
                  ),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(context.l10n.active),
                    subtitle: Text(
                      context.l10n.inactiveZonesAreNotMonitored,
                      style: TextStyle(color: p.textSecondary),
                    ),
                    value: _isActive,
                    onChanged:
                        _readOnly ? null : (v) => setState(() => _isActive = v),
                  ),
                  const SizedBox(height: 8),
                  TextFormField(
                    controller: _description,
                    readOnly: _readOnly,
                    maxLength: 500,
                    maxLines: 2,
                    decoration: InputDecoration(
                      labelText: context.l10n.descriptionOptional,
                      border: const OutlineInputBorder(),
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _VehiclePicker extends StatefulWidget {
  const _VehiclePicker({required this.vehicles, required this.selected});

  final List<FleetVehicleLocation> vehicles;
  final Set<int> selected;

  @override
  State<_VehiclePicker> createState() => _VehiclePickerState();
}

class _VehiclePickerState extends State<_VehiclePicker> {
  late final Set<int> _selected = {...widget.selected};
  String _query = '';

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final q = _query.toLowerCase();
    final rows = widget.vehicles
        .where((v) =>
            q.isEmpty ||
            v.vehicleName.toLowerCase().contains(q) ||
            v.registrationNumber.toLowerCase().contains(q))
        .toList();

    return DraggableScrollableSheet(
      expand: false,
      initialChildSize: 0.75,
      maxChildSize: 0.95,
      builder: (ctx, scroll) => Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 8),
            child: Row(
              children: [
                Expanded(
                  child: Text(
                    context.l10n.vehicles6(_selected.length),
                    style: TextStyle(
                      fontSize: 16,
                      fontWeight: FontWeight.w700,
                      color: p.textPrimary,
                    ),
                  ),
                ),
                TextButton(
                  onPressed: () => setState(() => rows.length == _selected.length
                      ? _selected.clear()
                      : _selected.addAll(rows.map((v) => v.vehicleId))),
                  child: Text(
                    rows.length == _selected.length ? context.l10n.clear : context.l10n.selectAll,
                  ),
                ),
                FilledButton(
                  onPressed: () => Navigator.of(context).pop(_selected),
                  child: Text(context.l10n.done),
                ),
              ],
            ),
          ),
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16),
            child: TextField(
              decoration: InputDecoration(
                isDense: true,
                hintText: context.l10n.searchVehicles,
                prefixIcon: const Icon(Icons.search_rounded),
                border: const OutlineInputBorder(),
              ),
              onChanged: (v) => setState(() => _query = v),
            ),
          ),
          Expanded(
            child: rows.isEmpty
                ? Center(
                    child: Text(
                      context.l10n.noVehiclesFound,
                      style: TextStyle(color: p.textMuted),
                    ),
                  )
                : ListView.builder(
                    controller: scroll,
                    itemCount: rows.length,
                    itemBuilder: (_, i) {
                      final v = rows[i];
                      return CheckboxListTile(
                        value: _selected.contains(v.vehicleId),
                        title: Text(
                          v.vehicleName,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                        ),
                        subtitle: Text(
                          v.registrationNumber,
                          style: TextStyle(color: p.textSecondary),
                        ),
                        onChanged: (on) => setState(() => on == true
                            ? _selected.add(v.vehicleId)
                            : _selected.remove(v.vehicleId)),
                      );
                    },
                  ),
          ),
        ],
      ),
    );
  }
}
