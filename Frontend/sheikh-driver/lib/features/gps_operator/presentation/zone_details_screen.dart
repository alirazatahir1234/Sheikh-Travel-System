import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/format/format.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../alerts/domain/gps_alert_models.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../data/geofence_api.dart';
import '../domain/geofence_models.dart';
import 'geofence_editor_screen.dart';
import 'zone_editor_parts.dart';
import 'zone_view_parts.dart';

enum _Tab { vehicles, activity }

/// One zone: where it is, who is inside now, and who came in and went out.
class ZoneDetailsScreen extends ConsumerStatefulWidget {
  const ZoneDetailsScreen({
    super.key,
    required this.zone,
    required this.canManage,
    required this.onChanged,
  });

  final GpsGeofenceItem zone;
  final bool canManage;

  /// The zone was changed or deleted.
  final VoidCallback onChanged;

  @override
  ConsumerState<ZoneDetailsScreen> createState() => _ZoneDetailsScreenState();
}

class _ZoneDetailsScreenState extends ConsumerState<ZoneDetailsScreen> {
  static const _sheetShare = 0.65;

  late ZoneShape _shape = ZoneShape(widget.zone);

  /// The zone was changed and has to be read again.
  bool _zoneIsOld = false;
  _Tab _tab = _Tab.vehicles;

  /// Null until loaded.
  List<GeofenceVehicleState>? _states;
  List<GeofenceAssignment> _assignments = const [];
  List<GpsAlertEvent> _events = const [];
  String? _error;

  GpsGeofenceItem get _zone => _shape.zone;

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  Future<void> _load() async {
    final api = ref.read(geofenceApiProvider);
    final id = _zone.id;
    if (_error != null) setState(() => _error = null);
    try {
      if (_zoneIsOld) {
        final zone = (await api.list()).where((z) => z.id == id).firstOrNull;
        if (!mounted) return;
        if (zone == null) {
          Navigator.of(context).pop();
          return;
        }
        setState(() {
          _shape = ZoneShape(zone);
          _zoneIsOld = false;
        });
      }
      final results = await Future.wait([
        api.states(geofenceId: id),
        api.assignments(id),
        api.events(id),
      ]);
      if (!mounted) return;
      setState(() {
        _states = results[0] as List<GeofenceVehicleState>;
        _assignments = results[1] as List<GeofenceAssignment>;
        _events = results[2] as List<GpsAlertEvent>;
      });
    } catch (e) {
      if (mounted) setState(() => _error = ErrorHandler.message(e));
    }
  }

  Future<void> _change() async {
    final saved = await Navigator.of(context).push<bool>(
      MaterialPageRoute(builder: (_) => GeofenceEditorScreen(existing: _zone)),
    );
    if (saved != true || !mounted) return;
    widget.onChanged();
    _zoneIsOld = true;
    unawaited(_load());
  }

