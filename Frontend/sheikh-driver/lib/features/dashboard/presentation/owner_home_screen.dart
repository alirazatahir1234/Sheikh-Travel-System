import 'dart:async';
import 'dart:ui' as ui;

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../../core/constants/app_brand.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';
import '../../../shared/widgets/owner_ui.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../alerts/domain/owner_inbox.dart';
import '../../alerts/presentation/owner/inbox_words.dart';
import '../../alerts/presentation/owner_inbox_notifier.dart';
import '../../auth/data/auth_repository.dart';
import '../../auth/domain/auth_models.dart';
import '../../fleet/domain/fleet_models.dart';
import '../../fleet/domain/vehicle_group.dart';
import '../../fleet/presentation/fleet_hub_notifier.dart';
import '../../fleet/presentation/fleet_hub_screen.dart'
    show showCompanyFilterSheet;
import '../../fleet/presentation/owner/owner_fleet.dart';
import '../../fleet/presentation/owner/owner_map_screen.dart' show cameraForAll;
import '../../fleet/presentation/platform_company_filter.dart';

/// First tab of owners: what needs them, then where the vehicles are.
class OwnerHomeScreen extends ConsumerWidget {
  const OwnerHomeScreen({super.key});

  /// The rest is behind "See all".
  static const _shown = 3;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = context.l10n;
    final session = ref.watch(fleetSessionProvider);
    final inbox = ref.watch(ownerInboxProvider);
    final canGps = session?.hasPermission(FleetPermissions.gpsView) ?? false;

    Future<void> refresh() => Future.wait([
          ref.read(ownerInboxProvider.notifier).refresh(),
          if (canGps) ref.read(fleetHubProvider.notifier).refresh(),
        ]);

    // An SOS is shown while the rest is still being checked.
    final ready =
        !inbox.needsCompany && (!inbox.loading || inbox.cards.isNotEmpty);
    // Without GPS.View there is no Alerts tab for the rest of the cards.
    final cards =
        canGps ? inbox.cards.take(_shown).toList() : inbox.cards.toList();

    return OwnerPage(
      onRefresh: refresh,
      children: [
        _TopRow(session: session),
        if (inbox.loading && !ready)
          const Align(
            alignment: AlignmentDirectional.centerStart,
            child: SgSkeleton(height: 34, width: 220),
          ),
        if (inbox.needsCompany)
          OwnerNotice(
            text: l10n.owChooseCompany,
            tone: OwnerTone.good,
            icon: Icons.apartment_rounded,
            action: l10n.owPickCompany,
            onAction: () => showCompanyFilterSheet(context, ref),
          ),
        if (ready)
          Semantics(
            header: true,
            child: Text(
              cards.isNotEmpty
                  ? l10n.owNeedsYou(inbox.count, inbox.countLabel)
                  : inbox.allWell
                      ? l10n.owAllWell
                      : l10n.owNotAllChecked,
              style: OwnerText.hero(context),
            ),
          ),
        if (ready && inbox.failed.isNotEmpty)
          OwnerNotice(
            text: l10n.owCouldNotCheck(inboxSourceNames(l10n, inbox.failed)),
            action: l10n.owTryAgain,
            onAction: refresh,
          ),
        if (ready && cards.isNotEmpty)
          OwnerCard(
            padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 2),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                for (final (i, card) in cards.indexed)
                  _NeedRow(
                    card: card,
                    last: i == inbox.count - 1,
                    onTap: _opens(context, card, canGps: canGps),
                  ),
                if (inbox.count > cards.length)
                  _SeeAll(label: l10n.owSeeAll(inbox.countLabel)),
              ],
            ),
          ),
        if (canGps) const _Fleet(),
      ],
    );
  }

  static VoidCallback? _opens(
    BuildContext context,
    InboxCard card, {
    required bool canGps,
  }) {
    if (canGps) return () => context.go('/alerts');
    return switch (card.kind) {
      InboxKind.service => () => context.push('/fleet/maintenance'),
      InboxKind.papers => () => context.push('/documents'),
      _ => null,
    };
  }
}

