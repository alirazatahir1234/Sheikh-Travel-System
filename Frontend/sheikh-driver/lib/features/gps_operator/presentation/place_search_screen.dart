import 'dart:async';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/l10n/l10n.dart';
import '../../../core/format/format.dart';
import '../../fleet/domain/fleet_models.dart';
import '../data/place_search_api.dart';
import '../domain/place_suggestion.dart';
import 'zone_editor_parts.dart';

/// Full-screen place search; pops with the [PlaceSuggestion] picked. A screen
/// of its own because the keyboard leaves no room for a list over the map.
/// With [vehicles] it can also pick the spot where a vehicle was last seen.
class PlaceSearchScreen extends ConsumerStatefulWidget {
  const PlaceSearchScreen({
    super.key,
    this.near,
    this.vehicles = const [],
    this.startWithVehicles = false,
  });

  /// Places around this point are listed first.
  final ({double lat, double lng})? near;
  final List<FleetVehicleLocation> vehicles;
  final bool startWithVehicles;

  static const minChars = 3;
  static const debounce = Duration(milliseconds: 350);

  @override
  ConsumerState<PlaceSearchScreen> createState() => _PlaceSearchScreenState();
}

class _PlaceSearchScreenState extends ConsumerState<PlaceSearchScreen> {
  final _text = TextEditingController();
  Timer? _debounce;
  CancelToken? _cancel;

  /// The query the list, the spinner or the error on screen belongs to.
  String _query = '';
  bool _loading = false;
  List<PlaceSuggestion>? _places;
  PlaceSearchFailure? _failure;
  late bool _byVehicle = widget.startWithVehicles;

  @override
  void dispose() {
    _debounce?.cancel();
    _cancel?.cancel();
    _text.dispose();
    super.dispose();
  }

  /// Empties the list at once, so a tap can never pick a place that belongs
  /// to the text typed before.
  void _onChanged(String raw) {
    final query = raw.trim();
    if (_byVehicle || query == _query) {
      setState(() {}); // the clear button and the vehicle list
      return;
    }
    _start(query, wait: PlaceSearchScreen.debounce);
  }

  void _showVehicles(bool on) {
    if (on == _byVehicle) return;
    setState(() => _byVehicle = on);
    if (!on) _start(_text.text.trim());
  }

  void _start(String query, {Duration wait = Duration.zero}) {
    _debounce?.cancel();
    _cancel?.cancel();
    final search = query.length >= PlaceSearchScreen.minChars;
    setState(() {
      _query = query;
      _places = null;
      _failure = null;
      _loading = search;
    });
    if (search) _debounce = Timer(wait, () => _search(query));
  }

  Future<void> _search(String query) async {
    final cancel = _cancel = CancelToken();
    List<PlaceSuggestion>? places;
    PlaceSearchFailure? failure;
    try {
      places = await ref
          .read(placeSearchApiProvider)
          .search(query, near: widget.near, cancelToken: cancel);
    } on PlaceSearchException catch (e) {
      failure = e.reason;
    } catch (_) {
      failure = PlaceSearchFailure.notResponding;
    }
    if (!mounted || cancel != _cancel || cancel.isCancelled) return;
    setState(() {
      _places = places;
      _failure = failure;
      _loading = false;
    });
  }

