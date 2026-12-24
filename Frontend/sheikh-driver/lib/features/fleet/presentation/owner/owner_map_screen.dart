import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../../../core/constants/app_theme.dart';
import '../../../../core/l10n/l10n.dart';
import '../../../../shared/widgets/owner_ui.dart';
import '../../../../shared/widgets/sg_ui.dart';
import '../../domain/fleet_display.dart';
import '../../domain/fleet_models.dart';
import '../../domain/vehicle_group.dart';
import '../fleet_hub_notifier.dart';
import '../fleet_vehicle_filters.dart';
import '../widgets/vehicle_comms_buttons.dart';
import 'owner_vehicles_screen.dart';
import 'plate_pin_icons.dart';
import 'owner_fleet.dart';
import 'vehicle_words.dart';

/// Camera that shows all [points] in a free area of [size] dp. Worked out here
/// and not with `newLatLngBounds`, which throws when the area is small.
CameraPosition cameraForAll(List<LatLng> points, Size size) {
  final lats = points.map((p) => p.latitude);
  final lngs = points.map((p) => p.longitude);
  final south = lats.reduce(math.min), north = lats.reduce(math.max);
  final west = lngs.reduce(math.min), east = lngs.reduce(math.max);
  double zoom(double dp, double part) =>
      math.log(math.max(dp, 40) / 256 / math.max(part, 1e-9)) / math.ln2;
  return CameraPosition(
    target: LatLng((south + north) / 2, (west + east) / 2),
    zoom: math
        .min(
          zoom(size.width, (east - west) / 360),
          zoom(size.height, down(south) - down(north)),
        )
        .clamp(2, 14),
  );
}

/// All vehicles on a map as plate pins, one of them on the card below.
class OwnerMapScreen extends ConsumerStatefulWidget {
  const OwnerMapScreen({super.key, this.vehicleId});

  /// Vehicle to select (from `/fleet/map?vehicleId=`).
  final int? vehicleId;

  @override
  ConsumerState<OwnerMapScreen> createState() => _OwnerMapScreenState();
}

/// Place from north to south on the world map, 0 to 1; the world is 256 dp
/// wide at zoom 0.
double down(double lat) {
  final s = math.sin(lat * math.pi / 180).clamp(-0.9999, 0.9999);
  return 0.5 - math.log((1 + s) / (1 - s)) / (4 * math.pi);
}

/// The vehicles with room for a plate at [zoom]: no other vehicle stands
/// under it and no other plate is in the way. In a crowd plates only hide
/// each other. Those in [always] have one in any case, and go first.
Set<int> pinsWithPlate(
  Iterable<FleetVehicleLocation> vehicles,
  double zoom, {
  double textScale = 1,
  Set<int> always = const {},
}) {
  const tallest = 56.0, widest = 190.0, dot = 30.0;
  final world = 256 * math.pow(2, zoom);
  final pins = [
    for (final v in vehicles)
      (
        id: v.vehicleId,
        x: (v.longitude! + 180) / 360 * world,
        y: down(v.latitude!) * world,
        // About what a pin is wide: icon, sides and letters.
        half:
            (46 + math.min(120, vehiclePlate(v).length * 8.5 * textScale)) / 2,
      ),
  ];
  // Only pins in the same or a neighbour field can touch each other.
  final fields = <(int, int), List<int>>{};
  (int, int) field(int i) => (pins[i].x ~/ widest, pins[i].y ~/ tallest);
  for (var i = 0; i < pins.length; i++) {
    (fields[field(i)] ??= []).add(i);
  }
  final named = <int>{
    for (final p in pins)
      if (always.contains(p.id)) p.id
  };
  for (var i = 0; i < pins.length; i++) {
    final a = pins[i];
    if (named.contains(a.id)) continue;
    final (fx, fy) = field(i);
    var free = true;
    for (var x = fx - 1; free && x <= fx + 1; x++) {
      for (var y = fy - 1; free && y <= fy + 1; y++) {
        free = !(fields[(x, y)] ?? const []).any((j) {
          if (j == i) return false;
          final b = pins[j];
          final other = named.contains(b.id) ? b.half : dot / 2;
          return (a.x - b.x).abs() < a.half + other &&
              (a.y - b.y).abs() < (named.contains(b.id) ? 48 : 40);
        });
      }
    }
    if (free) named.add(a.id);
  }
  return named;
}

