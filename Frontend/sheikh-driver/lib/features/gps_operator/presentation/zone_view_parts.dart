import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/presentation/widgets/geofence_distance.dart';
import '../domain/map_view_math.dart';
import '../domain/place_suggestion.dart';
import 'zone_editor_parts.dart';

/// A zone with its outline read once, not on every move of the map.
class ZoneShape {
  ZoneShape(this.zone)
      : corners = zone.isCircle
            ? const []
            : [
                for (final p in parseGeofenceRing(zone.geoJson))
                  LatLng(p.lat, p.lng),
              ],
        line = zone.isCorridor
            ? [
                for (final p in parseGeofenceLine(zone.geoJson))
                  LatLng(p.lat, p.lng),
              ]
            : const [];

  final GpsGeofenceItem zone;

  /// Empty for a circle and for a corridor.
  final List<LatLng> corners;

  /// The middle line of a corridor; empty for the other shapes.
  final List<LatLng> line;

  /// The box around the zone; null when its shape cannot be drawn.
  late final PlaceBounds? area = zone.isCircle
      ? zone.radiusMeters <= 0
          ? null
          : circleBounds(zone.centerLat, zone.centerLng, zone.radiusMeters)
      : zone.isCorridor
          ? _corridorArea()
          : corners.length < 3
              ? null
              : boundsOf(corners);

  /// The box around the line and half the width on each side of it.
  PlaceBounds? _corridorArea() {
    if (line.length < 2) return null;
    final reach = (zone.corridorWidthMeters ?? 0) / 2;
    final around = [
      for (final p in line) circleBounds(p.latitude, p.longitude, reach),
    ];
    return boundsOf([
      for (final b in around) ...[
        LatLng(b.south, b.west),
        LatLng(b.north, b.east),
      ],
    ]);
  }
}

/// "Alerts: in and out", or that the zone is off.
String zoneAlertsLine(AppLocalizations l10n, GpsGeofenceItem zone) =>
    !zone.isActive
        ? l10n.zoneTurnedOff
        : switch ((zone.alertOnEnter, zone.alertOnExit)) {
            (true, true) => l10n.zoneAlertsBoth,
            (true, false) => l10n.zoneAlertsIn,
            (false, true) => l10n.zoneAlertsOut,
            (false, false) => l10n.zoneAlertsNone,
          };

/// The phone's text is so big that words need the room of the pictures.
bool zoneBigText(BuildContext context) =>
    MediaQuery.textScalerOf(context).scale(10) > 13;

/// Between a name and the line under it. Urdu letters stand taller than their
/// line and would touch the name.
class ZoneLineGap extends StatelessWidget {
  const ZoneLineGap({super.key});

  @override
  Widget build(BuildContext context) => SizedBox(
        height: Directionality.of(context) == TextDirection.rtl ? 7 : 3,
      );
}

/// The zone's own outline on a small square.
class ZoneTile extends StatelessWidget {
  const ZoneTile(this.shape, {super.key});

  final ZoneShape shape;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final on = shape.zone.isActive;
    return Container(
      width: 64,
      height: 64,
      decoration: BoxDecoration(
        color: on ? p.chipBg : p.surface,
        borderRadius: BorderRadius.circular(18),
      ),
      child: CustomPaint(
        painter: _OutlinePainter(
          corners: shape.corners,
          line: shape.line,
          ink: on ? p.heroWash : p.textMuted.withValues(alpha: 0.7),
          fill: on
              ? AppColors.accent.withValues(alpha: 0.3)
              : p.textMuted.withValues(alpha: 0.12),
        ),
      ),
    );
  }
}

class _OutlinePainter extends CustomPainter {
  const _OutlinePainter({
    required this.corners,
    required this.line,
    required this.ink,
    required this.fill,
  });

  final List<LatLng> corners;
  final List<LatLng> line;
  final Color ink;
  final Color fill;

  @override
  void paint(Canvas canvas, Size size) {
    final middle = size.center(Offset.zero);
    final path = Path();
    final corridor = line.length >= 2;
    final outline = corridor ? line : corners;
    if (!corridor && corners.length < 3) {
      path.addOval(Rect.fromCircle(center: middle, radius: 18));
    } else {
      final from = CameraPosition(target: outline.first);
      final points = [for (final c in outline) mapOffsetOf(c, from)];
      final xs = points.map((p) => p.dx), ys = points.map((p) => p.dy);
      final box = Rect.fromLTRB(
        xs.reduce(math.min),
        ys.reduce(math.min),
        xs.reduce(math.max),
        ys.reduce(math.max),
      );
      final scale = 38 / math.max(box.longestSide, 1e-12);
      path.addPolygon(
        [for (final p in points) middle + (p - box.center) * scale],
        !corridor,
      );
    }
    canvas
      ..drawPath(
        path,
        corridor
            ? (Paint()
              ..color = fill
              ..style = PaintingStyle.stroke
              ..strokeCap = StrokeCap.round
              ..strokeJoin = StrokeJoin.round
              ..strokeWidth = 14)
            : (Paint()..color = fill),
      )
      ..drawPath(
        path,
        Paint()
          ..color = ink
          ..style = PaintingStyle.stroke
          ..strokeJoin = StrokeJoin.round
          ..strokeWidth = 2.5,
      );
  }

  @override
  bool shouldRepaint(_OutlinePainter old) =>
      old.corners != corners ||
      old.line != line ||
      old.ink != ink || old.fill != fill;
}

/// White round button with an arrow, at the top of a map.
class ZoneBackButton extends StatelessWidget {
  const ZoneBackButton({super.key, required this.onPressed});

  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) => ZoneFloating(
        child: IconButton(
          tooltip: context.l10n.back,
          onPressed: onPressed,
          icon: Icon(Icons.arrow_back_rounded, color: context.sg.textPrimary),
        ),
      );
}