  String _failureText(PlaceSearchFailure reason) => switch (reason) {
        PlaceSearchFailure.notSetUp => context.l10n.placeSearchNotSetUp,
        PlaceSearchFailure.refused => context.l10n.placeSearchRefused,
        PlaceSearchFailure.limitReached => context.l10n.placeSearchLimit,
        PlaceSearchFailure.notResponding =>
          context.l10n.placeSearchNotResponding,
      };

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    return Scaffold(
      backgroundColor: p.card,
      appBar: AppBar(
        toolbarHeight: 72,
        titleSpacing: 0,
        // An arrow: the cross in the field already means "clear".
        leading: const BackButton(),
        title: TextField(
          controller: _text,
          autofocus: !widget.startWithVehicles,
          textInputAction: TextInputAction.search,
          decoration: InputDecoration(
            hintText: _byVehicle
                ? context.l10n.searchVehicles
                : context.l10n.searchPlace,
            suffixIcon: _text.text.isEmpty
                ? null
                : IconButton(
                    tooltip: context.l10n.clear,
                    icon: const Icon(Icons.close_rounded),
                    onPressed: () {
                      _text.clear();
                      _onChanged('');
                    },
                  ),
          ),
          onChanged: _onChanged,
        ),
        actions: const [SizedBox(width: 16)],
      ),
      body: SafeArea(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            if (widget.vehicles.isNotEmpty || widget.startWithVehicles)
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
                child: ZoneTabs(
                  value: _byVehicle,
                  tabs: [
                    (value: false, label: context.l10n.zonePlaces, icon: null),
                    (
                      value: true,
                      label: context.l10n.zoneMyVehicles,
                      icon: null
                    ),
                  ],
                  onChanged: _showVehicles,
                ),
              ),
            Expanded(child: _byVehicle ? _vehicles(p) : _body(p)),
          ],
        ),
      ),
    );
  }

  Widget _body(SgPalette p) {
    if (_loading) {
      return const Align(
        alignment: Alignment.topCenter,
        child: LinearProgressIndicator(),
      );
    }
    final failure = _failure;
    if (failure != null) {
      return _message(
        p,
        _failureText(failure),
        onRetry: failure == PlaceSearchFailure.notSetUp
            ? null
            : () => _start(_query),
      );
    }
    final places = _places;
    if (places == null) return _message(p, context.l10n.placeSearchHint);
    if (places.isEmpty) return _message(p, context.l10n.noPlacesFound);
    return ListView(
      children: [
        for (final place in places)
          _row(
            p,
            icon: Icons.place_outlined,
            title: place.name ?? place.label,
            detail: place.name == null ? null : place.detail,
            onTap: () => Navigator.of(context).pop(place),
          ),
        Padding(
          padding: const EdgeInsets.all(16),
          child: Text(
            context.l10n.placeSearchCredit,
            style: TextStyle(color: p.textMuted, fontSize: 12),
          ),
        ),
      ],
    );
  }

  Widget _vehicles(SgPalette p) {
    final q = _text.text.trim().toLowerCase();
    final rows = [
      for (final v in widget.vehicles)
        if (v.hasMapCoords &&
            (q.isEmpty ||
                v.vehicleName.toLowerCase().contains(q) ||
                v.registrationNumber.toLowerCase().contains(q)))
          v,
    ];
    if (rows.isEmpty) return _message(p, context.l10n.noVehiclesFound);
    return ListView.builder(
      itemCount: rows.length,
      itemBuilder: (_, i) {
        final v = rows[i];
        final seen = v.lastUpdated;
        return _row(
          p,
          icon: Icons.directions_car_outlined,
          title: v.registrationNumber,
          // The age is said, so an old position is not taken for a live one.
          detail: [
            v.vehicleName,
            if (seen != null) formatRelativeTime(seen, l10n: context.l10n),
          ].join(' · '),
          onTap: () => Navigator.of(context).pop(PlaceSuggestion(
            label: v.registrationNumber,
            name: context.l10n.zoneNearVehicle(v.registrationNumber),
            lat: v.latitude!,
            lng: v.longitude!,
          )),
        );
      },
    );
  }

  Widget _row(
    SgPalette p, {
    required IconData icon,
    required String title,
    required String? detail,
    required VoidCallback onTap,
  }) =>
      ListTile(
        minTileHeight: 72,
        shape: Border(bottom: BorderSide(color: p.divider)),
        leading: CircleAvatar(
          radius: 22,
          backgroundColor: p.chipBg,
          foregroundColor: p.heroWash,
          child: Icon(icon, size: 22),
        ),
        title: Text(
          title,
          maxLines: 2,
          overflow: TextOverflow.ellipsis,
          style: TextStyle(
            fontSize: 16,
            fontWeight: FontWeight.w700,
            color: p.textPrimary,
          ),
        ),
        subtitle: detail == null
            ? null
            : Text(
                detail,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(color: p.textSecondary),
              ),
        onTap: onTap,
      );

  Widget _message(SgPalette p, String text, {VoidCallback? onRetry}) => Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          children: [
            Text(
              text,
              textAlign: TextAlign.center,
              style: TextStyle(color: p.textSecondary),
            ),
            if (onRetry != null)
              TextButton(
                onPressed: onRetry,
                child: Text(context.l10n.tryAgain),
              ),
          ],
        ),
      );
}
