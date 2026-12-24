import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';
import 'zone_editor_parts.dart';
import 'zone_view_parts.dart';

/// Every zone on one map, with its name and how many vehicles are inside.
class ZonesMap extends StatefulWidget {
  const ZonesMap({
    super.key,
    required this.shapes,
    required this.insideOf,
    required this.onBack,
    required this.onOpen,
  });

  /// At least one.
  final List<ZoneShape> shapes;

  /// Vehicles inside a zone now; null when it is off or not known.
  final int? Function(ZoneShape) insideOf;
  final VoidCallback onBack;
  final ValueChanged<ZoneShape> onOpen;

  @override
  State<ZonesMap> createState() => _ZonesMapState();
}

class _ZonesMapState extends State<ZonesMap> {
  int? _selectedId;

  /// The card at the bottom, measured; this is its usual height.
  double _cardHeight = 92;

  ZoneShape get _selected => widget.shapes.firstWhere(
        (s) => s.zone.id == _selectedId,
        orElse: () => widget.shapes.first,
      );

  @override
  Widget build(BuildContext context) {
    final selected = _selected;
    final top = MediaQuery.paddingOf(context).top;
    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.dark, // the map is light in every theme
      child: Stack(
        children: [
          ZoneMap(
            shapes: widget.shapes,
            selectedId: selected.zone.id,
            covered: EdgeInsets.only(top: top + 68, bottom: _cardHeight + 28),
            margin: const Size(32, 56),
            onZone: (z) => setState(() => _selectedId = z.id),
            onMap: (size, spot) => _names(size, spot, selected),
          ),
          PositionedDirectional(
            start: 16,
            top: top + 12,
            child: ZoneBackButton(onPressed: widget.onBack),
          ),
          Positioned(
            left: 16,
            right: 16,
            bottom: 16,
            child: MeasureHeight(
              onHeight: (h) {
                if (mounted) setState(() => _cardHeight = h);
              },
              child: _card(selected),
            ),
          ),
        ],
      ),
    );
  }

  /// A name above each zone. Where names would cover each other only the first
  /// shows; the others appear when the map is zoomed in.
  List<Widget> _names(Size size, MapSpot spot, ZoneShape selected) {
    final screen = Offset.zero & size;
    final taken = <Rect>[];
    final names = <Widget>[];
    for (final s in [
      selected,
      ...widget.shapes.where((s) => s != selected),
    ]) {
      final area = s.area;
      if (area == null) continue;
      final tip = spot(LatLng(area.north, (area.west + area.east) / 2));
      if (!screen.contains(tip)) continue;
      final label = _ZoneName(
        name: s.zone.name,
        count: _count(s),
        filled: (widget.insideOf(s) ?? 0) > 0,
        selected: s == selected,
        onTap: () => setState(() => _selectedId = s.zone.id),
      );
      final width = label.widthIn(context);
      final place = Rect.fromLTWH(
        // Near the side of the screen the name moves in, to stay readable.
        (tip.dx - width / 2).clamp(8, math.max(size.width - width - 8, 8)),
        tip.dy - _ZoneName.height - 6,
        width,
        _ZoneName.height,
      );
      if (taken.any(place.overlaps)) continue;
      taken.add(place);
      names.add(Positioned.fromRect(rect: place, child: label));
    }
    return names;
  }

  String _count(ZoneShape s) => s.zone.isActive
      ? '${widget.insideOf(s) ?? '–'}'
      : context.l10n.zoneOffWord;

  Widget _card(ZoneShape s) {
    final p = context.sg;
    final inside = widget.insideOf(s);
    final big = zoneBigText(context);
    return Material(
      color: p.card,
      elevation: 8,
      shadowColor: const Color(0x660A2E33),
      borderRadius: BorderRadius.circular(24),
      clipBehavior: Clip.antiAlias,
      child: Semantics(
        button: true,
        child: InkWell(
          onTap: () => widget.onOpen(s),
          child: Padding(
            padding: const EdgeInsets.all(14),
            child: Row(
              children: [
                if (!big) ...[
                  ZoneTile(s),
                  const SizedBox(width: 14),
                ],
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        s.zone.name,
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          fontSize: 18,
                          height: 1.35,
                          fontWeight: FontWeight.w700,
                          color: p.textPrimary,
                        ),
                      ),
                      const ZoneLineGap(),
                      Text(
                        inside == null
                            ? zoneAlertsLine(context.l10n, s.zone)
                            : context.l10n.zoneInsideCount(inside),
                        style: TextStyle(
                          fontSize: 14,
                          height: 1.45,
                          color: p.textSecondary,
                        ),
                      ),
                    ],
                  ),
                ),
                const SizedBox(width: 12),
                if (big)
                  Icon(Icons.arrow_forward_rounded, color: p.heroWash)
                else
                  Container(
                    constraints: const BoxConstraints(minHeight: 44),
                    padding: const EdgeInsets.symmetric(horizontal: 16),
                    decoration: BoxDecoration(
                      color: AppColors.primary,
                      borderRadius: BorderRadius.circular(22),
                    ),
                    alignment: Alignment.center,
                    child: Text(
                      context.l10n.zoneOpen,
                      style: const TextStyle(
                        fontSize: 15,
                        fontWeight: FontWeight.w700,
                        color: Colors.white,
                      ),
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

class _ZoneName extends StatelessWidget {
  const _ZoneName({
    required this.name,
    required this.count,
    required this.filled,
    required this.selected,
    required this.onTap,
  });

  static const height = 44.0;
  // The spacing is set, or the theme's would make the text wider than measured.
  static const _nameStyle = TextStyle(
    fontFamily: 'PlusJakartaSans',
    fontSize: 13,
    letterSpacing: 0,
    fontWeight: FontWeight.w700,
  );
  static const _countStyle = TextStyle(
    fontFamily: 'PlusJakartaSans',
    fontSize: 13,
    letterSpacing: 0,
    fontWeight: FontWeight.w800,
    color: AppColors.navy,
  );

  final String name;
  final String count;

  /// Vehicles are inside.
  final bool filled;
  final bool selected;
  final VoidCallback onTap;

  /// The label has one height, so its text only grows a little.
  static TextScaler _scaler(BuildContext context) =>
      MediaQuery.textScalerOf(context).clamp(maxScaleFactor: 1.3);

  double widthIn(BuildContext context) {
    // Measured the way the texts are drawn: theme, language and all.
    final theme = Theme.of(context).textTheme.bodyMedium ?? const TextStyle();
    double wide(String text, TextStyle style) {
      final painter = TextPainter(
        text: TextSpan(text: text, style: theme.merge(style)),
        textDirection: Directionality.of(context),
        locale: Localizations.maybeLocaleOf(context),
        textScaler: _scaler(context),
        maxLines: 1,
      )..layout();
      final width = painter.width;
      painter.dispose();
      return width.ceilToDouble() + 1;
    }

    return math.min(wide(name, _nameStyle), 160) +
        math.max(wide(count, _countStyle) + 14, 26) +
        30;
  }

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final scaler = _scaler(context);
    return Semantics(
      button: true,
      selected: selected,
      child: Material(
        color: selected ? AppColors.primary : p.card,
        elevation: 4,
        shadowColor: const Color(0x660A2E33),
        shape: StadiumBorder(
          side: selected
              ? const BorderSide(color: Colors.white, width: 2)
              : BorderSide.none,
        ),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsetsDirectional.fromSTEB(14, 0, 8, 0),
            child: Row(
              children: [
                Expanded(
                  child: Text(
                    name,
                    maxLines: 1,
                    softWrap: false,
                    overflow: TextOverflow.ellipsis,
                    textScaler: scaler,
                    style: _nameStyle.copyWith(
                      color: selected ? Colors.white : p.textPrimary,
                    ),
                  ),
                ),
                const SizedBox(width: 8),
                Container(
                  constraints: const BoxConstraints(minWidth: 26),
                  height: 26,
                  padding: const EdgeInsets.symmetric(horizontal: 7),
                  alignment: Alignment.center,
                  decoration: BoxDecoration(
                    color: filled ? AppColors.accent : const Color(0xFFE3EBEB),
                    borderRadius: BorderRadius.circular(13),
                  ),
                  child: Text(count, textScaler: scaler, style: _countStyle),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