/// White button with a picture and a word ("Map", "Change"); only the picture
/// when the text is big.
class ZonePillButton extends StatelessWidget {
  const ZonePillButton({
    super.key,
    required this.icon,
    required this.label,
    required this.onPressed,
  });

  final IconData icon;
  final String label;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    final ink = context.sg.heroWash;
    if (zoneBigText(context)) {
      return ZoneFloating(
        child: IconButton(
          tooltip: label,
          onPressed: onPressed,
          icon: Icon(icon, color: ink),
        ),
      );
    }
    return Semantics(
      button: true,
      child: ZoneFloating(
        onTap: onPressed,
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: 48),
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 18),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Icon(icon, size: 20, color: ink),
                const SizedBox(width: 8),
                Text(
                  label,
                  style: TextStyle(
                    fontSize: 15,
                    fontWeight: FontWeight.w700,
                    color: ink,
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Where a point of the earth is on the screen.
typedef MapSpot = Offset Function(LatLng point);

/// A flat map with north up that starts with every zone in view. [onMap] puts
/// widgets on it; they move with the map.
class ZoneMap extends StatefulWidget {
  const ZoneMap({
    super.key,
    required this.shapes,
    required this.covered,
    required this.margin,
    required this.onMap,
    this.selectedId,
    this.onZone,
  });

  final List<ZoneShape> shapes;

  /// What buttons and sheets cover at the edges.
  final EdgeInsets covered;

  /// Room kept free around the zones at the start.
  final Size margin;
  final List<Widget> Function(Size size, MapSpot spot) onMap;

  /// Drawn darker than the others.
  final int? selectedId;
  final ValueChanged<GpsGeofenceItem>? onZone;

  @override
  State<ZoneMap> createState() => _ZoneMapState();
}

class _ZoneMapState extends State<ZoneMap> {
  static const _lahore = CameraPosition(
    target: LatLng(31.5204, 74.3587),
    zoom: 11,
  );

  ValueNotifier<CameraPosition>? _camera;

  @override
  void dispose() {
    _camera?.dispose();
    super.dispose();
  }

  CameraPosition _everyZone(Size size) {
    final areas = [
      for (final s in widget.shapes)
        if (s.area case final a?) a,
    ];
    if (areas.isEmpty) return _lahore;
    final free = widget.covered.deflateSize(size);
    return cameraFor(
      boundsOf([
        for (final a in areas) ...[
          LatLng(a.south, a.west),
          LatLng(a.north, a.east),
        ],
      ]),
      Size(
        free.width - 2 * widget.margin.width,
        free.height - 2 * widget.margin.height,
      ),
    );
  }

  @override
  Widget build(BuildContext context) => LayoutBuilder(
        builder: (context, box) {
          final size = box.biggest;
          final camera = _camera ??= ValueNotifier(_everyZone(size));
          // The middle of the map is the middle of the part that is free.
          final middle = widget.covered.deflateRect(Offset.zero & size).center;
          return Stack(
            children: [
              _map(camera),
              Positioned.fill(
                child: ValueListenableBuilder(
                  valueListenable: camera,
                  builder: (_, position, __) => Stack(
                    children: widget.onMap(
                      size,
                      (point) => middle + mapOffsetOf(point, position),
                    ),
                  ),
                ),
              ),
            ],
          );
        },
      );

  Widget _map(ValueNotifier<CameraPosition> camera) {
    final circles = <Circle>{};
    final polygons = <Polygon>{};
    final polylines = <Polyline>{};
    for (final s in widget.shapes) {
      final z = s.zone;
      if (s.area == null) continue;
      final ink = z.isActive
          ? AppColors.primary
          : AppColors.textMuted.withValues(alpha: 0.7);
      final fill = !z.isActive
          ? AppColors.textMuted.withValues(alpha: 0.12)
          : AppColors.accent
              .withValues(alpha: z.id == widget.selectedId ? 0.42 : 0.24);
      final onTap = widget.onZone == null ? null : () => widget.onZone!(z);
      if (z.isCorridor) {
        polylines.addAll(
          geofenceCorridorPolylines(
            id: '${z.id}',
            line: s.line,
            color: ink,
            onTap: onTap,
          ),
        );
      } else if (z.isCircle) {
        circles.add(
          Circle(
            circleId: CircleId('${z.id}'),
            center: LatLng(z.centerLat, z.centerLng),
            radius: z.radiusMeters,
            fillColor: fill,
            strokeColor: ink,
            strokeWidth: 3,
            consumeTapEvents: onTap != null,
            onTap: onTap,
          ),
        );
      } else {
        polygons.add(
          Polygon(
            polygonId: PolygonId('${z.id}'),
            points: s.corners,
            fillColor: fill,
            strokeColor: ink,
            strokeWidth: 3,
            consumeTapEvents: onTap != null,
            onTap: onTap,
          ),
        );
      }
    }
    return GoogleMap(
      initialCameraPosition: camera.value,
      onMapCreated: (map) => unawaited(
        map
            .moveCamera(CameraUpdate.newCameraPosition(camera.value))
            .catchError((Object _) {}), // the map can be gone by now
      ),
      onCameraMove: (c) => camera.value = c,
      padding: widget.covered,
      // The widgets on it are placed for a flat map with north up.
      rotateGesturesEnabled: false,
      tiltGesturesEnabled: false,
      myLocationButtonEnabled: false,
      mapToolbarEnabled: false,
      zoomControlsEnabled: false,
      circles: circles,
      polygons: polygons,
      polylines: polylines,
    );
  }
}
