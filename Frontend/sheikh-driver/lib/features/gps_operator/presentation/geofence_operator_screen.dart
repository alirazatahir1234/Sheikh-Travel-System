import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../ai/presentation/widgets/ai_assistant_fab.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/platform_company_filter.dart';
import '../data/geofence_api.dart';
import '../domain/geofence_models.dart';
import 'geofence_editor_screen.dart';
import 'zone_details_screen.dart';
import 'zone_editor_parts.dart';
import 'zone_view_parts.dart';
import 'zones_map.dart';

/// "My zones": every zone with how many vehicles are inside, as a list or on
/// one map.
class GeofenceOperatorScreen extends ConsumerStatefulWidget {
  const GeofenceOperatorScreen({super.key});

  @override
  ConsumerState<GeofenceOperatorScreen> createState() =>
      _GeofenceOperatorScreenState();
}

class _GeofenceOperatorScreenState
    extends ConsumerState<GeofenceOperatorScreen> {
  /// Null until the zones have loaded once.
  List<ZoneShape>? _zones;

  /// Who is inside which zone; null when the server did not say.
  Map<int, List<GeofenceVehicleState>>? _inside;
  String? _error;
  String? _disabledMessage;

  /// Set while the map shows: the phone's back button then goes to the list.
  /// This is the only page above the bottom menu, so the router asks it only
  /// when there is such an entry, and Android only when a PopScope says no.
  LocalHistoryEntry? _onMap;
  final _search = TextEditingController();
  late final StateController<bool> _assistantHidden =
      ref.read(aiFabSuppressedProvider.notifier);

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    // The assistant button would lie on "Add a zone" and "Open".
    _hideAssistant(ModalRoute.isCurrentOf(context) ?? true);
  }

  @override
  void deactivate() {
    _hideAssistant(false);
    super.deactivate();
  }

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  /// Later, since a provider must not change while the screen is being built.
  void _hideAssistant(bool hide) {
    final hidden = _assistantHidden;
    unawaited(Future.microtask(() {
      if (hidden.mounted) hidden.state = hide;
    }));
  }

  Future<void> _load() async {
    final api = ref.read(geofenceApiProvider);
    if (_error != null || _disabledMessage != null) {
      setState(() => _error = _disabledMessage = null);
    }
    // The zones are worth showing without the counts.
    final later = api
        .states()
        .then<List<GeofenceVehicleState>?>((s) => s)
        .catchError((Object _) => null);
    try {
      final zones = await api.list();
      final states = await later;
      if (!mounted) return;
      setState(() {
        _zones = [for (final z in zones) ZoneShape(z)];
        _inside = states == null ? null : {};
        for (final s in states ?? const <GeofenceVehicleState>[]) {
          if (s.isInside) (_inside![s.geofenceId] ??= []).add(s);
        }
      });
      if (zones.isEmpty) _showList();
    } on GeofencingDisabledException catch (e) {
      if (!mounted) return;
      setState(() => _disabledMessage = e.message);
      _showList();
    } catch (e) {
      if (!mounted) return;
      if (_zones == null) {
        setState(() => _error = ErrorHandler.message(e));
      } else {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e))),
        );
      }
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

  Widget _addButton(String label) => _allCompaniesMode
      ? ZoneMainButton(
          label: context.l10n.geofencePickCompanyFirst,
          onPressed: null,
        )
      : ZoneMainButton(label: label, onPressed: _addZone);

  /// Vehicles inside [s] now; null when it is off or not known.
  int? _insideOf(ZoneShape s) => !s.zone.isActive || _inside == null
      ? null
      : _inside![s.zone.id]?.length ?? 0;

  bool _matches(ZoneShape s, String query) => [
        s.zone.name,
        s.zone.category,
        s.zone.description,
        if (_insideOf(s) != null)
          for (final v in _inside![s.zone.id] ?? const <GeofenceVehicleState>[])
            v.vehicleLabel,
      ].any((text) => text != null && text.toLowerCase().contains(query));

  void _showMap() {
    FocusScope.of(context).unfocus();
    final onMap = LocalHistoryEntry(
      onRemove: () {
        if (mounted) setState(() => _onMap = null);
      },
    );
    ModalRoute.of(context)?.addLocalHistoryEntry(onMap);
    setState(() => _onMap = onMap);
  }

  void _showList() => _onMap?.remove();

  Future<void> _addZone() async {
    // Over the bottom menu and the assistant button: the map needs the room.
    final saved = await Navigator.of(context, rootNavigator: true).push<bool>(
      MaterialPageRoute(builder: (_) => const GeofenceEditorScreen()),
    );
    if (saved == true) unawaited(_load());
  }

  Future<void> _open(ZoneShape s) async {
    FocusScope.of(context).unfocus();
    final page = MaterialPageRoute<void>(
      builder: (_) => ZoneDetailsScreen(
        zone: s.zone,
        canManage: _canManage,
        onChanged: _load,
      ),
    );
    await Navigator.of(context, rootNavigator: true).push(page);
    // Vehicles came and went in the meantime.
    if (mounted) unawaited(_load());
    // Once gone, the page has told Android that there is nothing to go back
    // to; from the map there is.
    await page.completed;
    await WidgetsBinding.instance.endOfFrame;
    if (mounted && _onMap != null) {
      const NavigationNotification(canHandlePop: true).dispatch(context);
    }
  }

  @override
  Widget build(BuildContext context) {
    // Keeps the vehicles loaded for the zone screens.
    ref.listen(fleetHubProvider, (_, __) {});
    final zones = _zones;
    return PopScope(
      canPop: _onMap == null,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) _showList();
      },
      child: Scaffold(
        backgroundColor: context.sg.surface,
        body: _onMap != null && zones != null
            ? ZonesMap(
                shapes: zones,
                insideOf: _insideOf,
                onBack: _showList,
                onOpen: _open,
              )
            : AnnotatedRegion<SystemUiOverlayStyle>(
                value: Theme.of(context).brightness == Brightness.dark
                    ? SystemUiOverlayStyle.light
                    : SystemUiOverlayStyle.dark,
                child: SafeArea(
                  bottom: false,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      _header(zones ?? const []),
                      Expanded(child: _body(zones)),
                    ],
                  ),
                ),
              ),
      ),
    );
  }

  Widget _header(List<ZoneShape> zones) {
    final p = context.sg;
    final l10n = context.l10n;
    final show = zones.isNotEmpty && _disabledMessage == null;
    // A vehicle can be inside two zones at once.
    final inside = {
      for (final z in zones)
        if (_insideOf(z) != null)
          for (final v in _inside![z.zone.id] ?? const <GeofenceVehicleState>[])
            v.vehicleId,
    }.length;
    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 16, 20, 0),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              if (Navigator.of(context).canPop())
                IconButton(
                  // The arrow lines up with the text below it.
                  padding: const EdgeInsetsDirectional.only(end: 16),
                  alignment: AlignmentDirectional.centerStart,
                  tooltip: l10n.back,
                  onPressed: () => Navigator.of(context).maybePop(),
                  icon: Icon(Icons.arrow_back_rounded, color: p.textPrimary),
                ),
              Expanded(
                child: Semantics(
                  header: true,
                  child: Text(
                    l10n.zonesTitle,
                    style: TextStyle(
                      fontSize: 28,
                      height: 1.25,
                      fontWeight: FontWeight.w800,
                      color: p.textPrimary,
                    ),
                  ),
                ),
              ),
              if (show) ...[
                const SizedBox(width: 12),
                ZonePillButton(
                  icon: Icons.map_outlined,
                  label: l10n.map,
                  onPressed: _showMap,
                ),
              ],
            ],
          ),
          if (show)
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Text(
                _inside == null
                    ? l10n.zonesCount(zones.length)
                    : l10n.zonesSummary(
                        l10n.zonesCount(zones.length),
                        l10n.zonesInside(inside),
                      ),
                style: TextStyle(
                  fontSize: 15,
                  height: 1.4,
                  color: p.textSecondary,
                ),
              ),
            ),
        ],
      ),
    );
  }

  Widget _body(List<ZoneShape>? zones) {
    if (_disabledMessage != null) {
      return SgEmptyState(
        icon: Icons.lock_outline_rounded,
        title: context.l10n.geofencingAddOnNotEnabled,
        subtitle: _disabledMessage,
        actionLabel: context.l10n.checkAgain,
        onAction: _load,
      );
    }
    if (_error != null) return SgErrorView(message: _error!, onRetry: _load);
    if (zones == null) return const Center(child: SgBrandLoader());
    if (zones.isEmpty) return _noZones();

    final query = _search.text.trim().toLowerCase();
    final found = [
      for (final z in zones)
        if (query.isEmpty || _matches(z, query)) z,
    ];
    return Stack(
      children: [
        Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 14, 20, 4),
              child: _searchField(),
            ),
            Expanded(
              child: RefreshIndicator(
                onRefresh: _load,
                child: ListView.separated(
                  physics: const AlwaysScrollableScrollPhysics(),
                  keyboardDismissBehavior:
                      ScrollViewKeyboardDismissBehavior.onDrag,
                  padding:
                      EdgeInsets.fromLTRB(20, 12, 20, _canManage ? 104 : 24),
                  itemCount: found.isEmpty ? 1 : found.length,
                  separatorBuilder: (_, __) => const SizedBox(height: 12),
                  itemBuilder: (_, i) =>
                      found.isEmpty ? _nothingFound() : _zoneCard(found[i]),
                ),
              ),
            ),
          ],
        ),
        if (_canManage)
          Positioned(
            left: 20,
            right: 20,
            bottom: 16,
            child: DecoratedBox(
              decoration: BoxDecoration(
                borderRadius: BorderRadius.circular(18),
                boxShadow: const [
                  BoxShadow(
                    color: Color(0x470A2E33),
                    blurRadius: 24,
                    offset: Offset(0, 8),
                  ),
                ],
              ),
              child: _addButton(context.l10n.zonesAdd),
            ),
          ),
      ],
    );
  }

  Widget _searchField() {
    final p = context.sg;
    OutlineInputBorder edge(Color color, double width) => OutlineInputBorder(
          borderRadius: BorderRadius.circular(18),
          borderSide: BorderSide(color: color, width: width),
        );
    return TextField(
      controller: _search,
      textInputAction: TextInputAction.search,
      onChanged: (_) => setState(() {}),
      decoration: InputDecoration(
        fillColor: p.card,
        hintText: context.l10n.zonesFind,
        prefixIcon: Icon(Icons.search_rounded, color: p.heroWash),
        border: edge(p.border, 1),
        enabledBorder: edge(p.border, 1),
        focusedBorder: edge(p.heroWash, 1.6),
        suffixIcon: _search.text.isEmpty
            ? null
            : IconButton(
                tooltip: context.l10n.clear,
                icon: const Icon(Icons.close_rounded),
                onPressed: () => setState(_search.clear),
              ),
      ),
    );
  }

  Widget _nothingFound() => Padding(
        padding: const EdgeInsets.symmetric(horizontal: 4, vertical: 12),
        child: Text(
          context.l10n.zonesNothing,
          style: TextStyle(
            fontSize: 16,
            height: 1.5,
            color: context.sg.textSecondary,
          ),
        ),
      );

  Widget _zoneCard(ZoneShape s) {
    final p = context.sg;
    final l10n = context.l10n;
    final inside = _insideOf(s);
    final countInk = (inside ?? 0) > 0 ? p.heroWash : p.textMuted;
    return DecoratedBox(
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(22),
        boxShadow: const [
          BoxShadow(
            color: Color(0x0F0A2E33),
            blurRadius: 12,
            offset: Offset(0, 2),
          ),
        ],
      ),
      child: Material(
        color: p.card,
        borderRadius: BorderRadius.circular(22),
        clipBehavior: Clip.antiAlias,
        child: Semantics(
          button: true,
          child: InkWell(
            onTap: () => _open(s),
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Row(
                children: [
                  if (!zoneBigText(context)) ...[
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
                            fontSize: 17,
                            height: 1.35,
                            fontWeight: FontWeight.w700,
                            color: p.textPrimary,
                          ),
                        ),
                        const ZoneLineGap(),
                        Text(
                          zoneAlertsLine(l10n, s.zone),
                          style: TextStyle(
                            fontSize: 14,
                            height: 1.45,
                            color: p.textSecondary,
                          ),
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(width: 8),
                  ConstrainedBox(
                    constraints: const BoxConstraints(minWidth: 58),
                    child: Column(
                      children: [
                        Text(
                          '${inside ?? '–'}',
                          style: TextStyle(
                            fontSize: 20,
                            height: 1.2,
                            fontWeight: FontWeight.w800,
                            color: countInk,
                          ),
                        ),
                        Text(
                          s.zone.isActive
                              ? l10n.zoneInsideWord
                              : l10n.zoneOffWord,
                          style: TextStyle(
                            fontSize: 12,
                            height: 1.35,
                            fontWeight: FontWeight.w600,
                            color: countInk,
                          ),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }

  Widget _noZones() {
    final p = context.sg;
    return LayoutBuilder(
      builder: (context, box) => RefreshIndicator(
        onRefresh: _load,
        child: SingleChildScrollView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.fromLTRB(20, 16, 20, 16),
          child: ConstrainedBox(
            constraints: BoxConstraints(minHeight: box.maxHeight - 32),
            child: Column(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                const SizedBox.shrink(),
                Column(
                  children: [
                    CustomPaint(
                      size: const Size(260, 190),
                      painter: _RoadPainter(p.card),
                    ),
                    const SizedBox(height: 24),
                    Text(
                      context.l10n.zonesNone,
                      textAlign: TextAlign.center,
                      style: TextStyle(
                        fontSize: 22,
                        height: 1.3,
                        fontWeight: FontWeight.w800,
                        color: p.textPrimary,
                      ),
                    ),
                    const SizedBox(height: 12),
                    ConstrainedBox(
                      constraints: const BoxConstraints(maxWidth: 300),
                      child: Text(
                        _canManage
                            ? context.l10n.zonesNoneHint
                            : context.l10n.zonesNoneAskAdmin,
                        textAlign: TextAlign.center,
                        style: TextStyle(
                          fontSize: 16,
                          height: 1.5,
                          color: p.textSecondary,
                        ),
                      ),
                    ),
                    const SizedBox(height: 24),
                  ],
                ),
                if (_canManage)
                  _addButton(context.l10n.zonesAddFirst)
                else
                  const SizedBox.shrink(),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// A car on a road that runs through a zone.
class _RoadPainter extends CustomPainter {
  const _RoadPainter(this.road);

  final Color road;

  @override
  void paint(Canvas canvas, Size size) {
    const zone = Offset(150, 95), car = Offset(108, 95);
    final line = Paint()
      ..style = PaintingStyle.stroke
      ..strokeCap = StrokeCap.round;
    canvas
      ..drawCircle(
        zone,
        84,
        Paint()..color = AppColors.accent.withValues(alpha: 0.24),
      )
      ..drawCircle(
        zone,
        84,
        line
          ..color = AppColors.primary
          ..strokeWidth = 3,
      )
      ..drawLine(
        const Offset(6, 95),
        const Offset(238, 95),
        line
          ..color = road
          ..strokeWidth = 26,
      );
    line
      ..color = AppColors.textMuted.withValues(alpha: 0.4)
      ..strokeWidth = 3;
    for (final x in const [14.0, 30.0, 46.0, 178.0, 194.0, 210.0, 226.0]) {
      canvas.drawLine(Offset(x, 95), Offset(x + 7, 95), line);
    }
    canvas
      ..drawCircle(car, 33, Paint()..color = Colors.white)
      ..drawCircle(car, 29, Paint()..color = AppColors.primary);
    const icon = Icons.directions_car_filled_rounded;
    final glyph = TextPainter(
      text: TextSpan(
        text: String.fromCharCode(icon.codePoint),
        style: TextStyle(
          fontFamily: icon.fontFamily,
          package: icon.fontPackage,
          fontSize: 32,
          color: Colors.white,
        ),
      ),
      textDirection: TextDirection.ltr,
    )..layout();
    glyph
      ..paint(canvas, car - glyph.size.center(Offset.zero))
      ..dispose();
  }

  @override
  bool shouldRepaint(_RoadPainter old) => old.road != road;
}