  @override
  Widget build(BuildContext context) {
    final fleet = ref.watch(fleetHubProvider).valueOrNull?.locations ??
        const <FleetVehicleLocation>[];
    final media = MediaQuery.of(context);
    final height = media.size.height;
    final top = media.padding.top;
    // Pulled up, the sheet stops below the buttons.
    final most = 1 - (top + 72) / height;
    final share = math.min(_sheetShare, most);

    return Scaffold(
      backgroundColor: context.sg.surface,
      body: AnnotatedRegion<SystemUiOverlayStyle>(
        value: SystemUiOverlayStyle.dark, // the map is light in every theme
        child: Stack(
          children: [
            ZoneMap(
              key: ValueKey(_shape), // starts again when the zone changed
              shapes: [_shape],
              covered: EdgeInsets.only(top: top + 8, bottom: height * share),
              margin: const Size(24, 24),
              onMap: (_, spot) => _cars(fleet, spot),
            ),
            Positioned(
              left: 16,
              right: 16,
              top: top + 12,
              child: Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  ZoneBackButton(onPressed: () => Navigator.of(context).pop()),
                  if (widget.canManage)
                    ZonePillButton(
                      icon: Icons.edit_outlined,
                      label: context.l10n.zoneChange,
                      onPressed: _change,
                    ),
                ],
              ),
            ),
            DraggableScrollableSheet(
              initialChildSize: share,
              minChildSize: share,
              maxChildSize: most,
              builder: (_, scroll) => _sheet(scroll, fleet),
            ),
          ],
        ),
      ),
    );
  }

  /// The watched vehicles where they are now; the ones inside lie on top.
  List<Widget> _cars(List<FleetVehicleLocation> fleet, MapSpot spot) {
    if (!_zone.isActive) return const [];
    final inside = {
      for (final s in _states ?? const <GeofenceVehicleState>[])
        s.vehicleId: s.isInside,
    };
    const size = 34.0;
    return [
      for (final on in const [false, true])
        for (final v in fleet)
          if (v.hasMapCoords && inside[v.vehicleId] == on)
            Positioned.fromRect(
              rect: Rect.fromCircle(
                center: spot(LatLng(v.latitude!, v.longitude!)),
                radius: size / 2,
              ),
              child: IgnorePointer(
                child: Semantics(
                  label: v.registrationNumber,
                  child: DecoratedBox(
                    decoration: BoxDecoration(
                      shape: BoxShape.circle,
                      color: on ? AppColors.primary : const Color(0xFF5C7779),
                      border: Border.all(color: Colors.white, width: 3),
                    ),
                    child: const Icon(
                      Icons.directions_car_filled_rounded,
                      size: 18,
                      color: Colors.white,
                    ),
                  ),
                ),
              ),
            ),
    ];
  }

  Widget _sheet(ScrollController scroll, List<FleetVehicleLocation> fleet) {
    final p = context.sg;
    return Material(
      color: p.card,
      elevation: 12,
      shadowColor: const Color(0x660A2E33),
      borderRadius: const BorderRadius.vertical(top: Radius.circular(28)),
      clipBehavior: Clip.antiAlias,
      child: RefreshIndicator(
        onRefresh: _load,
        child: CustomScrollView(
          controller: scroll,
          physics: const AlwaysScrollableScrollPhysics(),
          slivers: [
            SliverPadding(
              padding: const EdgeInsets.fromLTRB(20, 24, 20, 0),
              sliver: SliverToBoxAdapter(child: _top()),
            ),
            SliverPadding(
              padding: EdgeInsets.fromLTRB(
                20,
                8,
                20,
                20 + MediaQuery.paddingOf(context).bottom,
              ),
              sliver: _rows(fleet),
            ),
          ],
        ),
      ),
    );
  }

  Widget _top() {
    final p = context.sg;
    final l10n = context.l10n;
    final about = [
      // "General" is what a zone without a type gets.
      if (_zone.category != 'General') _zone.category,
      _zone.description,
    ].whereType<String>().where((t) => t.trim().isNotEmpty).join(' · ');
    // Set on the web: all vehicles, branches, departments or drivers.
    final coverage =
        geofenceCoverageParts(_zone, l10n, includeVehicles: false).join(' · ');
    final states = _zone.isActive ? _states : null;
    final inside = states?.where((s) => s.isInside).length;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Semantics(
          header: true,
          child: Text(
            _zone.name,
            style: TextStyle(
              fontSize: 24,
              height: 1.25,
              fontWeight: FontWeight.w800,
              color: p.textPrimary,
            ),
          ),
        ),
        const ZoneLineGap(),
        Text(
          zoneAlertsLine(l10n, _zone),
          style: TextStyle(fontSize: 15, height: 1.4, color: p.textSecondary),
        ),
        if (coverage.isNotEmpty)
          Text(
            coverage,
            style: TextStyle(fontSize: 15, height: 1.4, color: p.textSecondary),
          ),
        if (about.isNotEmpty)
          Text(
            about,
            style: TextStyle(fontSize: 15, height: 1.4, color: p.textSecondary),
          ),
        const SizedBox(height: 16),
        IntrinsicHeight(
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Expanded(
                child:
                    _number(inside, l10n.zoneInsideNow, p.chipBg, p.heroWash),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: _number(
                  states == null ? null : states.length - inside!,
                  l10n.outside,
                  p.surface,
                  p.textSecondary,
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 16),
        ZoneTabs<_Tab>(
          value: _tab,
          tabs: [
            (value: _Tab.vehicles, label: l10n.vehicles, icon: null),
            (value: _Tab.activity, label: l10n.zoneInAndOut, icon: null),
          ],
          onChanged: (tab) => setState(() => _tab = tab),
        ),
      ],
    );
  }

  Widget _number(int? count, String label, Color back, Color ink) =>
      MergeSemantics(
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
          decoration: BoxDecoration(
            color: back,
            borderRadius: BorderRadius.circular(20),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                '${count ?? '–'}',
                style: TextStyle(
                  fontSize: 34,
                  height: 1.2,
                  fontWeight: FontWeight.w800,
                  color: context.sg.textPrimary,
                ),
              ),
              Text(
                label,
                style: TextStyle(
                  fontSize: 15,
                  height: 1.4,
                  fontWeight: FontWeight.w600,
                  color: ink,
                ),
              ),
            ],
          ),
        ),
      );

  Widget _rows(List<FleetVehicleLocation> fleet) {
    if (_error != null) {
      return SliverToBoxAdapter(
        child: SgErrorView(message: _error!, onRetry: _load),
      );
    }
    final states = _states;
    if (states == null) {
      return const SliverToBoxAdapter(
        child: Padding(
          padding: EdgeInsets.all(32),
          child: Center(child: SgBrandLoader()),
        ),
      );
    }
    final rows = switch (_tab) {
      _Tab.vehicles => _vehicleRows(states),
      _Tab.activity => _activityRows(states, fleet),
    };
    return SliverList.separated(
      itemCount: rows.length,
      separatorBuilder: (_, __) =>
          Divider(height: 1, color: context.sg.divider),
      itemBuilder: (_, i) => rows[i],
    );
  }

  List<Widget> _vehicleRows(List<GeofenceVehicleState> states) {
    final l10n = context.l10n;
    if (!_zone.isActive) return [_Note(l10n.zoneNotWatched)];
    final sorted = [...states]..sort((a, b) => a.isInside != b.isInside
        ? (a.isInside ? -1 : 1)
        : a.plate.compareTo(b.plate));
    final known = {for (final s in states) s.vehicleId};
    final rows = [
      for (final s in sorted) _stateRow(s),
      // Chosen for this zone, but they sent no position since.
      for (final a in _assignments)
        if (a.vehicleId != null && !known.contains(a.vehicleId))
          _Row(
            icon: Icons.directions_car_filled_outlined,
            title: a.registrationNumber ?? a.vehicleName ?? a.label,
            detail: l10n.zoneNoPosition,
          ),
      for (final a in _assignments)
        if (a.vehicleId == null)
          _Row(
            icon: a.branchName == null && a.departmentName == null
                ? Icons.person_outline_rounded
                : Icons.apartment_rounded,
            title: a.branchName ?? a.departmentName ?? a.label,
            detail: a.branchName != null
                ? l10n.zoneBranch
                : a.departmentName != null
                    ? l10n.department
                    : l10n.driver,
          ),
    ];
    if (rows.isNotEmpty) return rows;
    return [
      _Note(
        geofenceIsUnassigned(_zone)
            ? l10n.notAssignedToAnyVehicleBranch
            : l10n.zoneNoVehicles,
      ),
    ];
  }

  Widget _stateRow(GeofenceVehicleState s) {
    final l10n = context.l10n;
    final seen = s.lastPositionUtc;
    final now = DateTime.now().toUtc();
    final stale = seen == null || now.difference(seen) > geofenceStaleAfter;
    final time = _howLong(l10n, now.difference(s.sinceUtc ?? now));
    return _Row(
      icon: Icons.directions_car_filled_outlined,
      strong: s.isInside,
      title: s.plate,
      detail: seen == null
          ? l10n.zoneNoPosition
          : stale
              ? l10n.zoneLastSeen(formatRelativeTime(seen, l10n: l10n))
              : s.isInside
                  ? l10n.zoneInsideFor(time)
                  : l10n.zoneOutsideFor(time),
      warn: stale,
      tag: s.isInside ? l10n.inside : l10n.outside,
    );
  }

  List<Widget> _activityRows(
    List<GeofenceVehicleState> states,
    List<FleetVehicleLocation> fleet,
  ) {
    final l10n = context.l10n;
    if (_events.isEmpty) {
      return [
        _Note(
          _zone.alertOnEnter || _zone.alertOnExit
              ? l10n.zoneNoActivity
              : l10n.zoneNoActivityAlertsOff,
        ),
      ];
    }
    // The server sends the vehicle's name with an event, not its plate.
    final plates = {
      for (final v in fleet) v.vehicleId: v.registrationNumber,
      for (final s in states) s.vehicleId: s.plate,
    };
    final material = MaterialLocalizations.of(context);
    final clock24 = MediaQuery.alwaysUse24HourFormatOf(context);
    return [
      for (final e in _events)
        () {
          final cameIn = e.eventType.contains('enter');
          final who = plates[e.vehicleId] ??
              e.registrationNumber ??
              e.vehicleName ??
              l10n.vehicle(e.vehicleId);
          return _Row(
            icon: cameIn ? Icons.login_rounded : Icons.logout_rounded,
            strong: cameIn,
            title: cameIn ? l10n.zoneCameIn(who) : l10n.zoneWentOut(who),
            detail: formatRelativeTime(e.timestamp, l10n: l10n),
            tag: material.formatTimeOfDay(
              TimeOfDay.fromDateTime(e.timestamp.toLocal()),
              alwaysUse24HourFormat: clock24,
            ),
          );
        }(),
    ];
  }

  static String _howLong(AppLocalizations l10n, Duration time) =>
      time.inHours < 1
          ? l10n.zoneMinutes(math.max(time.inMinutes, 1))
          : time.inDays < 1
              ? l10n.zoneHours(time.inHours)
              : l10n.zoneDays(time.inDays);
}