/// Company name (a button for platform admins) and "Ask AI".
class _TopRow extends ConsumerWidget {
  const _TopRow({required this.session});

  final FleetSession? session;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final style = OwnerText.body(context).copyWith(fontWeight: FontWeight.w700);
    final Widget company;
    if (session?.canCrossTenantVehicles ?? false) {
      final chosen = ref.watch(platformCompanyFilterProvider);
      final names = ref.watch(adminCompaniesProvider).valueOrNull ?? const [];
      final name = chosen == null
          ? context.l10n.owAllCompanies
          : names.where((c) => c.id == chosen).firstOrNull?.name ??
              context.l10n.company3(chosen);
      company = Semantics(
        button: true,
        child: InkWell(
          onTap: () => showCompanyFilterSheet(context, ref),
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 48, minWidth: 48),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Flexible(child: Text(name, style: style)),
                const SizedBox(width: 4),
                Icon(
                  Icons.expand_more_rounded,
                  size: 22,
                  color: context.sg.textPrimary,
                ),
              ],
            ),
          ),
        ),
      );
    } else {
      final name = session?.companyName?.trim() ?? '';
      company = Text(name.isEmpty ? AppBrand.productName : name, style: style);
    }
    return Wrap(
      alignment: WrapAlignment.spaceBetween,
      crossAxisAlignment: WrapCrossAlignment.center,
      spacing: 8,
      runSpacing: 8,
      children: [
        company,
        if (session?.canSeeAiTab ?? false)
          OwnerButton(
            label: context.l10n.owAskAi,
            icon: Icons.chat_outlined,
            kind: OwnerButtonKind.white,
            onPressed: () => context.push('/ai'),
          ),
      ],
    );
  }
}

/// One thing that needs the owner.
class _NeedRow extends StatelessWidget {
  const _NeedRow({required this.card, required this.last, this.onTap});