/// One pin. [vehicle] is null while its new picture is being drawn, so that
/// the next round looks at it again.
typedef _Pin = ({FleetVehicleLocation? vehicle, PinLook look, Marker marker});

class _OwnerMapScreenState extends ConsumerState<OwnerMapScreen> {
  static const _topHeight = 72.0;
  static const _closeZoom = 15.0;

  late int? _id = widget.vehicleId;
  GoogleMapController? _map;

  /// How close the map is; decides which pins have room for a plate.
  double? _zoom;

  final _icons = PlatePinIcons.shared;
  final _pins = <int, _Pin>{};
  bool _drawing = false;

  // The map listens to these two and to nothing else: a GPS message that
  // changes no pin costs the map nothing.
  final _shown = ValueNotifier<Set<Marker>>(const {});
  final _cardHeight = ValueNotifier<double>(0);
  final _cardKey = GlobalKey();

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _syncPins(all: true); // dark mode, text size or screen changed
  }

  @override
  void didUpdateWidget(OwnerMapScreen old) {
    super.didUpdateWidget(old);
    final asked = widget.vehicleId;
    if (asked != null && asked != old.vehicleId) _select(asked, move: true);
  }

  @override
  void dispose() {
    _shown.dispose();
    _cardHeight.dispose();
    super.dispose();
  }

  List<FleetVehicleLocation> get _rows =>
      ref.read(ownerFleetProvider).valueOrNull?.locations ?? const [];

  Future<void> _refresh() => ref.read(fleetHubProvider.notifier).refresh();

  void _select(int id, {bool move = false}) {
    setState(() => _id = id);
    _syncPins();
    final v = _rows.where((v) => v.vehicleId == id).firstOrNull;
    if (move && v != null && v.hasMapCoords) {
      unawaited(_go(CameraPosition(target: _at(v), zoom: _closeZoom)));
    }
  }

  static LatLng _at(FleetVehicleLocation v) =>
      LatLng(v.latitude!, v.longitude!);

  Future<void> _go(CameraPosition to) async {
    try {
      await _map?.animateCamera(CameraUpdate.newCameraPosition(to));
    } catch (_) {
      // The map was closed in the meantime.
    }
  }

  CameraPosition _start(Size free) {
    final rows = _rows.where((v) => v.hasMapCoords);
    final asked = rows.where((v) => v.vehicleId == widget.vehicleId);
    return asked.isNotEmpty
        ? CameraPosition(target: _at(asked.first), zoom: _closeZoom)
        : cameraForAll(rows.map(_at).toList(), free);
  }

  /// First vehicle for the card. Stays the same while its place in the list
  /// changes; a new one is chosen only when it is gone (company switched).
  void _chooseFirst(List<FleetVehicleLocation> rows) {
    if (rows.isEmpty ||
        (_id != null && _id == widget.vehicleId) ||
        rows.any((v) => v.vehicleId == _id)) {
      return;
    }
    final now = DateTime.now();
    _id = rows
        .where((v) => v.hasMapCoords)
        .fold<FleetVehicleLocation?>(
          null,
          (a, b) => a == null || compareForOwner(b, a, now: now) < 0 ? b : a,
        )
        ?.vehicleId;
  }

  double get _pinTextScale =>
      MediaQuery.textScalerOf(context).clamp(maxScaleFactor: 1.3).scale(13) /
      13;

  PinLook _look(FleetVehicleLocation v, VehicleWords words, bool plate) {
    final tone = ownerToneColors(context, words.tone);
    final dark = Theme.of(context).brightness == Brightness.dark;
    final on = v.vehicleId == _id;
    final hot = words.tone == OwnerTone.hot;
    return (
      plate: plate ? vehiclePlate(v) : '',
      icon: words.icon,
      ink: on && !hot
          ? (dark ? const Color(0xFF062A2E) : Colors.white)
          : tone.ink,
      fill: hot
          ? tone.well
          : on
              ? (dark ? AppColors.emerald : AppColors.primary)
              : context.sg.card,
      selected: on,
      pixelRatio: MediaQuery.devicePixelRatioOf(context),
      textScale: _pinTextScale,
    );
  }

  /// Brings the pins in line with the vehicles; looks only at what changed.
  void _syncPins({bool all = false}) {
    final rows = _rows;
    _chooseFirst(rows);
    final onMap = {
      for (final v in rows)
        if (v.hasMapCoords) v.vehicleId: v,
    };
    final before = _pins.length;
    _pins.removeWhere((id, _) => !onMap.containsKey(id));
    var changed = _pins.length != before;
    final wanted = <PinLook>[];
    final zoom = _zoom;
    final named = zoom == null
        ? const <int>{}
        : pinsWithPlate(
            onMap.values,
            zoom,
            textScale: _pinTextScale,
            always: {
              for (final v in onMap.values)
                if (v.vehicleId == _id || v.status == FleetTrackStatus.sos)
                  v.vehicleId,
            },
          );

    for (final MapEntry(key: id, value: v) in onMap.entries) {
      final old = _pins[id];
      final on = id == _id;
      final plate = on || named.contains(id);
      if (!all &&
          old != null &&
          identical(old.vehicle, v) &&
          old.look.selected == on &&
          old.look.plate.isNotEmpty == plate) {
        continue;
      }
      final words = VehicleWords.of(context.l10n, v);
      final look = _look(v, words, plate);
      final icon = old != null && old.look == look
          ? old.marker.icon
          : _icons.ready(look);
      if (icon == null) {
        on ? wanted.insert(0, look) : wanted.add(look);
        if (old == null) continue; // shown as soon as its picture is ready
      }
      final marker = Marker(
        markerId: MarkerId('v$id'),
        position: _at(v),
        anchor: const Offset(0.5, 0.5),
        icon: icon ?? old!.marker.icon,
        zIndexInt: on
            ? 3
            : words.sos
                ? 2
                : (words.group == VehicleGroup.moving ? 1 : 0),
        // No jump of the camera when a pin is touched.
        consumeTapEvents: true,
        onTap: () => _select(id),
      );
      changed |= marker != old?.marker;
      _pins[id] = icon == null
          ? (vehicle: null, look: old!.look, marker: marker)
          : (vehicle: v, look: look, marker: marker);
    }
    if (changed) _shown.value = {for (final p in _pins.values) p.marker};
    if (wanted.isNotEmpty) unawaited(_draw(wanted));
  }

  /// Zoomed in or out: more or fewer plates have room now.
  Future<void> _onIdle() async {
    try {
      final zoom = await _map?.getZoomLevel();
      if (!mounted || zoom == null || zoom == _zoom) return;
      _zoom = zoom;
      _syncPins();
    } catch (_) {
      // The map was closed in the meantime.
    }
  }

  /// Draws a few pins at a time, so that a big fleet fills the map step by
  /// step and the phone stays free for touches.
  Future<void> _draw(List<PinLook> wanted) async {
    if (_drawing) return; // the round below asks for what is still missing
    _drawing = true;
    for (final look in wanted.take(24)) {
      await _icons.draw(look);
    }
    _drawing = false;
    if (mounted) _syncPins();
  }

  /// The card grows with its text. The map keeps that much free, so neither
  /// the Google logo nor a chosen vehicle is under it. Never shrinks: that
  /// would move the map each time a text gets shorter.
  void _measureCard(Duration _) {
    final box = _cardKey.currentContext?.findRenderObject() as RenderBox?;
    if (mounted && box != null && box.size.height > _cardHeight.value) {
      _cardHeight.value = box.size.height;
    }
  }

  Future<void> _find() async {
    final now = DateTime.now();
    final rows = [..._rows]..sort((a, b) => compareForOwner(a, b, now: now));
    final id = await showOwnerSheet<int>(
      context,
      title: context.l10n.owFindVehicle,
      builder: (_) => _FindVehicle(vehicles: rows),
    );
    if (id != null && mounted) _select(id, move: true);
  }

  Widget _mapLayer() => LayoutBuilder(
        builder: (context, box) => ListenableBuilder(
          listenable: Listenable.merge([_shown, _cardHeight]),
          builder: (context, _) {
            // One frame later the card is measured and the map can start at
            // the right place.
            if (_cardHeight.value == 0) return const SizedBox.expand();
            final bottom = math.min(
              _cardHeight.value + 20,
              math.max(0.0, box.maxHeight - _topHeight - 60),
            );
            // A pin stands with its middle on the place: leave room for half
            // a pin at each side.
            final free = Size(
              box.maxWidth - 140,
              box.maxHeight - _topHeight - bottom - 60,
            );
            final start = _start(free);
            if (_zoom == null) {
              _zoom = start.zoom;
              WidgetsBinding.instance.addPostFrameCallback((_) {
                if (mounted) _syncPins();
              });
            }
            return GoogleMap(
              onCameraIdle: _onIdle,
              initialCameraPosition: start,
              markers: _shown.value,
              padding: EdgeInsets.only(top: _topHeight, bottom: bottom),
              compassEnabled: false,
              mapToolbarEnabled: false,
              zoomControlsEnabled: false,
              myLocationButtonEnabled: false,
              rotateGesturesEnabled: false,
              tiltGesturesEnabled: false,
              buildingsEnabled: false,
              onMapCreated: (map) {
                _map = map;
                // Once more: the first position does not know the padding.
                unawaited(_go(start));
              },
            );
          },
        ),
      );

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    ref.listen(ownerFleetProvider, (_, __) => _syncPins());
    final load = ref.watch(ownerFleetProvider.select(vehiclesLoadOf));
    final hasPlaces = ref.watch(
      ownerFleetProvider.select(
        (a) => a.valueOrNull?.locations.any((v) => v.hasMapCoords) ?? false,
      ),
    );
    final Widget? instead = switch (load) {
      VehiclesLoad.loading => const SgBrandLoader(),
      VehiclesLoad.failed => OwnerEmpty(
          text: l10n.owVehiclesNotLoaded,
          action: l10n.owTryAgain,
          onAction: _refresh,
        ),
      VehiclesLoad.none => OwnerEmpty(text: l10n.owNoVehiclesYet),
      VehiclesLoad.ready =>
        hasPlaces ? null : OwnerEmpty(text: l10n.owNoSignal),
    };

    return Scaffold(
      backgroundColor: context.sg.surface,
      body: SafeArea(
        child: Stack(
          children: [
            Positioned.fill(
              child: instead == null
                  ? _mapLayer()
                  : Center(
                      child: Padding(
                        padding:
                            const EdgeInsets.fromLTRB(16, _topHeight, 16, 0),
                        child: instead,
                      ),
                    ),
            ),
            Positioned(
              top: 12,
              left: 16,
              right: 16,
              child: Wrap(
                alignment: WrapAlignment.spaceBetween,
                spacing: 8,
                runSpacing: 8,
                children: [
                  // Opened from Home or a vehicle: there is a page to return to.
                  if (ModalRoute.canPopOf(context) ?? false)
                    OwnerRoundButton(
                      icon: Icons.arrow_back_rounded,
                      label: l10n.owBack,
                      raised: true,
                      onPressed: () => context.pop(),
                    ),
                  DecoratedBox(
                    decoration: BoxDecoration(
                      borderRadius: BorderRadius.circular(24),
                      boxShadow: const [
                        BoxShadow(
                          color: Color(0x290A2E33),
                          blurRadius: 16,
                          offset: Offset(0, 4),
                        ),
                      ],
                    ),
                    child: OwnerButton(
                      label: l10n.owList,
                      icon: Icons.format_list_bulleted_rounded,
                      kind: OwnerButtonKind.white,
                      onPressed: () => context.go('/fleet'),
                    ),
                  ),
                  if (load == VehiclesLoad.ready)
                    OwnerRoundButton(
                      icon: Icons.search_rounded,
                      label: l10n.owFindVehicle,
                      raised: true,
                      onPressed: _find,
                    ),
                ],
              ),
            ),
            if (load == VehiclesLoad.ready)
              Positioned(
                top: _topHeight,
                left: 0,
                right: 0,
                bottom: 0,
                child: Align(
                  alignment: Alignment.bottomCenter,
                  child: SingleChildScrollView(
                    padding: const EdgeInsets.all(12),
                    child: KeyedSubtree(key: _cardKey, child: _bottom()),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }

  /// Rebuilt on every message, apart from the map.
  Widget _bottom() => Consumer(
        builder: (context, ref, _) {
          WidgetsBinding.instance.addPostFrameCallback(_measureCard);
          final l10n = context.l10n;
          ref.watch(fleetClockProvider);
          final hub = ref.watch(ownerFleetProvider).valueOrNull;
          final v = hub?.locations.where((v) => v.vehicleId == _id).firstOrNull;
          return Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            mainAxisSize: MainAxisSize.min,
            spacing: 8,
            children: [
              if (hub?.loadError != null)
                OwnerNotice(
                  text: l10n.owCouldNotCheck(l10n.owSourceVehicles),
                  action: l10n.owTryAgain,
                  onAction: _refresh,
                ),
              if (v != null)
                _VehicleOnMap(vehicle: v)
              else if (_id != null)
                OwnerNotice(text: l10n.owVehicleGone),
            ],
          );
        },
      );
}

class _VehicleOnMap extends ConsumerWidget {
  const _VehicleOnMap({required this.vehicle});

  final FleetVehicleLocation vehicle;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = context.l10n;
    final v = vehicle;
    void open() => unawaited(context.push('/fleet/vehicles/${v.vehicleId}'));
    return OwnerCard(
      onTap: open,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          VehicleLines(
            // On a small phone the map needs the room, and shows the place.
            withPlace: !ownerTight(context) || !v.hasMapCoords,
            vehicle: v,
            words: VehicleWords.of(l10n, v),
            withCompany: watchAllCompanies(ref),
          ),
          if (!v.hasMapCoords)
            Text(l10n.owNotOnMap, style: OwnerText.sub(context)),
          const SizedBox(height: 10),
          OwnerButtonBar(
            buttons: [
              OwnerButton(label: l10n.owOpen, onPressed: open),
              if (telUri(v.driverPhone) != null)
                OwnerButton(
                  label: l10n.owCall,
                  icon: Icons.call_rounded,
                  kind: OwnerButtonKind.outline,
                  onPressed: () => ownerCall(context, v.driverPhone),
                ),
            ],
          ),
        ],
      ),
    );
  }
}

/// Search and pick one vehicle; pops with its id.
class _FindVehicle extends ConsumerStatefulWidget {
  const _FindVehicle({required this.vehicles});

  final List<FleetVehicleLocation> vehicles;

  @override
  ConsumerState<_FindVehicle> createState() => _FindVehicleState();
}

class _FindVehicleState extends ConsumerState<_FindVehicle> {
  /// The sheet builds all its rows at once, too slow for hundreds of them.
  static const _most = 30;

  String _search = '';

  @override
  Widget build(BuildContext context) {
    final l10n = context.l10n;
    final found = [
      for (final v in widget.vehicles)
        if (matchesFleetSearch(v, _search)) v,
    ];
    final shown = found.take(_most).toList();
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      spacing: 12,
      children: [
        OwnerSearchField(
          hint: l10n.owPlateOrDriver,
          onChanged: (q) => setState(() => _search = q),
        ),
        if (shown.isEmpty)
          OwnerEmpty(text: l10n.owNoVehicleHere)
        else
          OwnerSection(
            children: [
              for (final (i, v) in shown.indexed)
                _row(l10n, v, last: i == shown.length - 1),
            ],
          ),
        if (found.length > _most)
          Text(
            l10n.owMoreTypePlate(found.length - _most),
            style: OwnerText.sub(context),
          ),
      ],
    );
  }

  Widget _row(
    AppLocalizations l10n,
    FleetVehicleLocation v, {
    required bool last,
  }) {
    final words = VehicleWords.of(l10n, v);
    return OwnerRow(
      leading: OwnerWell(icon: words.icon, tone: words.tone),
      title: vehiclePlate(v),
      sub: vehicleWho(l10n, v, withCompany: watchAllCompanies(ref)),
      value: words.state,
      valueTone: words.tone,
      last: last,
      onTap: () => Navigator.of(context).pop(v.vehicleId),
    );
  }
}
