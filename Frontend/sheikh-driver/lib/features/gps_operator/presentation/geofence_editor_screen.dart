import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/l10n/ui_text.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/widgets/geofence_distance.dart';
import '../../navigation/utils/gps_geo.dart';
import '../data/geofence_api.dart';
import '../domain/geofence_models.dart';
import '../domain/map_view_math.dart';
import '../domain/place_suggestion.dart';
import 'place_search_screen.dart';
import 'zone_editor_parts.dart';
import 'zone_vehicles_screen.dart';
import 'zone_view_parts.dart';

enum _Shape { circle, polygon, rectangle }

enum _Step { place, shape, alerts, done }

/// Create a zone in three steps (where, how big, which alerts), or edit one.
/// Vehicles and Entry/Exit alerts are saved in the same request, so a new zone
/// alerts immediately. Pops with true when something was saved.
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
  static const _defaultRadius = 500.0;

  /// Points closer than this are the same place: going back a step and on
  /// again must not throw a drawn shape away.
  static const _samePlaceKm = 0.05;

  /// Where the size dot first sits: up and to the right.
  static const _firstHandleAngle = -math.pi / 4.5;

  final _name = TextEditingController();
  final _note = TextEditingController();
  late _Step _step = _isEdit ? _Step.alerts : _Step.place;
  _Shape _shape = _Shape.circle;

  /// The middle of the zone; null until a place is chosen.
  LatLng? _center;
  double _radius = _defaultRadius;
  List<LatLng> _corners = [];

  /// The corners before each change, for Undo.
  final _cornersBefore = <List<LatLng>>[];
  List<LatLng> _box = [];
  String? _placeLabel;

  /// The zone name filled in from the place; replaced by the next place only
  /// while the user has not typed another.
  String _suggestedName = '';
  String _category = 'General';
  bool _isActive = true;
  bool _alertOnEnter = true;
  bool _alertOnExit = true;
  bool _showMore = false;

  /// Null = every vehicle of the company, the default for a new zone.
  Set<int>? _vehicleIds;
  GeofenceAssignmentsLoad _assignmentsLoad = GeofenceAssignmentsLoad.notStarted;
  bool _saving = false;
  bool _savedAny = false;
  bool _locating = false;

  GoogleMapController? _map;
  late final ValueNotifier<CameraPosition> _camera;
  Size _size = Size.zero;
  double _topRoom = 0;
  double _sheetHeight = 0;
  (_Step, _Shape, Size)? _roomMadeFor;
  double _handleAngle = _firstHandleAngle;
  bool _dragHintSeen = false;

  /// Finger position while a dot is dragged, from the middle of the map.
  Offset? _drag;

  bool get _isEdit => widget.existing != null;

  /// Set for a corridor. It opens read-only: saving it from the app would turn
  /// it into another shape and lose its width. Corridors are edited on the web.
  late final ZoneShape? _corridor = widget.existing?.isCorridor == true
      ? ZoneShape(widget.existing!)
      : null;

  /// The vehicles of an existing zone are not known yet.
  bool get _loadingAssignments =>
      _corridor == null &&
      geofenceSaveBlockedByAssignments(isEdit: _isEdit, load: _assignmentsLoad);

  List<LatLng> get _vertices => switch (_shape) {
        _Shape.circle => const [],
        _Shape.polygon => _corners,
        _Shape.rectangle => _box,
      };

  @override
  void initState() {
    super.initState();
    final g = widget.existing;
    if (g != null) {
      _name.text = g.name;
      _note.text = g.description ?? '';
      if ((g.category ?? '').trim().isNotEmpty) _category = g.category!;
      _isActive = g.isActive;
      _alertOnEnter = g.alertOnEnter;
      _alertOnExit = g.alertOnExit;
      _vehicleIds = {};
      if (_corridor case final corridor?) {
        _center = _middleOf(corridor.line);
      } else if (g.isCircle) {
        _center = LatLng(g.centerLat, g.centerLng);
        if (g.radiusMeters > 0) _radius = g.radiusMeters;
      } else {
        final ring = [
          for (final p in parseGeofenceRing(g.geoJson)) LatLng(p.lat, p.lng),
        ];
        if (g.areaType.toLowerCase().contains('rect') && ring.length == 4) {
          _shape = _Shape.rectangle;
          _box = ring;
        } else {
          _shape = _Shape.polygon;
          _corners = ring;
        }
        _center = _middleOf(ring);
      }
      if (_corridor == null) unawaited(_loadAssignments());
    }
    _camera = ValueNotifier(
      CameraPosition(target: _center ?? _firstTarget(), zoom: 14),
    );
  }

  LatLng _firstTarget() {
    final hub = ref.read(fleetHubProvider).valueOrNull;
    final v = hub?.locations.where((l) => l.hasMapCoords).firstOrNull;
    return v == null
        ? const LatLng(31.5204, 74.3587)
        : LatLng(v.latitude!, v.longitude!);
  }

  Future<void> _loadAssignments() async {
    setState(() => _assignmentsLoad = GeofenceAssignmentsLoad.loading);
    try {
      final rows =
          await ref.read(geofenceApiProvider).assignments(widget.existing!.id);
      if (!mounted) return;
      setState(() {
        _vehicleIds = {
          for (final a in rows)
            if (a.vehicleId != null) a.vehicleId!,
        };
        _assignmentsLoad = GeofenceAssignmentsLoad.loaded;
      });
    } catch (_) {
      // Saving then sends no vehicleIds, so the zone keeps the ones it has.
      if (mounted) {
        setState(() => _assignmentsLoad = GeofenceAssignmentsLoad.failed);
      }
    }
  }

  @override
  void dispose() {
    _name.dispose();
    _note.dispose();
    _camera.dispose();
    super.dispose();
  }

  // --- The map ---------------------------------------------------------------

  /// The part of the map between the top buttons and the sheet.
  Offset get _mapMiddle => Offset(
        _size.width / 2,
        (_topRoom + _size.height - _sheetHeight) / 2,
      );

  static LatLng? _middleOf(List<LatLng> points) {
    if (points.isEmpty) return null;
    final b = boundsOf(points);
    return LatLng((b.south + b.north) / 2, (b.west + b.east) / 2);
  }

  PlaceBounds? get _zoneBounds {
    if (_corridor != null) return _corridor.area;
    if (_vertices.length >= 3) return boundsOf(_vertices);
    final c = _center;
    return c == null ? null : circleBounds(c.latitude, c.longitude, _radius);
  }

  void _show(CameraPosition camera, {bool animate = true}) {
    final map = _map;
    if (map == null) {
      _camera.value = camera;
      return;
    }
    final update = CameraUpdate.newLatLngZoom(camera.target, camera.zoom);
    unawaited(
      (animate ? map.animateCamera(update) : map.moveCamera(update))
          .catchError((Object _) {}), // the map can be gone by now
    );
  }

  /// Fits the zone between the top buttons and the sheet.
  void _fit({bool animate = true}) {
    final bounds = _zoneBounds;
    if (bounds == null || _size.isEmpty) return;
    final height = _size.height - _topRoom - _sheetHeight;
    final margin = math.min(48.0, math.max(height, 0) * 0.15);
    _show(
      cameraFor(
        bounds,
        Size(_size.width - 2 * margin, height - 2 * margin),
      ),
      animate: animate,
    );
  }

  /// The map makes room for each new sheet once. When a sheet grows later
  /// (optional fields, keyboard) it just covers more of the map.
  void _onSheetHeight(double height) {
    final sheet = (_step, _shape, _size);
    if (!mounted || sheet == _roomMadeFor) return;
    final first = _sheetHeight == 0;
    // Back from the search the keyboard is still closing, and squeezes the
    // sheet: then this is not its last height yet.
    if (MediaQuery.viewInsetsOf(context).bottom == 0) _roomMadeFor = sheet;
    setState(() => _sheetHeight = height);
    // After the map has its new padding, which moves its middle. It gets that
    // in a microtask of the next frame, so later than that frame's callbacks.
    WidgetsBinding.instance.addPostFrameCallback((_) {
      scheduleMicrotask(() {
        if (!mounted) return;
        if (_step == _Step.place) {
          _show(_camera.value, animate: false);
        } else {
          _fit(animate: !first);
        }
      });
    });
  }

  void _onMapCreated(GoogleMapController map) {
    _map = map;
    if (_step == _Step.place) {
      _show(_camera.value, animate: false);
    } else {
      _fit(animate: false);
    }
  }

  void _onMapTap(LatLng p) {
    if (_saving) return;
    switch (_step) {
      case _Step.place:
        _show(CameraPosition(target: p, zoom: _camera.value.zoom));
      case _Step.shape:
        setState(() {
          switch (_shape) {
            case _Shape.circle:
              _center = p;
            case _Shape.polygon:
              _setCorners(withCorner(_corners, p));
            case _Shape.rectangle:
              final from = _middleOf(_box) ?? p;
              _box = [
                for (final c in _box)
                  LatLng(
                    c.latitude + p.latitude - from.latitude,
                    c.longitude + p.longitude - from.longitude,
                  ),
              ];
              _center = p;
          }
        });
      case _Step.alerts || _Step.done:
        break;
    }
  }

  // --- Dragging the dots -----------------------------------------------------

  void _setCorners(List<LatLng> next) {
    _cornersBefore.add(_corners);
    _corners = next;
  }

  Offset _circleHandle(CameraPosition camera) {
    final c = _center!;
    final px = _radius / metersPerPixel(c.latitude, camera.zoom);
    return mapOffsetOf(c, camera) + Offset.fromDirection(_handleAngle, px);
  }

  void _dragStart(Offset from) => _drag = from;

  void _dragCircle(Offset delta) {
    final at = _drag = (_drag ?? Offset.zero) + delta;
    final camera = _camera.value;
    final fromCentre = at - mapOffsetOf(_center!, camera);
    setState(() {
      _dragHintSeen = true;
      _handleAngle = fromCentre.direction;
      _radius = geofenceRoundRadius(
        fromCentre.distance * metersPerPixel(_center!.latitude, camera.zoom),
      );
    });
  }

  void _dragCorner(int i, Offset delta) {
    final at = _drag = (_drag ?? Offset.zero) + delta;
    final p = mapPointAt(at, _camera.value);
    setState(() {
      if (_shape == _Shape.polygon) {
        _corners = [..._corners]..[i] = p;
        return;
      }
      // Keep the box straight: the opposite corner stays where it is.
      final o = _box[(i + 2) % 4];
      final next = [..._box]..[i] = p;
      final sameLat = _box[(i + 1) % 4].latitude == _box[i].latitude;
      next[(i + 1) % 4] = sameLat
          ? LatLng(p.latitude, o.longitude)
          : LatLng(o.latitude, p.longitude);
      next[(i + 3) % 4] = sameLat
          ? LatLng(o.latitude, p.longitude)
          : LatLng(p.latitude, o.longitude);
      _box = next;
    });
  }

  void _dragEnd() {
    if (_drag == null) return;
    _drag = null;
    if (_shape == _Shape.circle) _fit();
  }

  // --- Step 1: where ---------------------------------------------------------

  void _startAt(LatLng point, {String? name}) {
    final old = _center;
    final same = old != null &&
        haversineKm(
              old.latitude,
              old.longitude,
              point.latitude,
              point.longitude,
            ) <
            _samePlaceKm;
    final suggested = name ?? context.l10n.newZone;
    setState(() {
      if (!same) {
        _center = point;
        _corners = [];
        _cornersBefore.clear();
        _box = [];
        if (_shape == _Shape.rectangle) _box = _boxAround(point);
      }
      if (name != null || !same) _placeLabel = suggested;
      if (_name.text.trim().isEmpty ||
          (_name.text == _suggestedName && (name != null || !same))) {
        _name.text = _suggestedName = String.fromCharCodes(
          suggested.runes.take(_maxNameLength),
        );
      }
      _step = _Step.shape;
    });
    _fit();
  }

  Future<void> _search({bool vehicles = false}) async {
    final near = _camera.value.target;
    final fleet = ref.read(fleetHubProvider).valueOrNull?.locations ?? const [];
    final place = await Navigator.of(context).push<PlaceSuggestion>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) => PlaceSearchScreen(
          near: (lat: near.latitude, lng: near.longitude),
          vehicles: fleet,
          startWithVehicles: vehicles,
        ),
      ),
    );
    if (place == null || !mounted) return;
    _startAt(LatLng(place.lat, place.lng), name: place.name ?? place.label);
  }

  Future<void> _useMyLocation() async {
    setState(() => _locating = true);
    Position? position;
    try {
      final permission = await Geolocator.requestPermission();
      if (permission != LocationPermission.denied &&
          permission != LocationPermission.deniedForever) {
        position = await Geolocator.getCurrentPosition(
          timeLimit: const Duration(seconds: 15),
        );
      }
    } catch (_) {
      // Location is off, or no fix in time: said below.
    }
    if (!mounted) return;
    setState(() => _locating = false);
    if (position == null) {
      _snack(context.l10n.zoneLocationFailed);
    } else {
      _startAt(LatLng(position.latitude, position.longitude));
    }
  }

  // --- Step 2: how big -------------------------------------------------------

  List<LatLng> _boxAround(LatLng c) {
    final b = circleBounds(c.latitude, c.longitude, _radius);
    return [
      LatLng(b.south, b.west),
      LatLng(b.south, b.east),
      LatLng(b.north, b.east),
      LatLng(b.north, b.west),
    ];
  }

  void _setShape(_Shape shape) {
    if (shape == _shape) return;
    setState(() {
      // The next shape starts where this one is.
      if (_vertices.length >= 3) _center = _middleOf(_vertices);
      _shape = shape;
      if (shape == _Shape.rectangle && _box.isEmpty) {
        _box = _boxAround(_center!);
      }
    });
    _fit();
  }

  void _setRadius(double meters) {
    setState(() => _radius = meters);
    _fit();
  }

  String _distance(double meters) {
    if (meters < 1000) {
      return context.l10n.zoneMetres(meters.toStringAsFixed(0));
    }
    final km = (meters / 1000).toStringAsFixed(2);
    return context.l10n.km2(km.replaceFirst(RegExp(r'\.?0+$'), ''));
  }

  // --- Step 3: alerts, vehicles, name ----------------------------------------

  static const _maxNameLength = 100;

  List<({double lat, double lng})> get _ring =>
      [for (final v in _vertices) (lat: v.latitude, lng: v.longitude)];

  /// Platform staff see vehicles of many companies in one list; a zone belongs
  /// to one, so there is no "all" to start from and they pick.
  Set<int> _chosen(List<FleetVehicleLocation> fleet) =>
      _vehicleIds ??
      (fleet.any((v) => v.tenantId != null)
          ? const {}
          : {for (final v in fleet) v.vehicleId});

  Future<void> _pickVehicles(List<FleetVehicleLocation> fleet) async {
    final picked = await Navigator.of(context).push<Set<int>>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) =>
            ZoneVehiclesScreen(vehicles: fleet, selected: _chosen(fleet)),
      ),
    );
    if (picked != null) setState(() => _vehicleIds = picked);
  }

  Future<void> _save(Set<int> vehicleIds) async {
    if (_corridor != null || _loadingAssignments) return;
    final circle = _shape == _Shape.circle;
    final geometryError = validateGeofenceGeometry(
      circle: circle,
      radiusMeters: _radius,
      hasCenter: _center != null,
      vertices: _ring,
    );
    if (geometryError != null) {
      _snack(geometryError);
      return;
    }
    final note = _note.text.trim();
    final draft = GeofenceDraft(
      name: _name.text.trim(),
      category: _category,
      areaType: _shape.name,
      centerLat: circle ? _center!.latitude : 0,
      centerLng: circle ? _center!.longitude : 0,
      radiusMeters: circle ? _radius : 0,
      geoJson: circle ? null : geofenceRingToGeoJson(_ring),
      description: note.isEmpty ? null : note,
      color: widget.existing?.color,
      isActive: _isActive,
      alertOnEnter: _alertOnEnter,
      alertOnExit: _alertOnExit,
      vehicleIds: geofenceVehicleIdsForSave(
        isEdit: _isEdit,
        load: _assignmentsLoad,
        selected: vehicleIds,
      ),
    );

    FocusScope.of(context).unfocus();
    setState(() => _saving = true);
    try {
      final api = ref.read(geofenceApiProvider);
      if (_isEdit) {
        await api.update(widget.existing!.id, draft);
      } else {
        await api.create(draft);
      }
      if (!mounted) return;
      if (_isEdit) {
        Navigator.of(context).pop(true);
        return;
      }
      setState(() {
        _savedAny = true;
        _step = _Step.done;
      });
    } catch (e) {
      if (mounted) _snack(ErrorHandler.message(e));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  void _addAnother() => setState(() {
        _step = _Step.place;
        _shape = _Shape.circle;
        _center = null;
        _radius = _defaultRadius;
        _corners = [];
        _cornersBefore.clear();
        _box = [];
        _placeLabel = null;
        _name.clear();
        _note.clear();
        _suggestedName = '';
        _category = 'General';
        _isActive = _alertOnEnter = _alertOnExit = true;
        _showMore = false;
        _vehicleIds = null;
        _handleAngle = _firstHandleAngle;
      });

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

  void _back() {
    if (_saving) return;
    switch (_step) {
      case _Step.shape:
        setState(() => _step = _isEdit ? _Step.alerts : _Step.place);
        if (!_isEdit) {
          // The pin comes back to the zone, not to wherever the map was moved.
          final c = _center;
          if (c != null) {
            _show(CameraPosition(target: c, zoom: _camera.value.zoom));
          }
        }
      case _Step.alerts when !_isEdit:
        setState(() => _step = _Step.shape);
      case _Step.place || _Step.alerts || _Step.done:
        Navigator.of(context).pop(_savedAny);
    }
  }

  // --- What is on screen -----------------------------------------------------

  @override
  Widget build(BuildContext context) {
    final hub = ref.watch(fleetHubProvider);
    final fleet = hub.valueOrNull?.locations ?? const <FleetVehicleLocation>[];
    final media = MediaQuery.of(context);

    return PopScope<Object?>(
      canPop: false,
      onPopInvokedWithResult: (popped, _) {
        if (!popped) _back();
      },
      // The map is light in dark mode too: keep the clock and battery dark.
      child: AnnotatedRegion<SystemUiOverlayStyle>(
        value: SystemUiOverlayStyle.dark,
        child: Scaffold(
          backgroundColor: context.sg.surface,
          // The sheet makes room for the keyboard; the map stays as it is.
          resizeToAvoidBottomInset: false,
          body: LayoutBuilder(
            builder: (context, box) {
              _size = box.biggest;
              _topRoom = media.padding.top + 76;
              return Stack(
                children: [
                  Positioned.fill(child: _mapView()),
                  if (_step == _Step.place) _pin(),
                  if (_step == _Step.shape) Positioned.fill(child: _handles()),
                  PositionedDirectional(
                    start: 16,
                    end: 16,
                    top: media.padding.top + 12,
                    child: _topBar(),
                  ),
                  if (_step == _Step.shape &&
                      _shape == _Shape.circle &&
                      !_dragHintSeen)
                    Positioned(
                      left: 16,
                      right: 16,
                      top: media.padding.top + 72,
                      child: _dragHint(),
                    ),
                  Positioned(
                    left: 0,
                    right: 0,
                    bottom: media.viewInsets.bottom,
                    child: ConstrainedBox(
                      constraints: BoxConstraints(
                        maxHeight: math.max(
                          box.maxHeight - _topRoom - media.viewInsets.bottom,
                          0,
                        ),
                      ),
                      child: MeasureHeight(
                        onHeight: _onSheetHeight,
                        child: switch (_step) {
                          _Step.place => _placeSheet(),
                          _Step.shape => _shapeSheet(),
                          _Step.alerts when _corridor != null =>
                            _corridorSheet(widget.existing!),
                          _Step.alerts =>
                            _alertsSheet(fleet, loading: _fleetLoading(hub)),
                          _Step.done => _doneSheet(fleet),
                        },
                      ),
                    ),
                  ),
                ],
              );
            },
          ),
        ),
      ),
    );
  }

  static bool _fleetLoading(AsyncValue<FleetHubState> hub) =>
      hub.isLoading && !hub.hasValue;

  /// Google's own tap waits to see if a second one follows, so corners tapped
  /// quickly get lost, and so do taps on a shop or station. These do not.
  Widget _mapView() => ZoneMapTaps(
        onTap: (at) => _onMapTap(mapPointAt(at - _mapMiddle, _camera.value)),
        child: _googleMap(),
      );

  Widget _googleMap() => GoogleMap(
        initialCameraPosition: _camera.value,
        onMapCreated: _onMapCreated,
        onCameraMove: (c) => _camera.value = c,
        padding: EdgeInsets.only(top: _topRoom, bottom: _sheetHeight),
        // The dots are placed for a flat map with north up.
        rotateGesturesEnabled: false,
        tiltGesturesEnabled: false,
        myLocationButtonEnabled: false,
        mapToolbarEnabled: false,
        zoomControlsEnabled: false,
        circles: {
          if (_step != _Step.place &&
              _corridor == null &&
              _shape == _Shape.circle &&
              _center != null)
            Circle(
              circleId: const CircleId('zone'),
              center: _center!,
              radius: _radius,
              fillColor: AppColors.accent.withValues(alpha: 0.26),
              strokeColor: AppColors.primary,
              strokeWidth: 3,
            ),
        },
        polygons: {
          if (_step != _Step.place && _vertices.length >= 3)
            Polygon(
              polygonId: const PolygonId('zone'),
              points: _vertices,
              fillColor: AppColors.accent.withValues(alpha: 0.26),
              strokeColor: AppColors.primary,
              strokeWidth: 3,
            ),
        },
        polylines: {
          if (_corridor != null)
            ...geofenceCorridorPolylines(
              id: 'zone',
              line: _corridor.line,
              color: AppColors.primary,
            ),
          if (_step != _Step.place && _vertices.length == 2)
            Polyline(
              polylineId: const PolylineId('zone-edge'),
              points: _vertices,
              color: AppColors.primary,
              width: 3,
            ),
        },
      );

  Widget _pin() => Positioned(
        left: _mapMiddle.dx - ZonePin.size.width / 2,
        // The tip is 2 px above the bottom of the drawing.
        top: _mapMiddle.dy - ZonePin.size.height + 2,
        child: const IgnorePointer(child: ZonePin()),
      );

  Widget _handles() => ValueListenableBuilder<CameraPosition>(
        valueListenable: _camera,
        builder: (context, camera, _) {
          Widget at(Offset offset, Widget child, double size) => Positioned(
                left: _mapMiddle.dx + offset.dx - size / 2,
                top: _mapMiddle.dy + offset.dy - size / 2,
                child: child,
              );
          return Stack(
            children: [
              if (_shape == _Shape.circle && _center != null) ...[
                at(
                  mapOffsetOf(_center!, camera),
                  IgnorePointer(
                    child: Container(
                      width: 14,
                      height: 14,
                      decoration: BoxDecoration(
                        shape: BoxShape.circle,
                        color: AppColors.primary,
                        border: Border.all(color: Colors.white, width: 2.5),
                      ),
                    ),
                  ),
                  14,
                ),
                at(
                  _circleHandle(camera),
                  ZoneHandle(
                    key: const ValueKey('zone-edge'),
                    label: context.l10n.zoneDragEdge,
                    onStart: () => _dragStart(_circleHandle(_camera.value)),
                    onMove: _dragCircle,
                    onEnd: _dragEnd,
                  ),
                  ZoneHandle.size,
                ),
              ],
              for (final (i, v) in _vertices.indexed)
                at(
                  mapOffsetOf(v, camera),
                  ZoneHandle(
                    key: ValueKey('zone-corner-$i'),
                    label: context.l10n.zoneCorner(i + 1),
                    onStart: () {
                      if (_shape == _Shape.polygon) {
                        _cornersBefore.add(_corners);
                      }
                      _dragStart(mapOffsetOf(_vertices[i], _camera.value));
                    },
                    onMove: (d) => _dragCorner(i, d),
                    onEnd: _dragEnd,
                  ),
                  ZoneHandle.size,
                ),
            ],
          );
        },
      );

  Widget _topBar() {
    final p = context.sg;
    Widget round(IconData icon, String label, VoidCallback? onTap) =>
        ZoneFloating(
          child: IconButton(
            tooltip: label,
            onPressed: onTap,
            icon: Icon(icon, color: p.textPrimary),
          ),
        );
    Widget pill(IconData icon, String text, VoidCallback onTap,
            {String? action}) =>
        ZoneFloating(
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 48),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 16),
              child: Row(
                children: [
                  Icon(icon, size: 20, color: p.heroWash),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Text(
                      text,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 15,
                        fontWeight: FontWeight.w600,
                        color: p.textPrimary,
                      ),
                    ),
                  ),
                  if (action != null) ...[
                    const SizedBox(width: 10),
                    Text(
                      action,
                      style: TextStyle(
                        fontSize: 13,
                        fontWeight: FontWeight.w700,
                        color: p.heroWash,
                      ),
                    ),
                  ],
                ],
              ),
            ),
          ),
        );
    return Row(
      children: [
        round(
          _step == _Step.done ? Icons.close_rounded : Icons.arrow_back_rounded,
          context.l10n.back,
          _back,
        ),
        const SizedBox(width: 10),
        Expanded(
          child: switch (_step) {
            _Step.shape => pill(
                Icons.search_rounded,
                _placeLabel ?? context.l10n.searchPlace,
                _search,
                action: _placeLabel == null ? null : context.l10n.zoneChange,
              ),
            _Step.alerts when _isEdit && _corridor == null => pill(
                Icons.edit_location_alt_outlined,
                context.l10n.zoneChangeShape,
                () => setState(() => _step = _Step.shape),
              ),
            _ => const SizedBox.shrink(),
          },
        ),
        if (_isEdit && _step == _Step.alerts) ...[
          const SizedBox(width: 10),
          round(
            Icons.delete_outline_rounded,
            context.l10n.deleteZone2,
            _saving || _loadingAssignments ? null : _delete,
          ),
        ],
      ],
    );
  }

  Widget _dragHint() => IgnorePointer(
        child: Center(
          child: Container(
            padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
            decoration: BoxDecoration(
              color: AppColors.navy,
              borderRadius: BorderRadius.circular(18),
            ),
            child: Text(
              context.l10n.zoneDragDot,
              textAlign: TextAlign.center,
              style: const TextStyle(
                fontSize: 14,
                fontWeight: FontWeight.w600,
                color: Colors.white,
              ),
            ),
          ),
        ),
      );

  Widget _placeSheet() {
    final p = context.sg;
    return ZoneSheet(
      step: 1,
      title: context.l10n.zoneWhere,
      actions: [
        ZoneMainButton(
          label: context.l10n.zonePutAtPin,
          onPressed: () => _startAt(_camera.value.target),
        ),
      ],
      children: [
        Semantics(
          button: true,
          child: Material(
            color: p.card,
            shape: RoundedRectangleBorder(
              borderRadius: BorderRadius.circular(18),
              side: BorderSide(color: p.heroWash, width: 2),
            ),
            clipBehavior: Clip.antiAlias,
            child: InkWell(
              onTap: _search,
              child: ConstrainedBox(
                constraints: const BoxConstraints(minHeight: 56),
                child: Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 16),
                  child: Row(
                    children: [
                      Icon(Icons.search_rounded, color: p.heroWash),
                      const SizedBox(width: 12),
                      Expanded(
                        child: Text(
                          context.l10n.searchPlace,
                          style: TextStyle(
                            fontSize: 16,
                            color: p.textSecondary,
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ),
        const SizedBox(height: 12),
        Row(
          children: [
            Expanded(
              child: ZoneSoftButton(
                icon: Icons.my_location_rounded,
                label: context.l10n.zoneWhereIAm,
                busy: _locating,
                onPressed: _useMyLocation,
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: ZoneSoftButton(
                icon: Icons.directions_car_outlined,
                label: context.l10n.zoneAtVehicle,
                onPressed: () => _search(vehicles: true),
              ),
            ),
          ],
        ),
      ],
    );
  }

  Widget _shapeSheet() {
    final p = context.sg;
    final help = TextStyle(fontSize: 16, height: 1.45, color: p.textSecondary);
    return ZoneSheet(
      step: _isEdit ? null : 2,
      title: switch (_shape) {
        _Shape.circle => context.l10n.zoneHowBig,
        _Shape.polygon => context.l10n.zoneDraw,
        _Shape.rectangle => context.l10n.zoneFitBox,
      },
      actions: [
        ZoneMainButton(
          label: _isEdit ? context.l10n.done : context.l10n.zoneNext,
          onPressed: _shape == _Shape.polygon && _corners.length < 3
              ? null
              : () => setState(() => _step = _Step.alerts),
        ),
      ],
      children: [
        ZoneTabs(
          value: _shape,
          tabs: [
            (
              value: _Shape.circle,
              label: context.l10n.circle,
              icon: Icons.radio_button_unchecked
            ),
            (
              value: _Shape.polygon,
              label: context.l10n.zoneFree,
              icon: Icons.pentagon_outlined
            ),
            (
              value: _Shape.rectangle,
              label: context.l10n.zoneBox,
              icon: Icons.crop_square_rounded
            ),
          ],
          onChanged: _setShape,
        ),
        const SizedBox(height: 14),
        ...switch (_shape) {
          _Shape.circle => _circleControls(p),
          _Shape.polygon => [
              // Always two lines high, so the sheet does not grow over the map
              // while the corners are being tapped.
              Stack(
                children: [
                  ExcludeSemantics(child: Text('\n', style: help)),
                  Text(
                    switch (_corners.length) {
                      0 => context.l10n.zoneTapCorners,
                      < 3 => context.l10n.zoneMoreCorners(3 - _corners.length),
                      _ => context.l10n.zoneCornersMarked(_corners.length),
                    },
                    style: help,
                  ),
                ],
              ),
              const SizedBox(height: 12),
              Row(
                children: [
                  Expanded(
                    child: ZoneSoftButton(
                      icon: Icons.undo_rounded,
                      label: context.l10n.zoneUndo,
                      onPressed: _cornersBefore.isEmpty
                          ? null
                          : () => setState(
                              () => _corners = _cornersBefore.removeLast()),
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: ZoneSoftButton(
                      label: context.l10n.zoneStartAgain,
                      onPressed: _corners.isEmpty
                          ? null
                          : () => setState(() => _setCorners([])),
                    ),
                  ),
                ],
              ),
            ],
          _Shape.rectangle => [Text(context.l10n.zoneBoxHelp, style: help)],
        },
      ],
    );
  }

  List<Widget> _circleControls(SgPalette p) => [
        Row(
          children: [
            ZoneRoundButton(
              icon: Icons.remove_rounded,
              label: context.l10n.zoneSmaller,
              onPressed: _radius <= geofenceMinRadiusMeters
                  ? null
                  : () => _setRadius(geofenceStepRadius(_radius, up: false)),
            ),
            Expanded(
              child: Column(
                children: [
                  FittedBox(
                    child: Text(
                      _distance(_radius),
                      style: TextStyle(
                        fontSize: 34,
                        height: 1.2,
                        fontWeight: FontWeight.w800,
                        color: p.textPrimary,
                      ),
                    ),
                  ),
                  Text(
                    context.l10n.zoneAroundCentre,
                    textAlign: TextAlign.center,
                    style: TextStyle(fontSize: 13, color: p.textSecondary),
                  ),
                ],
              ),
            ),
            ZoneRoundButton(
              icon: Icons.add_rounded,
              label: context.l10n.zoneBigger,
              onPressed: _radius >= geofenceMaxRadiusMeters
                  ? null
                  : () => _setRadius(geofenceStepRadius(_radius, up: true)),
            ),
          ],
        ),
        const SizedBox(height: 12),
        Row(
          children: [
            for (final (i, (label, meters)) in [
              (context.l10n.zoneSizeBuilding, 100.0),
              (context.l10n.zoneSizeStreet, 500.0),
              (context.l10n.zoneSizeArea, 2000.0),
              (context.l10n.zoneSizeCity, 15000.0),
            ].indexed) ...[
              if (i > 0) const SizedBox(width: 8),
              Expanded(
                child: ZoneChoice(
                  on: _radius == meters,
                  onTap: () => _setRadius(meters),
                  child: Column(
                    children: [
                      FittedBox(
                        child: Text(
                          label,
                          style: TextStyle(
                            fontSize: 14,
                            fontWeight: FontWeight.w700,
                            color: p.textPrimary,
                          ),
                        ),
                      ),
                      FittedBox(
                        child: Text(
                          _distance(meters),
                          style:
                              TextStyle(fontSize: 12, color: p.textSecondary),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ],
          ],
        ),
      ];

  /// A corridor can be looked at and deleted here, not changed.
  Widget _corridorSheet(GpsGeofenceItem zone) {
    final l10n = context.l10n;
    final body = TextStyle(
      fontSize: 16,
      height: 1.5,
      color: context.sg.textSecondary,
    );
    final coverage = geofenceCoverageParts(zone, l10n);
    final note = (zone.description ?? '').trim();
    return ZoneSheet(
      title: zone.name,
      actions: [
        ZoneMainButton(
          label: l10n.done,
          onPressed: () => Navigator.of(context).pop(false),
        ),
      ],
      children: [
        _warning(l10n.geofenceCorridorEditOnWeb),
        const SizedBox(height: 12),
        Text(zoneAlertsLine(l10n, zone), style: body),
        if (geofenceIsUnassigned(zone))
          _warning(l10n.noneSelectedZoneWillNotBe)
        else
          Text(coverage.join(' · '), style: body),
        if (_category != 'General') Text(trUi(l10n, _category), style: body),
        if (note.isNotEmpty) Text(note, style: body),
      ],
    );
  }

  Widget _alertsSheet(
    List<FleetVehicleLocation> fleet, {
    required bool loading,
  }) {
    final p = context.sg;
    final chosen = _chosen(fleet);
    final waiting = _loadingAssignments || (_vehicleIds == null && loading);
    final failed = _assignmentsLoad == GeofenceAssignmentsLoad.failed;
    // All vehicles / branches / departments / drivers, set on the web, watch
    // the zone too when no vehicle is chosen.
    final existing = widget.existing;
    final alsoWatched = existing == null
        ? const <String>[]
        : geofenceCoverageParts(existing, context.l10n, includeVehicles: false);
    final unwatched =
        !waiting && !failed && chosen.isEmpty && alsoWatched.isEmpty;
    final categories = {..._categories, _category};
    final small = TextStyle(fontSize: 13, color: p.textSecondary);
    final strong = TextStyle(
      fontSize: 16,
      fontWeight: FontWeight.w700,
      color: p.textPrimary,
    );
    Widget tile(Widget child, {VoidCallback? onTap}) => Material(
          color: p.surface,
          borderRadius: BorderRadius.circular(18),
          clipBehavior: Clip.antiAlias,
          child: InkWell(
            onTap: onTap,
            child: ConstrainedBox(
              constraints: const BoxConstraints(minHeight: 64),
              child: Padding(
                padding:
                    const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
                child: child,
              ),
            ),
          ),
        );
    final activeSwitch = SwitchListTile(
      contentPadding: const EdgeInsets.symmetric(horizontal: 14),
      title: Text(context.l10n.active, style: strong),
      subtitle: Text(context.l10n.inactiveZonesAreNotMonitored, style: small),
      value: _isActive,
      onChanged: (v) => setState(() => _isActive = v),
    );

    return ZoneSheet(
      step: _isEdit ? null : 3,
      title: context.l10n.zoneTellMe,
      actions: [
        ValueListenableBuilder(
          valueListenable: _name,
          builder: (context, name, _) {
            final named = name.text.trim().isNotEmpty;
            return ZoneMainButton(
              label: named ? context.l10n.zoneSave : context.l10n.zoneNameFirst,
              busy: _saving,
              // Saving while the vehicles are still loading could store the
              // wrong ones.
              onPressed: named && !waiting ? () => _save(chosen) : null,
            );
          },
        ),
      ],
      children: [
        IntrinsicHeight(
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Expanded(
                child: ZoneAlertCard(
                  label: context.l10n.zoneComesIn,
                  comesIn: true,
                  on: _alertOnEnter,
                  onTap: () => setState(() => _alertOnEnter = !_alertOnEnter),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: ZoneAlertCard(
                  label: context.l10n.zoneGoesOut,
                  comesIn: false,
                  on: _alertOnExit,
                  onTap: () => setState(() => _alertOnExit = !_alertOnExit),
                ),
              ),
            ],
          ),
        ),
        if (!_alertOnEnter && !_alertOnExit) ...[
          const SizedBox(height: 10),
          _warning(context.l10n.zoneAlertsOff),
        ],
        const SizedBox(height: 12),
        tile(
          Row(
            children: [
              Icon(Icons.directions_car_outlined, color: p.heroWash),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(context.l10n.vehicles, style: small),
                    const SizedBox(height: 3),
                    if (unwatched)
                      _warning(context.l10n.noneSelectedZoneWillNotBe)
                    else
                      Text(
                        waiting
                            ? context.l10n.loading
                            : failed
                                ? context.l10n.zoneVehiclesNotLoaded
                                : chosen.isEmpty
                                    ? context.l10n.geofenceAlsoWatches(
                                        alsoWatched.join(' · '),
                                      )
                                    : _vehicleText(fleet, chosen),
                        style: strong,
                      ),
                  ],
                ),
              ),
              if (!waiting && !failed) ...[
                const SizedBox(width: 10),
                Text(
                  context.l10n.zoneChange,
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                    color: p.heroWash,
                  ),
                ),
              ],
            ],
          ),
          onTap: waiting
              ? null
              : failed
                  ? _loadAssignments
                  : () => _pickVehicles(fleet),
        ),
        const SizedBox(height: 10),
        tile(
          TextField(
            controller: _name,
            maxLength: _maxNameLength,
            textInputAction: TextInputAction.done,
            style: strong,
            decoration: InputDecoration(
              labelText: context.l10n.zoneName,
              filled: false,
              isDense: true,
              counterText: '',
              contentPadding: EdgeInsets.zero,
              border: InputBorder.none,
              enabledBorder: InputBorder.none,
              focusedBorder: InputBorder.none,
            ),
          ),
        ),
        if (_isEdit) activeSwitch,
        Theme(
          data: Theme.of(context).copyWith(dividerColor: Colors.transparent),
          child: ExpansionTile(
            initiallyExpanded: _showMore,
            onExpansionChanged: (v) => _showMore = v,
            tilePadding: const EdgeInsets.symmetric(horizontal: 14),
            childrenPadding: const EdgeInsets.only(bottom: 8),
            expandedCrossAxisAlignment: CrossAxisAlignment.stretch,
            title: Text(
              context.l10n.zoneTypeAndNote,
              style: TextStyle(
                fontSize: 15,
                fontWeight: FontWeight.w600,
                color: p.textSecondary,
              ),
            ),
            children: [
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final c in categories)
                    ZoneChoice(
                      on: _category == c,
                      radius: 22,
                      padding: const EdgeInsets.symmetric(
                        horizontal: 16,
                        vertical: 12,
                      ),
                      onTap: () => setState(() => _category = c),
                      child: Text(
                        trUi(context.l10n, c),
                        style: TextStyle(
                          fontSize: 15,
                          fontWeight: FontWeight.w600,
                          color: p.textPrimary,
                        ),
                      ),
                    ),
                ],
              ),
              const SizedBox(height: 10),
              TextField(
                controller: _note,
                maxLength: 500,
                maxLines: 2,
                minLines: 1,
                decoration: InputDecoration(
                  hintText: context.l10n.zoneAddNote,
                  counterText: '',
                ),
              ),
              if (!_isEdit) activeSwitch,
            ],
          ),
        ),
      ],
    );
  }

  Widget _warning(String text) => Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Icon(
            Icons.warning_amber_rounded,
            size: 18,
            color: AppColors.warning,
          ),
          const SizedBox(width: 6),
          Expanded(
            child: Text(
              text,
              style: TextStyle(
                fontSize: 14,
                fontWeight: FontWeight.w600,
                color: context.sg.textPrimary,
              ),
            ),
          ),
        ],
      );

  String _vehicleText(List<FleetVehicleLocation> fleet, Set<int> chosen) {
    if (chosen.length == 1) {
      final only = fleet.where((v) => v.vehicleId == chosen.first).firstOrNull;
      if (only != null) return only.registrationNumber;
    }
    return fleet.isNotEmpty &&
            chosen.length == fleet.length &&
            fleet.every((v) => chosen.contains(v.vehicleId))
        ? context.l10n.zoneAllVehicles(chosen.length)
        : context.l10n.zoneSomeVehicles(chosen.length);
  }

  Widget _doneSheet(List<FleetVehicleLocation> fleet) {
    final p = context.sg;
    final chosen = _chosen(fleet);
    final name = _name.text.trim();
    final watching =
        _isActive && chosen.isNotEmpty && (_alertOnEnter || _alertOnExit);
    final body = TextStyle(fontSize: 16, height: 1.5, color: p.textSecondary);
    return ZoneSheet(
      header: Container(
        width: 64,
        height: 64,
        decoration: const BoxDecoration(
          color: AppColors.accent,
          shape: BoxShape.circle,
        ),
        child: const Icon(Icons.check_rounded, size: 38, color: AppColors.navy),
      ),
      title: watching ? context.l10n.zoneIsOn : context.l10n.zoneSaved,
      actions: [
        ZoneMainButton(
          label: context.l10n.done,
          onPressed: () => Navigator.of(context).pop(true),
        ),
        const SizedBox(height: 10),
        ZoneSoftButton(
          label: context.l10n.zoneAddAnother,
          onPressed: _addAnother,
        ),
      ],
      children: [
        if (watching) ...[
          Text(
            _alertOnEnter && _alertOnExit
                ? context.l10n.zoneTellBoth(name)
                : _alertOnEnter
                    ? context.l10n.zoneTellIn(name)
                    : context.l10n.zoneTellOut(name),
            style: body,
          ),
          const SizedBox(height: 6),
          Text(_vehicleText(fleet, chosen), style: body),
        ] else
          Text(
            !_isActive
                ? context.l10n.inactiveZonesAreNotMonitored
                : chosen.isEmpty
                    ? context.l10n.noneSelectedZoneWillNotBe
                    : context.l10n.zoneAlertsOff,
            style: body,
          ),
      ],
    );
  }
}