/// A vehicle, or one coming in or going out.
class _Row extends StatelessWidget {
  const _Row({
    required this.icon,
    required this.title,
    required this.detail,
    this.strong = false,
    this.warn = false,
    this.tag,
  });

  final IconData icon;
  final String title;
  final String detail;

  /// Inside, or came in.
  final bool strong;

  /// [detail] says the position is old or missing.
  final bool warn;
  final String? tag;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final amber = Theme.of(context).brightness == Brightness.dark
        ? AppColors.warning
        : const Color(0xFF9A5B00);
    return MergeSemantics(
      child: ConstrainedBox(
        constraints: const BoxConstraints(minHeight: 66),
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 8),
          child: Row(
            children: [
              CircleAvatar(
                radius: 21,
                backgroundColor: strong ? AppColors.primary : p.surface,
                foregroundColor: strong ? Colors.white : p.textSecondary,
                child: Icon(icon, size: 20),
              ),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      title,
                      style: TextStyle(
                        fontSize: 16,
                        height: 1.35,
                        fontWeight: FontWeight.w700,
                        color: p.textPrimary,
                      ),
                    ),
                    const ZoneLineGap(),
                    Text(
                      detail,
                      style: TextStyle(
                        fontSize: 14,
                        height: 1.45,
                        color: warn ? amber : p.textSecondary,
                      ),
                    ),
                  ],
                ),
              ),
              if (tag != null) ...[
                const SizedBox(width: 10),
                Text(
                  tag!,
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                    color: strong ? p.heroWash : p.textMuted,
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _Note extends StatelessWidget {
  const _Note(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 20),
        child: Text(
          text,
          style: TextStyle(
            fontSize: 16,
            height: 1.5,
            color: context.sg.textSecondary,
          ),
        ),
      );
}