  final InboxCard card;
  final bool last;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final words = InboxWords.of(context.l10n, card);
    final hot = words.tone == OwnerTone.hot;
    return Semantics(
      button: onTap != null,
      child: InkWell(
        onTap: onTap,
        child: Container(
          constraints: const BoxConstraints(minHeight: 66),
          padding: const EdgeInsets.symmetric(vertical: 10),
          decoration: last
              ? null
              : BoxDecoration(
                  border: Border(
                    bottom: BorderSide(color: context.sg.divider),
                  ),
                ),
          child: Row(
            children: [
              OwnerWell(icon: words.icon, tone: words.tone),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      words.title,
                      style: OwnerText.head(context).copyWith(
                        color: hot ? ownerToneText(context, words.tone) : null,
                      ),
                    ),
                    if (words.sub.isNotEmpty)
                      Text(words.sub, style: OwnerText.sub(context)),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _SeeAll extends StatelessWidget {
  const _SeeAll({required this.label});

  final String label;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      button: true,
      child: InkWell(
        onTap: () => context.go('/alerts'),
        child: Container(
          constraints: const BoxConstraints(minHeight: 48),
          alignment: Alignment.center,
          padding: const EdgeInsets.symmetric(vertical: 8),
          child: Text(
            label,
            textAlign: TextAlign.center,
            style: OwnerText.state(context).copyWith(color: ownerLink(context)),
          ),
        ),
      ),
    );
  }
}

/// Small map and the three counts, all from the same rows as Vehicles.
class _Fleet extends ConsumerWidget {
  const _Fleet();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = context.l10n;
    final async = ref.watch(ownerFleetProvider);
    final hub = async.valueOrNull;
    final rows = hub?.locations ?? const <FleetVehicleLocation>[];
    final failed = hub == null || hub.loadError != null;

    if (async.isLoading || (rows.isEmpty && (hub?.isRefreshing ?? false))) {
      return const OwnerSkeleton(cards: 1);
    }
    // Usually the notice under the title has said it already.
    final saidAbove = ref.watch(
      ownerInboxProvider.select(
        (s) => !s.loading && s.failed.contains(InboxSource.vehicles),
      ),
    );
    final notice = failed && !saidAbove
        ? OwnerNotice(
            text: l10n.owVehiclesNotLoaded,
            action: l10n.owTryAgain,
            onAction: () =>
                unawaited(ref.read(fleetHubProvider.notifier).refresh()),
          )
        : null;
    if (rows.isEmpty) {
      // Never "0" for something that did not load.
      return failed
          ? notice ?? const SizedBox.shrink()
          : OwnerEmpty(text: l10n.owNoVehiclesYet);
    }
    final counts = countVehicleGroups(rows);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (notice != null) ...[
          notice,
          SizedBox(height: OwnerPage.gap(context)),
        ],
        OwnerCard(
          padding: EdgeInsets.zero,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (!ownerTight(context) && rows.any((v) => v.hasMapCoords))
                OwnerHomeMap(vehicles: rows),
              Padding(
                padding:
                    const EdgeInsets.symmetric(horizontal: 8, vertical: 10),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    for (final g in VehicleGroup.values)
                      Expanded(child: _Count(group: g, count: counts[g]!)),
                  ],
                ),
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class _Count extends StatelessWidget {
  const _Count({required this.group, required this.count});

  final VehicleGroup group;
  final int count;

  @override
  Widget build(BuildContext context) {
    final (label, status, tone) = switch (group) {
      VehicleGroup.moving => (
          context.l10n.owMoving,
          'moving',
          OwnerTone.good,
        ),
      VehicleGroup.parked => (
          context.l10n.owParked,
          'parked',
          OwnerTone.quiet,
        ),
      VehicleGroup.noSignal => (
          context.l10n.owNoSignal,
          'offline',
          count == 0 ? OwnerTone.quiet : OwnerTone.danger,
        ),
    };
    final color = ownerToneText(context, tone);
    return MergeSemantics(
      child: Semantics(
        button: true,
        child: InkWell(
          borderRadius: BorderRadius.circular(14),
          onTap: () => context.go('/fleet?status=$status'),
          child: Container(
            constraints: const BoxConstraints(minHeight: 64),
            padding: const EdgeInsets.all(4),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                // A number of four or more digits shrinks instead of breaking
                // over two lines.
                FittedBox(
                  fit: BoxFit.scaleDown,
                  child: Text(
                    '$count',
                    style: OwnerText.hero(context).copyWith(color: color),
                  ),
                ),
                Text(
                  label,
                  textAlign: TextAlign.center,
                  style: OwnerText.sub(context).copyWith(
                    fontWeight: FontWeight.w700,
                    height: 1.3,
                    color: color,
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

/// Picture of where the vehicles are. A tap opens the real map.
class OwnerHomeMap extends StatefulWidget {
  const OwnerHomeMap({super.key, required this.vehicles});

  final List<FleetVehicleLocation> vehicles;

  @override
  State<OwnerHomeMap> createState() => _OwnerHomeMapState();
}

class _OwnerHomeMapState extends State<OwnerHomeMap> {
  /// New positions come about every second; redrawing the picture that often
  /// would only cost battery.
  static const _every = Duration(seconds: 20);

  static const _moving = Color(0xFF0E4B52);
  static const _parked = Color(0xFF5C7779);
  static const _trouble = Color(0xFFC62828);
  static final Map<(Color, double), BitmapDescriptor> _dots = {};

  GoogleMapController? _map;
  Size _size = const Size(300, 150);
  Timer? _next;
  late List<FleetVehicleLocation> _shown = _onMap();
  Map<Color, BitmapDescriptor> _icons = const {};

  List<FleetVehicleLocation> _onMap() => [
        for (final v in widget.vehicles)
          if (v.hasMapCoords) v,
      ];

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    unawaited(_loadIcons(MediaQuery.devicePixelRatioOf(context)));
  }

  @override
  void didUpdateWidget(OwnerHomeMap old) {
    super.didUpdateWidget(old);
    Set<int> ids(List<FleetVehicleLocation> l) => {
          for (final v in l) v.vehicleId,
        };
    if (setEquals(ids(_shown), ids(_onMap()))) {
      _next ??= Timer(_every, () => setState(_redraw));
    } else {
      // Another company, or vehicles added: never keep the old ones up.
      _redraw();
    }
  }

  @override
  void dispose() {
    _next?.cancel();
    _map = null;
    super.dispose();
  }

  void _redraw() {
    _next?.cancel();
    _next = null;
    _shown = _onMap();
    unawaited(_fit());
  }

  static Color _colorOf(FleetVehicleLocation v) {
    if (v.status == FleetTrackStatus.sos) return _trouble;
    return switch (vehicleGroupOf(v)) {
      VehicleGroup.moving => _moving,
      VehicleGroup.parked => _parked,
      VehicleGroup.noSignal => _trouble,
    };
  }

  Future<void> _loadIcons(double ratio) async {
    final icons = {
      for (final c in const [_moving, _parked, _trouble])
        c: _dots[(c, ratio)] ??= await _dot(c, ratio),
    };
    if (mounted) setState(() => _icons = icons);
  }

  static Future<BitmapDescriptor> _dot(Color color, double ratio) async {
    const size = 22.0;
    const center = Offset(size / 2, size / 2);
    final recorder = ui.PictureRecorder();
    Canvas(recorder)
      ..scale(ratio)
      ..drawCircle(center, size / 2, Paint()..color = Colors.white)
      ..drawCircle(center, size / 2 - 3, Paint()..color = color);
    final px = (size * ratio).ceil();
    final image = await recorder.endRecording().toImage(px, px);
    final data = await image.toByteData(format: ui.ImageByteFormat.png);
    image.dispose();
    return BitmapDescriptor.bytes(
      data!.buffer.asUint8List(),
      imagePixelRatio: ratio,
    );
  }

  static bool get _lite => defaultTargetPlatform == TargetPlatform.android;

  /// All vehicles, with room for half a dot at each side. The light map knows
  /// whole zoom steps only and would round up, over the edge.
  CameraPosition _camera() {
    final all = cameraForAll(
      [for (final v in _shown) LatLng(v.latitude!, v.longitude!)],
      Size(_size.width - 40, _size.height - 40),
    );
    return _lite
        ? CameraPosition(target: all.target, zoom: all.zoom.floorToDouble())
        : all;
  }

  Future<void> _fit() async {
    final map = _map;
    if (map == null || _shown.isEmpty) return;
    try {
      await map.moveCamera(CameraUpdate.newCameraPosition(_camera()));
    } catch (_) {
      // The map was closed or not laid out yet; the picture stays as it is.
    }
  }

  @override
  Widget build(BuildContext context) {
    if (_shown.isEmpty) return const SizedBox.shrink();
    final height = (MediaQuery.sizeOf(context).height * 0.22).clamp(130, 220);
    return SizedBox(
      height: height.toDouble(),
      child: Stack(
        fit: StackFit.expand,
        children: [
          ExcludeSemantics(
            child: IgnorePointer(
              child: LayoutBuilder(
                builder: (context, box) {
                  _size = box.biggest;
                  return GoogleMap(
                    initialCameraPosition: _camera(),
                    liteModeEnabled: _lite,
                    myLocationButtonEnabled: false,
                    zoomControlsEnabled: false,
                    mapToolbarEnabled: false,
                    scrollGesturesEnabled: false,
                    zoomGesturesEnabled: false,
                    tiltGesturesEnabled: false,
                    rotateGesturesEnabled: false,
                    markers: {
                      for (final v in _shown)
                        if (_icons[_colorOf(v)] case final icon?)
                          Marker(
                            markerId: MarkerId('${v.vehicleId}'),
                            position: LatLng(v.latitude!, v.longitude!),
                            anchor: const Offset(0.5, 0.5),
                            icon: icon,
                          ),
                    },
                    onMapCreated: (map) => _map = map,
                  );
                },
              ),
            ),
          ),
          Semantics(
            button: true,
            label: context.l10n.owMapOfVehicles,
            child: Material(
              color: Colors.transparent,
              child: InkWell(onTap: () => context.push('/fleet/map')),
            ),
          ),
        ],
      ),
    );
  }
}
