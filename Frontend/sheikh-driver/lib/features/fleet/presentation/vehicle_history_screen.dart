import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:intl/intl.dart';
import 'package:share_plus/share_plus.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/constants/app_theme.dart';
import '../../../core/errors/app_exception.dart';
import '../../../core/errors/error_handler.dart';
import '../../../features/auth/data/auth_repository.dart';
import '../../../features/auth/domain/auth_models.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../data/fleet_api.dart';
import '../domain/fleet_models.dart';
import '../domain/fleet_status.dart';
import '../domain/history_range.dart';
import '../domain/trip_display.dart';
import 'fleet_hub_notifier.dart';
import 'playback/playback_activity.dart';
import 'playback/playback_activity_bar.dart';
import 'playback/playback_control_bar.dart';
import 'playback/playback_controller.dart';
import 'playback/playback_event_filters.dart';
import 'playback/playback_event_list.dart';
import 'playback/playback_header.dart';
import 'playback/playback_helpers.dart';
import 'playback/playback_map_fabs.dart';
import 'playback/playback_map_builder.dart';
import 'playback/playback_point_card.dart';
import 'playback/playback_speed_chart.dart';
import 'playback/playback_trip_pdf.dart';
import 'playback/playback_summary_card.dart';
import 'widgets/pulse_vehicle_overlay.dart';
import '../../../core/time/tenant_time.dart';
import '../../../core/offline/export_file_store.dart';
import '../../../core/l10n/l10n.dart';

enum _HistoryPreset {
  today,
  yesterday,
  hours24,
  days3,
  days7,
  hours6,
  custom,
}

class VehicleHistoryScreen extends ConsumerStatefulWidget {
  const VehicleHistoryScreen({
    super.key,
    required this.vehicleId,
    this.tripKey,
    this.initialPreset,
    this.initialFrom,
    this.initialTo,
    this.autoPlayFull = false,
  });
  final int vehicleId;

  /// When set, skip the trip list and open this trip's playback.
  final String? tripKey;

  /// Optional preset from Playback tab: hours6, today, yesterday, days3, days7, hours24.
  final String? initialPreset;

  /// Custom range start (UTC or local ISO). Used when [initialPreset] is custom.
  final DateTime? initialFrom;

  /// Custom range end (UTC or local ISO). Used when [initialPreset] is custom.
  final DateTime? initialTo;

  /// When true (and no [tripKey]), open full-range map playback for the range.
  final bool autoPlayFull;

  @override
  ConsumerState<VehicleHistoryScreen> createState() =>
      _VehicleHistoryScreenState();
}

class _VehicleHistoryScreenState extends ConsumerState<VehicleHistoryScreen>
    with TickerProviderStateMixin {
  GoogleMapController? _map;
  bool _loading = true;
  String? _error;
  // Bumped at the start of every history / trip load. A slow older response
  // whose sequence is no longer current is dropped, so it cannot overwrite a
  // newer range or trip the user has since selected.
  int _loadSeq = 0;
  HistoryReplayBundle? _bundle;
  int _index = 0;
  DateTime? _virtualTime;
  List<HistoryReplayPoint> _playbackPoints = const [];
  bool _playing = false;
  double _speed = 60;
  bool _follow = false;
  MapType _mapType = MapType.normal;
  TripEventFilter _eventFilter = TripEventFilter.all;
  double _sheetExtent = 0.28;

  /// Resting (collapsed) sheet height, worked out from the screen so the
  /// chart, scrubber and controls always fit without scrolling.
  double _sheetCollapsed = 0.40;

  /// Activity runs and idle pins for the current playback points; rebuilt
  /// only when the points or the overspeed threshold change.
  List<PlaybackActivitySpan> _activitySpans = const [];
  List<PlaybackIdleSpan> _idleSpans = const [];
  List<HistoryReplayPoint>? _activityFor;
  double _activityLimit = 0;
  bool _sharingLink = false;
  final DraggableScrollableController _sheetController =
      DraggableScrollableController();
  BitmapDescriptor? _vehicleIcon;

  /// ERP status discs for a stopped replay point (Parked "P", Idle pause).
  final Map<FleetTrackStatus, BitmapDescriptor> _stoppedIcons = {};
  Offset? _pulseScreenPos;
  final GlobalKey _mapStackKey = GlobalKey();
  bool _pulseSyncScheduled = false;
  bool _didInitialCameraFocus = false;
  Set<Polyline> _polylines = {};
  Set<Marker> _staticMarkers = {};
  final Map<String, String> _addressCache = {};
  Set<Marker> _markers = {};
  double _distSoFar = 0;
  bool _chromeVisible = true;
  Timer? _chromeHideTimer;
  late final PlaybackController _playbackController;
  late final AnimationController _refreshSpinController;
  LatLng? _displayPosition;
  double? _displayHeading;
  double _devicePixelRatio = 2;
  int _lastPolylineRefreshMs = 0;

  /// Playback ticks at display refresh rate (60–120 Hz). Rebuilding this
  /// whole screen and pushing new markers to the map that often wasted
  /// frames; ~30 fps for the moving marker and ~4 fps for camera follow
  /// look the same and cost a fraction.
  static const _playbackFrameMs = 33;
  static const _followCameraMs = 250;
  int _lastPlaybackFrameMs = 0;
  int _lastFollowCameraMs = 0;
  int _lastDistanceIndex = -1;
  int _lastStopVisitSignature = -1;

  _HistoryPreset _preset = _HistoryPreset.hours6;
  late DateTime _from;
  late DateTime _to;

  List<GpsTrip> _trips = const [];
  GpsTrip? _selectedTrip;
  TripDetailBundle? _tripDetail;
  List<TripStop> _allStops = const [];
  TripListFilter _tripFilter = TripListFilter.moving;

  /// Match web history: stop/parking markers on by default.
  bool _showStopMarkers = true;
  bool _playingFullRange = false;
  bool _loadingTripDetail = false;

  final _tripTf = DateFormat('h:mm a');

  bool get _inTripList =>
      !_playingFullRange &&
      !_loadingTripDetail &&
      _selectedTrip == null &&
      _tripDetail == null;

  FleetSession? get _session => ref.read(fleetSessionProvider);

  double get _overspeedKmh => resolveOverspeedKmh(_bundle);

  void _ensureActivity() {
    final pts = _playbackPoints;
    final limit = _overspeedKmh;
    if (identical(pts, _activityFor) && limit == _activityLimit) return;
    _activityFor = pts;
    _activityLimit = limit;
    _activitySpans = buildActivitySpans(pts, overspeedKmh: limit);
    _idleSpans = buildIdleSpans(pts, overspeedKmh: limit);
  }

  /// Playhead as a fraction (0..1) of the trip's duration.
  double get _playheadFraction {
    final pts = _playbackPoints;
    if (pts.length < 2) return 0;
    final t0 = pts.first.timestamp;
    final total = pts.last.timestamp.difference(t0).inMilliseconds;
    if (total <= 0) return 0;
    final clock =
        _virtualTime ?? pts[_index.clamp(0, pts.length - 1)].timestamp;
    return (clock.difference(t0).inMilliseconds / total).clamp(0.0, 1.0);
  }

  void _seekFraction(double f) {
    final pts = _playbackPoints;
    if (pts.length < 2) return;
    final t0 = pts.first.timestamp;
    final total = pts.last.timestamp.difference(t0).inMilliseconds;
    _seekVirtualTime(t0.add(Duration(milliseconds: (total * f).round())));
  }

  bool get _canExportReports =>
      _session?.hasPermission(FleetPermissions.reportView) ?? false;

  /// Explain/AI narrative: require AI module + Ai.View (hide when AI unavailable).
  bool get _canExplainTrip {
    final s = _session;
    if (s == null || !s.hasAiAssistantModule) return false;
    return s.hasPermission(FleetPermissions.aiView) || s.canSeeAiTab;
  }

  String _presetLabel(_HistoryPreset preset) {
    switch (preset) {
      case _HistoryPreset.today:
        return context.l10n.today2;
      case _HistoryPreset.yesterday:
        return context.l10n.yesterday;
      case _HistoryPreset.hours24:
        return context.l10n.last24Hours;
      case _HistoryPreset.days3:
        return context.l10n.last3Days;
      case _HistoryPreset.days7:
        return context.l10n.last7Days;
      case _HistoryPreset.hours6:
        return context.l10n.last6Hours;
      case _HistoryPreset.custom:
        return context.l10n.customRange;
    }
  }

  @override
  void initState() {
    super.initState();
    _playbackController = PlaybackController(vsync: this)
      ..onChanged = _onPlaybackControllerChanged
      ..onFinished = () {
        if (!mounted) return;
        setState(() {
          _playing = false;
          _chromeVisible = true;
        });
      };
    _refreshSpinController = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 900),
    );
    _bootstrapInitialRange();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      _devicePixelRatio = MediaQuery.devicePixelRatioOf(context);
      unawaited(_loadVehicleIcon());
    });
    final deepLink = widget.tripKey?.trim();
    if (deepLink != null && deepLink.isNotEmpty) {
      unawaited(_openTripByKey(deepLink));
    } else if (widget.autoPlayFull) {
      unawaited(_loadFullRange());
    } else {
      unawaited(_load());
    }
  }

  void _bootstrapInitialRange() {
    final from = widget.initialFrom;
    final to = widget.initialTo;
    if (from != null && to != null && to.isAfter(from)) {
      _from = from;
      _to = to;
      _preset = _HistoryPreset.custom;
      return;
    }
    final mapped = _mapPresetQuery(widget.initialPreset);
    _applyPreset(mapped ?? _HistoryPreset.hours24, reload: false);
  }

  _HistoryPreset? _mapPresetQuery(String? key) {
    switch ((key ?? '').trim().toLowerCase()) {
      case 'hours6':
      case '6h':
        return _HistoryPreset.hours6;
      case 'hours24':
      case '24h':
        return _HistoryPreset.hours24;
      case 'today':
        return _HistoryPreset.today;
      case 'yesterday':
        return _HistoryPreset.yesterday;
      case 'days3':
      case '3d':
        return _HistoryPreset.days3;
      case 'days7':
      case '7d':
        return _HistoryPreset.days7;
      default:
        return null;
    }
  }

  Future<void> _loadVehicleIcon() async {
    // Blue navigation chevron (matches legend), not the live-map white car disc.
    final visible = await PlaybackMapAssets.vehicleIcon(
      devicePixelRatio: _devicePixelRatio,
    );
    final stopped = <FleetTrackStatus, BitmapDescriptor>{
      for (final st in const [
        FleetTrackStatus.parked,
        FleetTrackStatus.idle,
        FleetTrackStatus.unknown,
      ])
        st: await PlaybackMapAssets.vehicleIconForStatus(
          st,
          devicePixelRatio: _devicePixelRatio,
        ),
    };
    if (!mounted) return;
    setState(() {
      _vehicleIcon = visible;
      _stoppedIcons
        ..clear()
        ..addAll(stopped);
    });
    if (_bundle != null) _rebuildMapLayers(full: true);
    _schedulePulseSync();
  }

  BitmapDescriptor _iconForPlaybackVehicle() {
    return _vehicleIcon ??
        BitmapDescriptor.defaultMarkerWithHue(BitmapDescriptor.hueAzure);
  }

  /// Same marker as the ERP playback: a heading arrow while moving, a status
  /// disc (P / pause) while stopped.
  Marker _replayVehicleMarker(HistoryReplayPoint point) {
    final status = replayStatusFor(point.speedKmh, point.ignition);
    final disc =
        status == FleetTrackStatus.moving ? null : _stoppedIcons[status];
    return buildVehicleMarker(
      point: point,
      vehicleIcon: disc ?? _iconForPlaybackVehicle(),
      positionOverride: _displayPosition,
      headingOverride: _displayHeading,
      // The car always faces its heading, moving or stopped; the body colour
      // shows the state (blue moving, amber idle, teal parked).
      rotates: true,
    );
  }

  FleetTrackStatus _statusForPoint(HistoryReplayPoint p) {
    return resolveFleetStatus(
      speed: p.speedKmh,
      ignition: p.ignition,
      lastUpdated: p.timestamp,
      hasGps: true,
    );
  }

  void _schedulePulseSync() {
    if (_pulseSyncScheduled) return;
    _pulseSyncScheduled = true;
    WidgetsBinding.instance.addPostFrameCallback((_) async {
      _pulseSyncScheduled = false;
      if (!mounted) return;
      final offset = await mapLatLngToOverlayOffset(
        map: _map,
        target: _displayPosition,
        stackKey: _mapStackKey,
        devicePixelRatio: _devicePixelRatio,
      );
      if (!mounted) return;
      if (offset != _pulseScreenPos) {
        setState(() => _pulseScreenPos = offset);
      }
    });
  }

  @override
  void dispose() {
    _chromeHideTimer?.cancel();
    _playbackController.dispose();
    _refreshSpinController.dispose();
    _sheetController.dispose();
    _map?.dispose();
    TenantTime.setScreenTimeZone(null);
    super.dispose();
  }

  void _bumpChromeInteraction() {
    if (!_chromeVisible) {
      setState(() => _chromeVisible = true);
    }
    _scheduleChromeHide();
  }

  void _scheduleChromeHide() {
    _chromeHideTimer?.cancel();
    if (!_playing) return;
    _chromeHideTimer = Timer(const Duration(seconds: 5), () {
      if (!mounted || !_playing) return;
      setState(() => _chromeVisible = false);
      if (_sheetController.isAttached) {
        unawaited(
          _sheetController.animateTo(
            0.26,
            duration: const Duration(milliseconds: 280),
            curve: Curves.easeOutCubic,
          ),
        );
      }
    });
  }

  void _revealChrome() {
    setState(() => _chromeVisible = true);
    _scheduleChromeHide();
  }

  void _onMapTap(LatLng _) {
    if (!_chromeVisible) {
      _revealChrome();
      return;
    }
    _bumpChromeInteraction();
    _showVehicleSheet();
  }

  List<TripEvent> get _filteredEvents {
    final b = _bundle;
    if (b == null) return const [];
    // Stops live in `bundle.stops` (Traccar report), not event types — hide
    // unrelated event pins when the Stops chip is selected.
    if (_eventFilter == TripEventFilter.stops) return const [];
    return filterEvents(b.events, _eventFilter);
  }

  /// Stops drawn on the map (toggle + Stops filter), with valid coords only.
  List<TripStop> get _mapStops {
    if (!_showStopMarkers && _eventFilter != TripEventFilter.stops) {
      return const [];
    }
    return _allStops
        .where((s) => isValidPlaybackCoord(s.latitude, s.longitude))
        .toList(growable: false);
  }

  List<int> get _eventIndices {
    if (_playbackPoints.isEmpty) return const [];
    return eventMarkerIndices(_playbackPoints, _filteredEvents);
  }

  void _syncDistSoFar() {
    final b = _bundle;
    if (b == null) {
      _distSoFar = 0;
      return;
    }
    final trail = b.trailPoints;
    final trailIdx = trailIndexForPlaybackIndex(trail, _playbackPoints, _index);
    _distSoFar = distanceAlongTrailKm(trail, trailIdx);
  }

  void _composeMarkers({
    HistoryReplayPoint? vehiclePoint,
    LatLng? positionOverride,
    double? headingOverride,
  }) {
    if (_vehicleIcon == null) return;
    final point = vehiclePoint ??
        (_playbackPoints.isNotEmpty
            ? _playbackPoints[_index.clamp(0, _playbackPoints.length - 1)]
            : null);
    if (point == null) {
      _markers = Set.of(_staticMarkers);
      return;
    }
    _displayPosition =
        positionOverride ?? LatLng(point.latitude, point.longitude);
    _displayHeading = headingOverride ?? point.heading ?? 0;
    _markers = {
      ..._staticMarkers,
      _replayVehicleMarker(point),
    };
    _schedulePulseSync();
  }

  void _rebuildPolylines() {
    final b = _bundle;
    if (b == null) return;
    final trail = b.trailPoints;
    final trailIdx = trailIndexForPlaybackIndex(trail, _playbackPoints, _index);
    _polylines = buildPlaybackPolylines(
      trail: trail,
      trailIndex: trailIdx,
      stops: b.stops,
      speedColors: true,
      overspeedKmh: _overspeedKmh,
    );
  }

  void _rebuildMapLayers({bool full = true}) {
    final b = _bundle;
    if (b == null) return;
    _rebuildPolylines();
    final vehiclePoint = _playbackPoints.isEmpty
        ? null
        : _playbackPoints[_index.clamp(0, _playbackPoints.length - 1)];
    _composeMarkers(vehiclePoint: vehiclePoint);
    setState(() {});
    final playbackTime = _virtualTime ?? vehiclePoint?.timestamp;
    final visitSig = stopVisitSignature(_mapStops, playbackTime);
    if (full || visitSig != _lastStopVisitSignature) {
      _refreshStaticMarkers();
    }
  }

  void _refreshStaticMarkers() {
    final b = _bundle;
    if (b == null) return;
    final vehiclePoint = _playbackPoints.isEmpty
        ? null
        : _playbackPoints[_index.clamp(0, _playbackPoints.length - 1)];
    final playbackTime = _virtualTime ?? vehiclePoint?.timestamp;
    _lastStopVisitSignature = stopVisitSignature(_mapStops, playbackTime);
    unawaited(
      buildPlaybackStaticMarkers(
        trail: b.trailPoints,
        playback: _playbackPoints,
        stops: _mapStops,
        events: _filteredEvents,
        devicePixelRatio: _devicePixelRatio,
        vehiclePoint: vehiclePoint,
        playbackTime: playbackTime,
        onMarkerTap: _onPlaybackMarkerTap,
        idleSpans: (() {
          _ensureActivity();
          return _idleSpans;
        })(),
      ).then((staticMarkers) {
        if (!mounted) return;
        setState(() {
          _staticMarkers = staticMarkers;
          _composeMarkers(
            vehiclePoint: _playbackPoints.isEmpty
                ? null
                : _playbackPoints[_index.clamp(0, _playbackPoints.length - 1)],
          );
        });
      }),
    );
  }

  void _onPlaybackControllerChanged() {
    if (!mounted) return;
    final now = DateTime.now().millisecondsSinceEpoch;
    final controlsChanged = _playbackController.playing != _playing ||
        _playbackController.speed != _speed;
    if (_playbackController.playing &&
        !controlsChanged &&
        now - _lastPlaybackFrameMs < _playbackFrameMs) {
      return;
    }
    _lastPlaybackFrameMs = now;
    final points = _playbackPoints;
    final nextIndex = _playbackController.index.clamp(
      0,
      points.isEmpty ? 0 : points.length - 1,
    );
    final shouldRefreshPolyline = now - _lastPolylineRefreshMs >= 250;
    final shouldRefreshDistance = nextIndex != _lastDistanceIndex;
    final visitSig = stopVisitSignature(
      _mapStops,
      _playbackController.virtualTime ??
          (points.isEmpty ? null : points[nextIndex].timestamp),
    );
    final shouldRefreshStopColors = visitSig != _lastStopVisitSignature;
    setState(() {
      _playing = _playbackController.playing;
      _speed = _playbackController.speed;
      _index = nextIndex;
      _virtualTime = _playbackController.virtualTime;
      _displayPosition = _playbackController.displayPosition;
      _displayHeading = _playbackController.displayHeading;
      if (shouldRefreshDistance) {
        _lastDistanceIndex = nextIndex;
        _syncDistSoFar();
      }
      if (shouldRefreshPolyline) {
        _lastPolylineRefreshMs = now;
        _rebuildPolylines();
      }
      _composeMarkers(
        vehiclePoint: points.isEmpty ? null : points[_index],
        positionOverride: _displayPosition,
        headingOverride: _displayHeading,
      );
    });
    if (shouldRefreshStopColors) {
      _lastStopVisitSignature = visitSig;
      _refreshStaticMarkers();
    }
    if (_follow &&
        _playbackController.playing &&
        _displayPosition != null &&
        now - _lastFollowCameraMs >= _followCameraMs) {
      _lastFollowCameraMs = now;
      unawaited(_animateMap(CameraUpdate.newLatLng(_displayPosition!)));
    }
  }

  void _stopPlay() {
    _chromeHideTimer?.cancel();
    _playbackController.pause();
    if (_playing) {
      setState(() {
        _playing = false;
        _chromeVisible = true;
      });
    }
  }

  void _togglePlay() {
    _bumpChromeInteraction();
    if (_playing) {
      _stopPlay();
      return;
    }
    if (_playbackPoints.isEmpty) return;
    // Full-trip control clears any stop→next-stop segment bound.
    _playbackController.clearPlayUntil();
    if (_index >= _playbackPoints.length - 1) {
      _playbackController.seekToIndex(0);
    }
    final started = _playbackController.play();
    if (!started) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(context.l10n.needAtLeast2GpsPoints),
          duration: const Duration(seconds: 2),
        ),
      );
      return;
    }
    setState(() {
      _playing = true;
      _follow = true;
      _chromeVisible = true;
    });
    _scheduleChromeHide();
    if (_displayPosition != null) {
      unawaited(_animateMap(CameraUpdate.newLatLng(_displayPosition!)));
    }
  }

  /// Plays only stop N → next stop (last stop → trip end). Does not alter full-trip play.
  void _playStopSegment(int stopIndex, {List<TripStop>? stopsSource}) {
    _bumpChromeInteraction();
    final points = _playbackPoints;
    if (points.isEmpty) return;
    final stops = stopsSource ??
        (_allStops.isNotEmpty
            ? _allStops
            : (_bundle?.stops ?? const <TripStop>[]));
    final range = stopSegmentRange(
      playback: points,
      stops: stops,
      stopIndex: stopIndex,
    );
    if (range == null) return;

    final stop = stops[stopIndex];
    _stopPlay();
    _playbackController.clearPlayUntil();
    _playbackController.seekToIndex(range.startIndex);
    _index = range.startIndex;
    _virtualTime = points[range.startIndex].timestamp;
    _rebuildMapLayers(full: false);

    if (isValidPlaybackCoord(stop.latitude, stop.longitude)) {
      if (!_showStopMarkers) {
        _toggleIncludeStops(true);
      }
      final map = _map;
      if (map != null) {
        unawaited(
          map.animateCamera(
            CameraUpdate.newLatLngZoom(
              LatLng(stop.latitude, stop.longitude),
              16,
            ),
          ),
        );
      }
    }

    if (range.endIndex <= range.startIndex) {
      return;
    }
    final started = _playbackController.play(untilIndex: range.endIndex);
    if (!started) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(context.l10n.needAtLeast2GpsPoints),
          duration: const Duration(seconds: 2),
        ),
      );
      return;
    }
    setState(() {
      _playing = true;
      _follow = true;
      _chromeVisible = true;
    });
    _scheduleChromeHide();
  }

  void _maybeFollowCamera(HistoryReplayPoint p) {
    if (!_follow) return;
    unawaited(
      _animateMap(CameraUpdate.newLatLng(LatLng(p.latitude, p.longitude))),
    );
  }

  Future<void> _zoomBy(double delta) async {
    _bumpChromeInteraction();
    final map = _map;
    if (map == null || !mounted) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(context.l10n.mapIsStillLoadingTryAgain),
            duration: const Duration(seconds: 2),
          ),
        );
      }
      return;
    }
    try {
      // Prefer absolute zoom — more reliable than zoomBy on some Android builds.
      final current = await map.getZoomLevel();
      final next = (current + delta).clamp(3.0, 20.0);
      await map.animateCamera(CameraUpdate.zoomTo(next));
    } catch (_) {
      await _animateMap(
        delta > 0 ? CameraUpdate.zoomIn() : CameraUpdate.zoomOut(),
      );
    }
  }

  Future<void> _centerOnVehicle() async {
    _bumpChromeInteraction();
    final map = _map;
    LatLng? pos = _displayPosition;
    if (pos == null && _playbackPoints.isNotEmpty) {
      final i = _index.clamp(0, _playbackPoints.length - 1);
      pos = LatLng(
        _playbackPoints[i].latitude,
        _playbackPoints[i].longitude,
      );
    }
    if (map == null || pos == null) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(context.l10n.noGpsPositionAvailableToCenter),
            duration: const Duration(seconds: 2),
          ),
        );
      }
      return;
    }
    try {
      final zoom = await map.getZoomLevel();
      await map.animateCamera(
        CameraUpdate.newCameraPosition(
          CameraPosition(
            target: pos,
            zoom: zoom < 14 ? 16 : zoom,
            bearing: _displayHeading ??
                (_playbackPoints.isNotEmpty
                    ? (_playbackPoints[
                                _index.clamp(0, _playbackPoints.length - 1)]
                            .heading ??
                        0)
                    : 0),
          ),
        ),
      );
      if (mounted) setState(() => _follow = true);
    } catch (_) {
      await _animateMap(CameraUpdate.newLatLngZoom(pos, 16));
    }
  }

  void _setIndex(int idx) {
    _bumpChromeInteraction();
    if (_playbackPoints.isEmpty) return;
    final clamped = idx.clamp(0, _playbackPoints.length - 1);
    _stopPlay();
    _playbackController.seekToIndex(clamped);
    _rebuildMapLayers(full: false);
    _maybeFollowCamera(_playbackPoints[clamped]);
  }

  void _seekVirtualTime(DateTime time) {
    _bumpChromeInteraction();
    if (_playbackPoints.isEmpty) return;
    _stopPlay();
    _playbackController.seekToTimestamp(time);
    _rebuildMapLayers(full: false);
    if (_displayPosition != null) {
      _maybeFollowCamera(
        HistoryReplayPoint(
          timestamp: time,
          latitude: _displayPosition!.latitude,
          longitude: _displayPosition!.longitude,
          speedKmh: 0,
          heading: _displayHeading,
        ),
      );
    }
  }

  void _jumpEvent(int direction) {
    final indices = _eventIndices;
    if (indices.isEmpty) return;
    final currentTrail = _index;
    if (direction < 0) {
      for (final i in indices.reversed) {
        if (i < currentTrail) {
          _setIndex(i);
          return;
        }
      }
      _setIndex(indices.first);
    } else {
      for (final i in indices) {
        if (i > currentTrail) {
          _setIndex(i);
          return;
        }
      }
      _setIndex(indices.last);
    }
  }

  void _applyPreset(_HistoryPreset preset, {bool reload = true}) {
    final now = DateTime.now();
    late DateTime from;
    late DateTime to;
    switch (preset) {
      case _HistoryPreset.hours6:
        (from, to) = historyRangeUtc(HistoryRange.hours6, now: now);
      case _HistoryPreset.hours24:
        (from, to) = historyRangeUtc(HistoryRange.hours24, now: now);
      case _HistoryPreset.days3:
        (from, to) = historyRangeUtc(HistoryRange.days3, now: now);
      case _HistoryPreset.days7:
        (from, to) = historyRangeUtc(HistoryRange.days7, now: now);
      case _HistoryPreset.today:
        (from, to) = historyRangeUtc(HistoryRange.today, now: now);
      case _HistoryPreset.yesterday:
        (from, to) = historyRangeUtc(HistoryRange.yesterday, now: now);
      case _HistoryPreset.custom:
        from = _from;
        to = _to;
    }
    setState(() {
      _preset = preset;
      _from = from;
      _to = to;
      _selectedTrip = null;
      _tripDetail = null;
      _playingFullRange = false;
      _bundle = null;
      _playbackPoints = const [];
    });
    if (reload) unawaited(_load());
  }

  Future<void> _pickCustomRange() async {
    // Pickers show and return wall-clock time in the company zone.
    final now = TenantTime.inZone(DateTime.now());
    final fromDate = await showDatePicker(
      context: context,
      initialDate: TenantTime.inZone(_from),
      firstDate: now.subtract(const Duration(days: 365)),
      lastDate: now,
      helpText: context.l10n.fromDate,
    );
    if (fromDate == null || !mounted) return;
    final fromTime = await showTimePicker(
      context: context,
      initialTime: TimeOfDay.fromDateTime(TenantTime.inZone(_from)),
      helpText: context.l10n.fromTime,
    );
    if (!mounted) return;
    final from = TenantTime.fromWallTime(
      fromDate.year,
      fromDate.month,
      fromDate.day,
      hour: fromTime?.hour ?? 0,
      minute: fromTime?.minute ?? 0,
    );
    final toDate = await showDatePicker(
      context: context,
      initialDate: TenantTime.inZone(_to.isAfter(from) ? _to : from),
      firstDate: TenantTime.inZone(from),
      lastDate: now,
      helpText: context.l10n.toDate,
    );
    if (toDate == null || !mounted) return;
    final toTime = await showTimePicker(
      context: context,
      initialTime: TimeOfDay.fromDateTime(TenantTime.inZone(_to)),
      helpText: context.l10n.toTime,
    );
    if (!mounted) return;
    var to = TenantTime.fromWallTime(
      toDate.year,
      toDate.month,
      toDate.day,
      hour: toTime?.hour ?? 23,
      minute: toTime?.minute ?? 59,
    );
    if (!to.isAfter(from)) to = from.add(const Duration(hours: 1));
    if (to.difference(from) > const Duration(days: 7)) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(context.l10n.maxRangeIs7Days)),
        );
      }
      to = from.add(const Duration(days: 7));
    }
    setState(() {
      _preset = _HistoryPreset.custom;
      _from = from;
      _to = to;
      _selectedTrip = null;
      _tripDetail = null;
      _playingFullRange = false;
      _bundle = null;
      _playbackPoints = const [];
    });
    await _load();
  }

  void _clearPlaybackState() {
    _stopPlay();
    _bundle = null;
    _tripDetail = null;
    _selectedTrip = null;
    _playingFullRange = false;
    _playbackPoints = const [];
    _index = 0;
    _distSoFar = 0;
    _lastDistanceIndex = -1;
    _didInitialCameraFocus = false;
    _virtualTime = null;
    _displayPosition = null;
    _displayHeading = null;
    _polylines = {};
    _staticMarkers = {};
    _markers = {};
    _playbackController.setPoints(const []);
  }

  void _applyReplayBundle(
    HistoryReplayBundle bundle, {
    GpsTrip? trip,
    TripDetailBundle? detail,
    required bool fullRange,
  }) {
    // Always keep full stops on the bundle (KPI / sheet / timeline). Map pins
    // are gated separately via `_mapStops` / `_showStopMarkers`.
    _allStops = detail?.stops ?? bundle.stops;
    final filtered = HistoryReplayBundle(
      route: bundle.route,
      playback: bundle.playback,
      stops: _allStops,
      events: bundle.events,
      summary: bundle.summary,
      statistics: bundle.statistics,
      mileageKm: bundle.mileageKm,
      vehicle: bundle.vehicle,
      gpsDeviceId: bundle.gpsDeviceId,
      timeZoneId: bundle.timeZoneId,
    );
    // Nested playback widgets format times in this vehicle's zone.
    TenantTime.setScreenTimeZone(bundle.timeZoneId);
    final playbackPoints = effectivePlaybackPoints(filtered);
    setState(() {
      _bundle = filtered;
      _playbackPoints = playbackPoints;
      _selectedTrip = trip ?? detail?.trip;
      _tripDetail = detail;
      _playingFullRange = fullRange;
      _index = 0;
      _distSoFar = 0;
      _lastDistanceIndex = -1;
      _didInitialCameraFocus = false;
      _virtualTime =
          playbackPoints.isEmpty ? null : playbackPoints.first.timestamp;
      _displayPosition = playbackPoints.isEmpty
          ? null
          : LatLng(
              playbackPoints.first.latitude,
              playbackPoints.first.longitude,
            );
      _displayHeading =
          playbackPoints.isEmpty ? null : playbackPoints.first.heading;
      _loading = false;
      _loadingTripDetail = false;
      _error = null;
      _chromeVisible = true;
      _playing = false;
    });
    _refreshSpinController.stop();
    _refreshSpinController.value = 0;
    _playbackController.setPoints(playbackPoints);
    // Start paused at beginning (product default).
    _playbackController.pause();
    _rebuildMapLayers(full: true);
    _maybeFocusPlaybackStart();
  }

  Future<void> _load() async {
    _stopPlay();
    if (!mounted) return;
    final seq = ++_loadSeq;
    setState(() {
      _loading = true;
      _error = null;
      _selectedTrip = null;
      _tripDetail = null;
      _playingFullRange = false;
      _bundle = null;
      _playbackPoints = const [];
      _trips = const [];
    });
    unawaited(_refreshSpinController.repeat());
    try {
      final trips = await ref.read(fleetApiProvider).getGpsTrips(
            vehicleId: widget.vehicleId,
            from: _from.toUtc(),
            to: _to.toUtc(),
          );
      if (!mounted || seq != _loadSeq) return;
      setState(() {
        _trips = trips;
        _loading = false;
        _chromeVisible = true;
      });
      _refreshSpinController.stop();
      _refreshSpinController.value = 0;
      _playbackController.setPoints(const []);
    } catch (e) {
      if (!mounted || seq != _loadSeq) return;
      setState(() {
        _loading = false;
        _error = _friendlyError(e);
      });
      _refreshSpinController.stop();
      _refreshSpinController.value = 0;
    }
  }

  Future<void> _selectTrip(GpsTrip trip) async {
    final key = trip.tripKey?.trim();
    if (key == null || key.isEmpty) {
      // Fallback: scoped replay by trip window.
      await _playTripWindow(trip);
      return;
    }
    await _openTripByKey(key, fallbackTrip: trip);
  }

  Future<void> _playTripWindow(GpsTrip trip) async {
    _stopPlay();
    if (!mounted) return;
    final seq = ++_loadSeq;
    setState(() {
      _loading = true;
      _loadingTripDetail = true;
      _error = null;
    });
    unawaited(_refreshSpinController.repeat());
    try {
      final bundle = await ref.read(fleetApiProvider).getTripReplay(
            vehicleId: widget.vehicleId,
            from: trip.startTime.toUtc(),
            to: trip.endTime.toUtc(),
          );
      if (!mounted || seq != _loadSeq) return;
      _allStops = bundle.stops;
      _applyReplayBundle(bundle, trip: trip, detail: null, fullRange: false);
    } catch (e) {
      if (!mounted || seq != _loadSeq) return;
      setState(() {
        _loading = false;
        _loadingTripDetail = false;
        _error = _friendlyError(e);
      });
      _refreshSpinController.stop();
      _refreshSpinController.value = 0;
    }
  }

  Future<void> _openTripByKey(
    String tripKey, {
    GpsTrip? fallbackTrip,
  }) async {
    _stopPlay();
    if (!mounted) return;
    final seq = ++_loadSeq;
    setState(() {
      _loading = true;
      _loadingTripDetail = true;
      _error = null;
    });
    unawaited(_refreshSpinController.repeat());
    try {
      final detail = await ref.read(fleetApiProvider).getTripDetail(tripKey);
      if (!mounted || seq != _loadSeq) return;
      final bundle = detail.toHistoryReplayBundle(includeStops: true);
      _applyReplayBundle(
        bundle,
        trip: detail.trip.tripKey != null ? detail.trip : fallbackTrip,
        detail: detail,
        fullRange: false,
      );
    } catch (e) {
      if (!mounted || seq != _loadSeq) return;
      if (fallbackTrip != null) {
        await _playTripWindow(fallbackTrip);
        return;
      }
      setState(() {
        _loading = false;
        _loadingTripDetail = false;
        _error = _friendlyError(e);
      });
      _refreshSpinController.stop();
      _refreshSpinController.value = 0;
    }
  }

  Future<void> _loadFullRange() async {
    _stopPlay();
    if (!mounted) return;
    final seq = ++_loadSeq;
    setState(() {
      _loading = true;
      _loadingTripDetail = true;
      _error = null;
      _selectedTrip = null;
      _tripDetail = null;
    });
    unawaited(_refreshSpinController.repeat());
    try {
      final bundle = await ref.read(fleetApiProvider).getHistoryReplay(
            widget.vehicleId,
            from: _from.toUtc(),
            to: _to.toUtc(),
          );
      if (!mounted || seq != _loadSeq) return;
      final points = effectivePlaybackPoints(bundle);
      if (points.isEmpty) {
        setState(() {
          _loading = false;
          _loadingTripDetail = false;
          _playingFullRange = false;
          _bundle = null;
          _playbackPoints = const [];
          _error = context.l10n.noGpsPositionsWereRecordedFor;
        });
        _refreshSpinController.stop();
        _refreshSpinController.value = 0;
        return;
      }
      _applyReplayBundle(bundle, trip: null, detail: null, fullRange: true);
    } catch (e) {
      if (!mounted || seq != _loadSeq) return;
      setState(() {
        _loading = false;
        _loadingTripDetail = false;
        _error = _friendlyError(e);
      });
      _refreshSpinController.stop();
      _refreshSpinController.value = 0;
    }
  }

  Future<void> _backToTripList() async {
    _clearPlaybackState();
    _loadingTripDetail = false;
    if (_trips.isEmpty) {
      await _load();
    } else if (mounted) {
      setState(() {});
    }
  }

  void _toggleIncludeStops(bool value) {
    setState(() => _showStopMarkers = value);
    _rebuildMapLayers(full: true);
  }

  PlaybackTripMetrics get _tripMetrics => PlaybackTripMetrics.resolve(
        bundle: _bundle,
        selectedTrip: _selectedTrip ?? _tripDetail?.trip,
        stops: _allStops,
        rangeFrom: _from,
        rangeTo: _to,
      );

  String _tripWindowLabel() {
    final metrics = _tripMetrics;
    final trip = _selectedTrip ?? _tripDetail?.trip;
    if (trip != null || _playingFullRange) {
      return '${metrics.timeRangeLabel(timeFmt: _tripTf)} · ${metrics.distanceLabel}';
    }
    return '';
  }

  List<GpsTrip> get _navigableTrips =>
      filterTrips(_trips, TripListFilter.moving);

  int get _selectedTripIndex {
    final trip = _selectedTrip ?? _tripDetail?.trip;
    if (trip == null) return -1;
    final key = trip.tripKey?.trim();
    final list = _navigableTrips;
    if (key != null && key.isNotEmpty) {
      final byKey = list.indexWhere((t) => t.tripKey == key);
      if (byKey >= 0) return byKey;
    }
    return list.indexWhere(
      (t) =>
          t.startTime == trip.startTime &&
          t.endTime == trip.endTime &&
          t.vehicleId == trip.vehicleId,
    );
  }

  Future<void> _goAdjacentTrip(int delta) async {
    final list = _navigableTrips;
    final idx = _selectedTripIndex;
    if (idx < 0 || list.isEmpty) return;
    final next = idx + delta;
    if (next < 0 || next >= list.length) return;
    await _selectTrip(list[next]);
  }

  Future<void> _animateMap(CameraUpdate update) async {
    final map = _map;
    if (map == null || !mounted) return;
    try {
      await map.animateCamera(update);
    } catch (_) {}
  }

  /// Centers on the first playback GPS point once after data + map are ready.
  void _maybeFocusPlaybackStart() {
    if (_didInitialCameraFocus) return;
    if (_map == null) return;
    if (_playbackPoints.isEmpty) return;
    _didInitialCameraFocus = true;
    final first = _playbackPoints.first;
    unawaited(
      _animateMap(
        CameraUpdate.newCameraPosition(
          CameraPosition(
            target: LatLng(first.latitude, first.longitude),
            zoom: 16,
            bearing: first.heading ?? 0,
          ),
        ),
      ),
    );
  }

  String _friendlyError(Object e) {
    if (e is ForbiddenException) {
      return context.l10n.youDoNotHavePermissionTo3;
    }
    final msg = ErrorHandler.message(e);
    final lower = msg.toLowerCase();
    if (lower.contains('403') ||
        lower.contains('forbidden') ||
        lower.contains('do not have permission')) {
      return context.l10n.youDoNotHavePermissionTo3;
    }
    if (e is DioException) {
      final status = e.response?.statusCode;
      final timedOut = e.type == DioExceptionType.receiveTimeout ||
          e.type == DioExceptionType.connectionTimeout ||
          e.type == DioExceptionType.sendTimeout ||
          status == 502 ||
          status == 503 ||
          status == 504;
      if (timedOut) {
        // Long ranges name their stops on first load; those addresses are kept,
        // so a retry of the same range is usually much faster.
        return context.l10n.thisPeriodIsTakingLongerThan;
      }
    }
    return msg;
  }

  Future<void> _shareTextFile({
    required String content,
    required String filename,
    required String mimeType,
    required String subject,
  }) async {
    try {
      // Real file share (share_plus ShareParams / formerly shareXFiles). The
      // trail has exact coordinates, so the file is deleted once shared.
      await ExportFileStore.withTempFile(
        filename,
        content,
        (file) => SharePlus.instance.share(
          ShareParams(
            files: [XFile(file.path, mimeType: mimeType, name: filename)],
            subject: subject,
          ),
        ),
      );
    } catch (_) {
      // Fallback when file share is unavailable on the platform.
      await SharePlus.instance.share(
        ShareParams(text: content, subject: subject),
      );
    }
  }

  Future<void> _fitRoute() async {
    final trail = _bundle?.trailPoints ?? const [];
    if (trail.isEmpty) return;
    if (trail.length == 1) {
      await _animateMap(
        CameraUpdate.newLatLngZoom(
          LatLng(trail.first.latitude, trail.first.longitude),
          16,
        ),
      );
      return;
    }
    var minLat = trail.first.latitude;
    var maxLat = trail.first.latitude;
    var minLng = trail.first.longitude;
    var maxLng = trail.first.longitude;
    for (final p in trail) {
      minLat = minLat < p.latitude ? minLat : p.latitude;
      maxLat = maxLat > p.latitude ? maxLat : p.latitude;
      minLng = minLng < p.longitude ? minLng : p.longitude;
      maxLng = maxLng > p.longitude ? maxLng : p.longitude;
    }
    // Tiny / stationary trails: LatLngBounds is unreliable — zoom to start.
    if ((maxLat - minLat) < 0.0005 && (maxLng - minLng) < 0.0005) {
      await _animateMap(
        CameraUpdate.newLatLngZoom(
          LatLng(trail.first.latitude, trail.first.longitude),
          16,
        ),
      );
      return;
    }
    await _animateMap(
      CameraUpdate.newLatLngBounds(
        LatLngBounds(
          southwest: LatLng(minLat, minLng),
          northeast: LatLng(maxLat, maxLng),
        ),
        48,
      ),
    );
  }

  Future<void> _shareGpx() async {
    final b = _bundle;
    if (b == null || !_canExportReports) return;
    final name = b.vehicle?.vehicleName ?? 'Vehicle ${widget.vehicleId}';
    final gpx = buildGpx(b.trailPoints, name: name);
    final safe = name.replaceAll(RegExp(r'[^\w\-]+'), '_');
    await _shareTextFile(
      content: gpx,
      filename: 'sheikhgo_${safe}_${widget.vehicleId}.gpx',
      mimeType: 'application/gpx+xml',
      subject: 'GPS replay $name',
    );
  }

  Future<void> _shareCsv() async {
    final b = _bundle;
    if (b == null || !_canExportReports) return;
    final name = b.vehicle?.vehicleName ?? 'Vehicle ${widget.vehicleId}';
    final csv = buildCsv(b.trailPoints);
    final safe = name.replaceAll(RegExp(r'[^\w\-]+'), '_');
    await _shareTextFile(
      content: csv,
      filename: 'sheikhgo_${safe}_${widget.vehicleId}.csv',
      mimeType: 'text/csv',
      subject: 'GPS replay CSV $name',
    );
  }

  Future<void> _shareKml() async {
    final b = _bundle;
    if (b == null || !_canExportReports) return;
    final name = b.vehicle?.vehicleName ?? 'Vehicle ${widget.vehicleId}';
    final kml = buildKml(b.trailPoints, name: name);
    final safe = name.replaceAll(RegExp(r'[^\w\-]+'), '_');
    await _shareTextFile(
      content: kml,
      filename: 'sheikhgo_${safe}_${widget.vehicleId}.kml',
      mimeType: 'application/vnd.google-earth.kml+xml',
      subject: 'GPS replay KML $name',
    );
  }

  Future<void> _shareTripReportPdf() async {
    final b = _bundle;
    if (b == null || !_canExportReports) return;
    final name = b.vehicle?.vehicleName ?? 'Vehicle ${widget.vehicleId}';
    final safe = name.replaceAll(RegExp(r'[^\w\-]+'), '_');
    try {
      final bytes = await buildTripReportPdf(
        bundle: b,
        vehicleName: name,
        plate: b.vehicle?.plateNumber ?? '',
        stops: _allStops.isNotEmpty ? _allStops : b.stops,
        events: b.events,
        overspeedKmh: _overspeedKmh,
      );
      final filename = 'sheikhgo_trip_report_${safe}_${widget.vehicleId}.pdf';
      await ExportFileStore.withTempBytes(
        filename,
        bytes,
        (file) => SharePlus.instance.share(
          ShareParams(
            files: [
              XFile(file.path, mimeType: 'application/pdf', name: filename)
            ],
            subject: 'Trip report $name',
          ),
        ),
      );
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            context.l10n.historyPdfFailed(ErrorHandler.message(e)),
          ),
        ),
      );
    }
  }

  /// Read-only playback link (24 h) for someone without a SheikhGo login.
  Future<void> _shareTripLink() async {
    final pts = _playbackPoints;
    if (pts.length < 2 || _sharingLink) return;
    setState(() => _sharingLink = true);
    try {
      final link = await ref.read(fleetApiProvider).createTripShareLink(
            vehicleId: widget.vehicleId,
            from: pts.first.timestamp,
            to: pts.last.timestamp,
          );
      final name = _bundle?.vehicle?.vehicleName ?? 'Vehicle';
      await SharePlus.instance.share(
        ShareParams(
          text: '$name trip playback (link works for 24 hours):\n${link.url}',
          subject: '$name trip playback',
        ),
      );
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(ErrorHandler.message(e))),
      );
    } finally {
      if (mounted) setState(() => _sharingLink = false);
    }
  }

  Future<void> _shareTripReport() async {
    final b = _bundle;
    if (b == null || !_canExportReports) return;
    final name = b.vehicle?.vehicleName ?? 'Vehicle ${widget.vehicleId}';
    final plate = b.vehicle?.plateNumber ?? '';
    final stats = PlaybackStats.fromBundle(b);
    final dist = stats.distanceKm;
    final drive = stats.drivingMinutes;
    final idle = stats.idleMinutes;
    final report = StringBuffer()
      ..writeln('SheikhGo Trip Report')
      ..writeln(name)
      ..writeln(plate)
      ..writeln('Distance: ${formatDistanceKm(dist)}')
      ..writeln('Driving: ${formatDurationMinutes(drive)}')
      ..writeln('Idle: ${formatDurationMinutes(idle)}')
      ..writeln('Stops: ${b.stops.length}')
      ..writeln(
        'Avg / Max: ${stats.avgSpeedKmh.toStringAsFixed(0)} / '
        '${stats.maxSpeedKmh.toStringAsFixed(0)} km/h',
      )
      ..writeln()
      ..writeln(buildTripNarrative(b));
    final safe = name.replaceAll(RegExp(r'[^\w\-]+'), '_');
    await _shareTextFile(
      content: report.toString(),
      filename: 'sheikhgo_trip_report_${safe}_${widget.vehicleId}.txt',
      mimeType: 'text/plain',
      subject: 'Trip report $name',
    );
  }

  void _copyCoords() {
    final p = _playbackPoints.isNotEmpty
        ? _playbackPoints[_index.clamp(0, _playbackPoints.length - 1)]
        : null;
    if (p == null) return;
    unawaited(Clipboard.setData(
      ClipboardData(text: '${p.latitude}, ${p.longitude}'),
    ));
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(context.l10n.coordinatesCopied)),
    );
  }

  void _shareSummary() {
    final b = _bundle;
    if (b == null) return;
    unawaited(
      SharePlus.instance.share(ShareParams(text: buildTripNarrative(b))),
    );
  }

  void _showStopsSheet([HistoryReplayBundle? bundle]) {
    final stops = _allStops.isNotEmpty
        ? _allStops
        : (bundle?.stops ?? _bundle?.stops ?? const <TripStop>[]);
    if (stops.isEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(context.l10n.noStopsInThisRange)),
      );
      return;
    }
    unawaited(showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => DraggableScrollableSheet(
        expand: false,
        initialChildSize: 0.5,
        maxChildSize: 0.9,
        builder: (_, scroll) => FutureBuilder<List<String>>(
          future: _resolveStopAddresses(stops),
          builder: (context, snap) {
            final addresses = snap.data;
            return ListView(
              controller: scroll,
              padding: const EdgeInsets.all(16),
              children: [
                Text(
                  context.l10n.stopsParking(stops.length),
                  style: const TextStyle(
                      fontSize: 18, fontWeight: FontWeight.w800),
                ),
                const SizedBox(height: 12),
                for (var i = 0; i < stops.length; i++)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    leading: CircleAvatar(
                      backgroundColor: stops[i].durationMinutes >= 120
                          ? const Color(0xFFDBEAFE)
                          : const Color(0xFFE0F2FE),
                      child: Icon(
                        stops[i].durationMinutes >= 120
                            ? Icons.local_parking
                            : Icons.pause_circle,
                        color: stops[i].durationMinutes >= 120
                            ? const Color(0xFF1D4ED8)
                            : const Color(0xFF0C4A6E),
                        size: 18,
                      ),
                    ),
                    title: Text(
                      stops[i].durationMinutes >= 120
                          ? context.l10n.parking
                          : context.l10n.stop,
                      style: const TextStyle(fontWeight: FontWeight.w700),
                    ),
                    subtitle: Text(
                      [
                        playbackAddressPrimary(
                          addresses != null && i < addresses.length
                              ? addresses[i]
                              : stops[i].address,
                          lat: stops[i].latitude,
                          lng: stops[i].longitude,
                        ),
                        if (playbackNearbyLine(
                          addresses != null && i < addresses.length
                              ? addresses[i]
                              : stops[i].address,
                        )
                            case final nearby?)
                          nearby,
                        if (playbackAddressSecondary(
                          addresses != null && i < addresses.length
                              ? addresses[i]
                              : stops[i].address,
                        )
                            case final locality?)
                          locality,
                        formatStopWindow(
                          startTime: stops[i].startTime,
                          endTime: stops[i].endTime,
                        ),
                        'Duration: ${formatDurationMinutesCompact(stops[i].durationMinutes)}',
                      ].join('\n'),
                    ),
                    isThreeLine: true,
                    onTap: () {
                      Navigator.pop(ctx);
                      _playStopSegment(i, stopsSource: stops);
                    },
                  ),
              ],
            );
          },
        ),
      ),
    ));
  }

  Future<List<String>> _resolveStopAddresses(List<TripStop> stops) async {
    final out = <String>[];
    for (final s in stops) {
      final inline = s.address?.trim();
      if (inline != null &&
          inline.isNotEmpty &&
          !isCoarsePlaybackAddress(inline)) {
        out.add(inline);
        continue;
      }
      if (!isValidPlaybackCoord(s.latitude, s.longitude)) {
        out.add(formatPlaybackCoords(s.latitude, s.longitude));
        continue;
      }
      final key =
          '${s.latitude.toStringAsFixed(5)},${s.longitude.toStringAsFixed(5)}';
      final cached = _addressCache[key];
      if (cached != null && !isCoarsePlaybackAddress(cached)) {
        out.add(cached);
        continue;
      }
      try {
        // Existing reverse-geocode path — do not forceRefresh (cost control).
        final resolved = await ref.read(fleetApiProvider).reverseGeocode(
              s.latitude,
              s.longitude,
              forceRefresh: false,
            );
        if (resolved != null && resolved.trim().isNotEmpty) {
          final line = resolved.trim();
          _addressCache[key] = line;
          out.add(line);
          continue;
        }
      } catch (_) {}
      out.add(
        inline != null && inline.isNotEmpty
            ? inline
            : formatPlaybackCoords(s.latitude, s.longitude),
      );
    }
    return out;
  }

  void _showAnalyticsSheet() {
    final b = _bundle;
    if (b == null) return;
    unawaited(showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => DraggableScrollableSheet(
        expand: false,
        initialChildSize: 0.55,
        maxChildSize: 0.9,
        builder: (_, scroll) => ListView(
          controller: scroll,
          padding: const EdgeInsets.all(16),
          children: [
            Text(
              context.l10n.tripAnalytics,
              style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
            ),
            const SizedBox(height: 12),
            PlaybackSummaryCard(
              bundle: b,
              selectedTrip: _selectedTrip ?? _tripDetail?.trip,
              stops: _allStops,
            ),
            const SizedBox(height: 12),
            if (_allStops.isNotEmpty)
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.pause_circle_outline),
                title: Text(context.l10n.stopsParking2(_allStops.length)),
                subtitle: Text(context.l10n.openListForAddressTimeAnd),
                trailing: const Icon(Icons.chevron_right),
                onTap: () {
                  Navigator.pop(ctx);
                  _showStopsSheet();
                },
              ),
            if (_canExplainTrip) ...[
              const SizedBox(height: 8),
              SgPrimaryButton(
                label: context.l10n.explainThisTrip,
                icon: Icons.auto_awesome_outlined,
                onPressed: () {
                  Navigator.pop(ctx);
                  unawaited(_showAiNarrative());
                },
              ),
            ],
          ],
        ),
      ),
    ));
  }

  /// Selected trip window (not the list date-range `_from`/`_to`).
  (DateTime from, DateTime to) _insightWindow() {
    final trip = _selectedTrip ?? _tripDetail?.trip;
    if (trip != null) {
      return (trip.startTime, trip.endTime);
    }
    final points = _playbackPoints.isNotEmpty
        ? _playbackPoints
        : (_bundle?.trailPoints ?? const <HistoryReplayPoint>[]);
    if (points.length >= 2) {
      return (points.first.timestamp, points.last.timestamp);
    }
    if (points.length == 1) {
      return (points.first.timestamp, points.first.timestamp);
    }
    return (_from, _to);
  }

  Future<void> _showAiNarrative() async {
    final b = _bundle;
    if (b == null || !_canExplainTrip) return;
    final window = _insightWindow();
    try {
      final insight = await ref.read(fleetApiProvider).getReplayInsights(
            widget.vehicleId,
            from: window.$1.toUtc(),
            to: window.$2.toUtc(),
          );
      if (!mounted) return;
      unawaited(showDialog<void>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(insight.title),
          content: SingleChildScrollView(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(insight.summary),
                if (insight.bullets.isNotEmpty) ...[
                  const SizedBox(height: 12),
                  for (final line in insight.bullets)
                    Padding(
                      padding: const EdgeInsets.only(bottom: 4),
                      child: Text('• $line'),
                    ),
                ],
              ],
            ),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(ctx),
              child: Text(context.l10n.close),
            ),
          ],
        ),
      ));
    } catch (_) {
      if (!mounted) return;
      unawaited(showDialog<void>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(context.l10n.tripSummary),
          content: Text(buildTripNarrative(b)),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(ctx),
              child: Text(context.l10n.close),
            ),
          ],
        ),
      ));
    }
  }

  void _onPlaybackMarkerTap(PlaybackMarkerTap tap) {
    if (_playbackPoints.isEmpty) return;
    if (tap.eventType == 'Stop' && tap.stopIndex != null) {
      _playStopSegment(tap.stopIndex!, stopsSource: _mapStops);
      return;
    }
    final next = tap.playbackIndex.clamp(0, _playbackPoints.length - 1);
    _setIndex(next);
    _showVehicleSheet(
      eventType: tap.eventType,
      eventLabel: tap.eventLabel,
      stopDurationMinutes: tap.stopDurationMinutes,
    );
  }

  Future<String> _resolveAddressLine(HistoryReplayPoint p) async {
    final inline = p.address?.trim();
    final key =
        '${p.latitude.toStringAsFixed(5)},${p.longitude.toStringAsFixed(5)}';
    final cached = _addressCache[key];
    if (cached != null && !isCoarsePlaybackAddress(cached)) return cached;

    // Prefer cache / Nominatim — avoid forceRefresh storms on history open.
    final fallback = (inline != null && inline.isNotEmpty)
        ? inline
        : formatPlaybackCoords(p.latitude, p.longitude);
    try {
      final resolved = await ref.read(fleetApiProvider).reverseGeocode(
            p.latitude,
            p.longitude,
            forceRefresh: false,
          );
      if (resolved != null && resolved.trim().isNotEmpty) {
        final line = resolved.trim();
        _addressCache[key] = line;
        return line;
      }
    } catch (_) {}
    return fallback;
  }

  void _showVehicleSheet({
    String? eventType,
    String? eventLabel,
    int? stopDurationMinutes,
  }) {
    final b = _bundle;
    final p = _playbackPoints.isNotEmpty
        ? _playbackPoints[_index.clamp(0, _playbackPoints.length - 1)]
        : null;
    if (b == null || p == null) return;
    final v = b.vehicle;
    final initialAddress = playbackAddressLine(p);
    final status = _statusForPoint(p).name;
    unawaited(showModalBottomSheet<void>(
      context: context,
      builder: (ctx) => FutureBuilder<String>(
        future: _resolveAddressLine(p),
        initialData: initialAddress,
        builder: (context, snap) {
          final addressLine = snap.data ?? initialAddress;
          return Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  v?.vehicleName ?? context.l10n.vehicle(widget.vehicleId),
                  style: const TextStyle(
                      fontWeight: FontWeight.w800, fontSize: 16),
                ),
                if (v?.plateNumber != null)
                  Text(v!.plateNumber!,
                      style: TextStyle(color: context.sg.textSecondary)),
                if (eventType != null) ...[
                  const SizedBox(height: 8),
                  _infoRow(context.l10n.event, eventLabel ?? eventType),
                  if (stopDurationMinutes != null)
                    _infoRow(
                        context.l10n.stopDuration, '$stopDurationMinutes min'),
                ],
                const SizedBox(height: 12),
                _infoRow(
                  context.l10n.location,
                  playbackAddressPrimary(
                    addressLine,
                    lat: p.latitude,
                    lng: p.longitude,
                  ),
                  multiline: true,
                ),
                if (playbackAddressSecondary(addressLine) case final locality?)
                  _infoRow(context.l10n.area, locality, multiline: true),
                _infoRow(
                  context.l10n.coordinates,
                  formatPlaybackCoords(p.latitude, p.longitude),
                ),
                _infoRow('GPS Time', formatPlaybackDateTime(p.timestamp)),
                _infoRow(context.l10n.speed,
                    '${p.speedKmh.toStringAsFixed(0)} km/h'),
                _infoRow(context.l10n.heading, headingToCardinal(p.heading)),
                _infoRow(context.l10n.status,
                    status[0].toUpperCase() + status.substring(1)),
                _infoRow(
                  context.l10n.ignition,
                  p.ignition == null ? '—' : (p.ignition! ? 'ON' : 'OFF'),
                ),
                if (snap.connectionState == ConnectionState.waiting &&
                    isCoarsePlaybackAddress(addressLine))
                  Padding(
                    padding: const EdgeInsets.only(bottom: 6),
                    child: Text(
                      context.l10n.resolvingExactLocation,
                      style: TextStyle(
                        fontSize: 12,
                        color: context.sg.textMuted,
                      ),
                    ),
                  ),
                TextButton.icon(
                  onPressed: () async {
                    final uri = Uri.parse(
                      'https://www.google.com/maps/search/?api=1&query=${p.latitude},${p.longitude}',
                    );
                    // ignore: deprecated_member_use — share_plus already used; url_launcher preferred
                    await launchUrl(uri, mode: LaunchMode.externalApplication);
                  },
                  icon: const Icon(Icons.map_outlined, size: 18),
                  label: Text(context.l10n.viewOnGoogleMaps),
                  style: TextButton.styleFrom(
                    padding: EdgeInsets.zero,
                    visualDensity: VisualDensity.compact,
                  ),
                ),
                if (p.batteryLevel != null)
                  _infoRow(context.l10n.battery,
                      '${p.batteryLevel!.toStringAsFixed(0)}%'),
                if (p.satellites != null)
                  _infoRow(context.l10n.accuracy, '${p.satellites} satellites'),
              ],
            ),
          );
        },
      ),
    ));
  }

  Widget _infoRow(String label, String value, {bool multiline = false}) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 6),
      child: Row(
        crossAxisAlignment:
            multiline ? CrossAxisAlignment.start : CrossAxisAlignment.center,
        children: [
          SizedBox(
            width: 90,
            child: Text(label, style: TextStyle(color: context.sg.textMuted)),
          ),
          Expanded(
            child: Text(
              value,
              maxLines: multiline ? 4 : 2,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(fontWeight: FontWeight.w600),
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildPlaybackChromeHeader(HistoryReplayBundle b) {
    final hidden = _playing && !_chromeVisible;
    final vehicleAsync = ref.watch(vehicleDetailProvider(widget.vehicleId));
    final name = b.vehicle?.vehicleName ??
        vehicleAsync.valueOrNull?.name ??
        'Vehicle #${widget.vehicleId}';
    final plate =
        b.vehicle?.plateNumber ?? vehicleAsync.valueOrNull?.registrationNumber;
    final metrics = _tripMetrics;
    final dateLabel =
        DateFormat('dd MMM').format(TenantTime.inZone(metrics.startTime));
    final canExport = _canExportReports;

    return AnimatedOpacity(
      opacity: hidden ? 0 : 1,
      duration: const Duration(milliseconds: 220),
      child: IgnorePointer(
        ignoring: hidden,
        child: SafeArea(
          bottom: false,
          child: PlaybackHeader(
            onBack: () => unawaited(_backToTripList()),
            vehicleName: name,
            plateNumber: plate,
            dateLabel: dateLabel,
            onDateTap: () {
              _bumpChromeInteraction();
              if (_playingFullRange) {
                unawaited(_pickCustomRange());
              } else {
                unawaited(_backToTripList());
              }
            },
            moreButton: PopupMenuButton<String>(
              tooltip: context.l10n.moreActions,
              icon: const Icon(Icons.more_vert_rounded),
              onSelected: (selected) {
                switch (selected) {
                  case 'stats':
                    _showAnalyticsSheet();
                  case 'stopsList':
                    _showStopsSheet();
                  case 'stops':
                    _toggleIncludeStops(!_showStopMarkers);
                  case 'trips':
                    unawaited(_backToTripList());
                  case 'full':
                    unawaited(_loadFullRange());
                  case 'text':
                    _shareSummary();
                  case 'report':
                    unawaited(_shareTripReport());
                  case 'pdf':
                    unawaited(_shareTripReportPdf());
                  case 'link':
                    unawaited(_shareTripLink());
                  case 'gpx':
                    unawaited(_shareGpx());
                  case 'kml':
                    unawaited(_shareKml());
                  case 'csv':
                    unawaited(_shareCsv());
                  case 'coords':
                    _copyCoords();
                }
              },
              itemBuilder: (_) => [
                PopupMenuItem(
                  value: 'stats',
                  child: Text(context.l10n.tripStatistics),
                ),
                if (_allStops.isNotEmpty)
                  PopupMenuItem(
                    value: 'stopsList',
                    child: Text(context.l10n.stopsParking3),
                  ),
                PopupMenuItem(
                  value: 'stops',
                  child: Text(
                    _showStopMarkers
                        ? context.l10n.hideStopMarkers
                        : context.l10n.showStopMarkers,
                  ),
                ),
                PopupMenuItem(
                  value: 'trips',
                  child: Text(context.l10n.backToTripList),
                ),
                PopupMenuItem(
                  value: 'full',
                  child: Text(context.l10n.playFullRange),
                ),
                PopupMenuItem(
                  value: 'text',
                  child: Text(context.l10n.shareSummary),
                ),
                PopupMenuItem(
                  value: 'link',
                  child: Text(context.l10n.historyShareTripLink),
                ),
                if (canExport) ...[
                  PopupMenuItem(
                    value: 'pdf',
                    child: Text(context.l10n.historyTripReportPdfMenu),
                  ),
                  PopupMenuItem(
                    value: 'report',
                    child: Text(context.l10n.shareTripReport),
                  ),
                  PopupMenuItem(
                    value: 'gpx',
                    child: Text(context.l10n.exportGpx),
                  ),
                  PopupMenuItem(
                    value: 'kml',
                    child: Text(context.l10n.exportKml),
                  ),
                  PopupMenuItem(
                    value: 'csv',
                    child: Text(context.l10n.exportCsv),
                  ),
                ],
                PopupMenuItem(
                  value: 'coords',
                  child: Text(context.l10n.copyCoordinates),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }

  void _toggleSheetExpanded() {
    _bumpChromeInteraction();
    if (!_sheetController.isAttached) return;
    final target =
        _sheetExtent < _sheetCollapsed + 0.05 ? 0.74 : _sheetCollapsed;
    unawaited(
      _sheetController.animateTo(
        target,
        duration: const Duration(milliseconds: 220),
        curve: Curves.easeOutCubic,
      ),
    );
  }

  /// Events button: open the sheet onto the filters and event list.
  void _openEvents() {
    _bumpChromeInteraction();
    if (!_sheetController.isAttached) return;
    unawaited(
      _sheetController.animateTo(
        0.74,
        duration: const Duration(milliseconds: 240),
        curve: Curves.easeOutCubic,
      ),
    );
  }

  void _onEventFilterSelected(TripEventFilter f) {
    _bumpChromeInteraction();
    setState(() {
      _eventFilter = f;
      if (f == TripEventFilter.stops) {
        _showStopMarkers = true;
      }
      _rebuildMapLayers(full: true);
    });
  }

  Widget _buildBottomSheetContent({
    required ScrollController scrollController,
    required List<HistoryReplayPoint> points,
    required HistoryReplayPoint? current,
    required HistoryReplayBundle? bundle,
    required double distSoFar,
  }) {
    final p = context.sg;
    return NotificationListener<DraggableScrollableNotification>(
      onNotification: (notification) {
        final next = notification.extent;
        if ((next - _sheetExtent).abs() > 0.004) {
          setState(() => _sheetExtent = next);
        }
        return false;
      },
      child: AnimatedOpacity(
        opacity: _chromeVisible || !_playing ? 1 : 0.92,
        duration: const Duration(milliseconds: 220),
        child: Material(
          color: p.card,
          elevation: 12,
          shadowColor: const Color(0x33000000),
          borderRadius: const BorderRadius.vertical(top: Radius.circular(22)),
          clipBehavior: Clip.antiAlias,
          child: SafeArea(
            top: false,
            child: Listener(
              onPointerDown: (_) => _bumpChromeInteraction(),
              child: ListView(
                controller: scrollController,
                padding: const EdgeInsets.fromLTRB(14, 8, 14, 16),
                children: _bottomPanelChildren(
                  points: points,
                  current: current,
                  bundle: bundle,
                  distSoFar: distSoFar,
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }

  List<Widget> _bottomPanelChildren({
    required List<HistoryReplayPoint> points,
    required HistoryReplayPoint? current,
    required HistoryReplayBundle? bundle,
    required double distSoFar,
    bool sidePanel = false,
  }) {
    final p = context.sg;
    final metrics = _tripMetrics;
    final expanded = sidePanel || _sheetExtent > _sheetCollapsed + 0.05;
    final tripIdx = _selectedTripIndex;
    final nav = _navigableTrips;
    final clock = _virtualTime ?? current?.timestamp;
    final limit = _overspeedKmh;
    _ensureActivity();
    final byActivity = activityMinutes(points, overspeedKmh: limit);
    final idleMin = metrics.idleMinutes > 0
        ? metrics.idleMinutes
        : byActivity[PlaybackActivity.idle]!;
    // Traccar's summary can report 0 driving minutes for a short trip that
    // clearly moved; fall back to the time the fixes show the vehicle moving.
    final drivingFromPoints = byActivity[PlaybackActivity.moving]! +
        byActivity[PlaybackActivity.slow]! +
        byActivity[PlaybackActivity.overspeed]!;
    final drivingLabel = metrics.movingMinutes > 0
        ? metrics.movingLabel
        : formatDurationMinutesCompact(drivingFromPoints);
    final over = metrics.maxSpeedKmh >= limit;
    // Short phones keep the chart for the expanded sheet; scrubber and
    // controls always stay in the resting sheet.
    final showChart =
        sidePanel || expanded || MediaQuery.sizeOf(context).height >= 700;
    final fraction = _playheadFraction;
    final first = points.isEmpty ? null : points.first.timestamp;
    final last = points.isEmpty ? null : points.last.timestamp;
    final eventCount = _filteredEvents.length +
        (_eventFilter == TripEventFilter.all ? _allStops.length : 0);

    Widget tripNav(IconData icon, String tip, bool enabled, VoidCallback go) =>
        IconButton(
          tooltip: tip,
          onPressed: enabled
              ? () {
                  _bumpChromeInteraction();
                  go();
                }
              : null,
          icon: Icon(icon, size: 20),
          visualDensity: VisualDensity.compact,
          constraints: const BoxConstraints(minWidth: 40, minHeight: 40),
        );

    return [
      if (!sidePanel)
        GestureDetector(
          behavior: HitTestBehavior.opaque,
          onTap: _toggleSheetExpanded,
          child: Center(
            child: Container(
              width: 40,
              height: 4,
              margin: const EdgeInsets.only(bottom: 6),
              decoration: BoxDecoration(
                color: p.border,
                borderRadius: BorderRadius.circular(4),
              ),
            ),
          ),
        ),
      // Trip identity + previous / next trip.
      Row(
        children: [
          if (tripIdx >= 0 && nav.length > 1)
            tripNav(Icons.chevron_left_rounded, 'Previous trip', tripIdx > 0,
                () => unawaited(_goAdjacentTrip(-1))),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  tripIdx >= 0 && nav.isNotEmpty
                      ? 'Trip ${tripIdx + 1} of ${nav.length}'
                      : (_playingFullRange
                          ? 'Full range'
                          : context.l10n.tripHistory),
                  style: TextStyle(
                    fontWeight: FontWeight.w800,
                    fontSize: 13,
                    color: p.textPrimary,
                  ),
                ),
                Text(
                  _tripWindowLabel(),
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(fontSize: 11, color: p.textSecondary),
                ),
              ],
            ),
          ),
          if (tripIdx >= 0 && nav.length > 1)
            tripNav(Icons.chevron_right_rounded, 'Next trip',
                tripIdx < nav.length - 1, () => unawaited(_goAdjacentTrip(1))),
          if (_canExportReports)
            IconButton(
              tooltip: context.l10n.historyTripReportPdf,
              onPressed: () => unawaited(_shareTripReportPdf()),
              icon: const Icon(Icons.picture_as_pdf_outlined, size: 20),
              color: AppColors.primary,
              constraints: const BoxConstraints(minWidth: 40, minHeight: 40),
            ),
          if (!sidePanel)
            IconButton(
              tooltip: expanded ? 'Collapse' : 'Expand',
              onPressed: _toggleSheetExpanded,
              icon: Icon(
                expanded ? Icons.expand_more : Icons.expand_less,
                color: p.textSecondary,
              ),
              constraints: const BoxConstraints(minWidth: 40, minHeight: 40),
            ),
        ],
      ),
      const SizedBox(height: 8),
      // KPIs.
      Row(
        children: [
          _kpi(metrics.distanceLabel, context.l10n.distance),
          _kpi(drivingLabel, 'Driving'),
          _kpi(formatDurationMinutesCompact(idleMin), 'Idle',
              color: idleMin > 0 ? const Color(0xFFB54708) : null,
              tint: idleMin > 0 ? const Color(0xFFF59E0B) : null),
          _kpi(metrics.maxSpeedLabel, 'Max speed',
              color: over ? const Color(0xFFDC2626) : null,
              tint: over ? const Color(0xFFDC2626) : null),
        ],
      ),
      if (showChart) ...[
        const SizedBox(height: 10),
        PlaybackSpeedChart(
          points: points,
          cursorFraction: fraction,
          overspeedKmh: limit,
          onSeek: _seekFraction,
          onSeekStart: _stopPlay,
          onSeekEnd: _bumpChromeInteraction,
        ),
      ],
      const SizedBox(height: 4),
      PlaybackActivityBar(
        spans: _activitySpans,
        ticks: eventTicks(points, _filteredEvents, _mapStops),
        fraction: fraction,
        onSeek: _seekFraction,
        onSeekStart: _stopPlay,
        onSeekEnd: _bumpChromeInteraction,
      ),
      if (first != null && last != null && clock != null)
        Row(
          children: [
            Text(formatPlaybackClock(first),
                style: TextStyle(fontSize: 11, color: p.textMuted)),
            Expanded(
              child: Text(
                '${formatPlaybackClock(clock)} · '
                '${_fmtElapsed(clock.difference(first))} / ${_fmtElapsed(last.difference(first))}',
                textAlign: TextAlign.center,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontSize: 11,
                  fontWeight: FontWeight.w800,
                  color: p.textPrimary,
                ),
              ),
            ),
            Text(formatPlaybackClock(last),
                style: TextStyle(fontSize: 11, color: p.textMuted)),
          ],
        ),
      const SizedBox(height: 10),
      PlaybackControlBar(
        playing: _playing,
        atEnd: !_playing && points.isNotEmpty && _index >= points.length - 1,
        speed: _speed,
        eventCount: eventCount,
        onPlayPause: _togglePlay,
        onSpeed: (s) {
          _bumpChromeInteraction();
          _playbackController.setSpeed(s);
        },
        onPrevEvent: () => _jumpEvent(-1),
        onNextEvent: () => _jumpEvent(1),
        onEvents: sidePanel ? _bumpChromeInteraction : _openEvents,
      ),
      if (expanded) ...[
        const SizedBox(height: 14),
        Row(
          children: [
            Expanded(
              child: OutlinedButton.icon(
                onPressed:
                    _sharingLink ? null : () => unawaited(_shareTripLink()),
                icon: const Icon(Icons.link_rounded, size: 18),
                label: Text(context.l10n.historyShareTripLink),
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size.fromHeight(44),
                ),
              ),
            ),
            if (_canExportReports) ...[
              const SizedBox(width: 8),
              Expanded(
                child: FilledButton.icon(
                  onPressed: () => unawaited(_shareTripReportPdf()),
                  icon: const Icon(Icons.picture_as_pdf_outlined, size: 18),
                  label: Text(context.l10n.historyTripReportPdf),
                  style: FilledButton.styleFrom(
                    minimumSize: const Size.fromHeight(44),
                  ),
                ),
              ),
            ],
          ],
        ),
      ],
      if (expanded) ...[
        const SizedBox(height: 14),
        Text(
          context.l10n.eventFilters,
          style: TextStyle(
            fontWeight: FontWeight.w800,
            fontSize: 12,
            color: p.textSecondary,
          ),
        ),
        const SizedBox(height: 8),
        PlaybackEventFilters(
          selected: _eventFilter,
          onSelected: _onEventFilterSelected,
        ),
        const SizedBox(height: 14),
        if (bundle != null)
          PlaybackSummaryCard(
            bundle: bundle,
            selectedTrip: _selectedTrip ?? _tripDetail?.trip,
            stops: _allStops,
          ),
        const SizedBox(height: 14),
        Row(
          children: [
            Text(
              context.l10n.eventTimeline,
              style: TextStyle(
                fontWeight: FontWeight.w800,
                fontSize: 13,
                color: p.textPrimary,
              ),
            ),
            const Spacer(),
            TextButton(
              onPressed: () => _showStopsSheet(bundle),
              child: Text(context.l10n.stops(metrics.stopCount)),
            ),
          ],
        ),
        PlaybackEventList(
          playback: points,
          stops: _eventFilter == TripEventFilter.stops ||
                  _eventFilter == TripEventFilter.all
              ? _allStops
              : const [],
          events: _filteredEvents,
          onJump: (i) {
            _bumpChromeInteraction();
            _setIndex(i);
          },
          vertical: true,
          maxItems: 40,
        ),
        const SizedBox(height: 8),
        Row(
          children: [
            Expanded(
              child: Text(
                _follow ? context.l10n.followVehicle : context.l10n.freePan,
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: FontWeight.w600,
                  color: p.textPrimary,
                ),
              ),
            ),
            Switch.adaptive(
              value: _follow,
              onChanged: (v) {
                _bumpChromeInteraction();
                setState(() => _follow = v);
              },
            ),
          ],
        ),
        if (current != null) ...[
          _infoRow(context.l10n.heading, headingToCardinal(current.heading)),
          _infoRow(context.l10n.address, playbackAddressLine(current)),
          _infoRow(
            context.l10n.avgMax,
            '${metrics.avgSpeedLabel} / ${metrics.maxSpeedLabel}',
          ),
        ],
      ],
    ];
  }

  /// Trip stat tile: tinted card, big value, small label. [tint] colours the
  /// card for values that need a look (idle time, speed over the limit).
  Widget _kpi(String value, String label, {Color? color, Color? tint}) {
    final p = context.sg;
    return Expanded(
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 3),
        child: Container(
          padding: const EdgeInsets.fromLTRB(9, 8, 6, 8),
          decoration: BoxDecoration(
            color: tint != null ? tint.withValues(alpha: 0.10) : p.chipBg,
            borderRadius: BorderRadius.circular(10),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              FittedBox(
                fit: BoxFit.scaleDown,
                alignment: Alignment.centerLeft,
                child: Text(
                  value,
                  maxLines: 1,
                  style: TextStyle(
                    fontWeight: FontWeight.w800,
                    fontSize: 15,
                    color: color ?? p.textPrimary,
                  ),
                ),
              ),
              Text(
                label,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontSize: 10.5,
                  fontWeight: FontWeight.w600,
                  color: p.textMuted,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }


  static String _fmtElapsed(Duration d) {
    if (d.isNegative) return '00:00';
    final t = d.inSeconds;
    final h = t ~/ 3600;
    final m = (t % 3600) ~/ 60;
    final sec = t % 60;
    String two(int v) => v.toString().padLeft(2, '0');
    return h > 0 ? '${two(h)}:${two(m)}:${two(sec)}' : '${two(m)}:${two(sec)}';
  }

  Widget _buildTripListBody() {
    final vehicleAsync = ref.watch(vehicleDetailProvider(widget.vehicleId));
    final vehicleName = vehicleAsync.valueOrNull?.name ??
        _trips.firstOrNull?.vehicleName ??
        'Vehicle #${widget.vehicleId}';
    final plate = vehicleAsync.valueOrNull?.registrationNumber ??
        _trips.firstOrNull?.plateNumber ??
        '';
    final visibleTrips = filterTrips(_trips, _tripFilter);
    final rangeSummary = tripRangeSummaryLabel(_trips);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 8, 12, 0),
          child: _DateBar(
            from: _from,
            to: _to,
            preset: _preset,
            presetLabel: _presetLabel(_preset),
            onPreset: (p) {
              if (p == _HistoryPreset.custom) {
                unawaited(_pickCustomRange());
              } else {
                _applyPreset(p);
              }
            },
          ),
        ),
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 10, 12, 0),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              SegmentedButton<TripListFilter>(
                segments: [
                  ButtonSegment(
                    value: TripListFilter.moving,
                    label: Text(context.l10n.motion),
                    tooltip: tripFilterTooltip(TripListFilter.moving),
                  ),
                  ButtonSegment(
                    value: TripListFilter.stops,
                    label: Text(context.l10n.stops2),
                    tooltip: tripFilterTooltip(TripListFilter.stops),
                  ),
                  ButtonSegment(
                    value: TripListFilter.all,
                    label: Text(context.l10n.all),
                    tooltip: tripFilterTooltip(TripListFilter.all),
                  ),
                ],
                selected: {_tripFilter},
                onSelectionChanged: (next) {
                  if (next.isEmpty) return;
                  setState(() => _tripFilter = next.first);
                },
                style: ButtonStyle(
                  visualDensity: VisualDensity.compact,
                  textStyle: WidgetStateProperty.all(
                    const TextStyle(fontWeight: FontWeight.w700, fontSize: 13),
                  ),
                  foregroundColor: WidgetStateProperty.resolveWith((states) {
                    if (states.contains(WidgetState.selected)) {
                      return Colors.white;
                    }
                    return context.sg.textPrimary;
                  }),
                  backgroundColor: WidgetStateProperty.resolveWith((states) {
                    if (states.contains(WidgetState.selected)) {
                      return AppColors.primary;
                    }
                    return Colors.white;
                  }),
                  side: WidgetStateProperty.resolveWith((states) {
                    if (states.contains(WidgetState.selected)) {
                      return const BorderSide(color: AppColors.primary);
                    }
                    return BorderSide(color: context.sg.border, width: 1.2);
                  }),
                ),
                showSelectedIcon: false,
              ),
              const SizedBox(height: 6),
              Text(
                tripFilterHelperText(_tripFilter),
                style: TextStyle(
                  fontSize: 11,
                  color: context.sg.textSecondary,
                  height: 1.35,
                  fontWeight: FontWeight.w500,
                ),
              ),
            ],
          ),
        ),
        if (!_loading && _trips.isNotEmpty) ...[
          if (rangeSummary.isNotEmpty)
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 10, 16, 0),
              child: Container(
                width: double.infinity,
                padding:
                    const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                decoration: BoxDecoration(
                  color: AppColors.primary.withValues(alpha: 0.06),
                  borderRadius: BorderRadius.circular(AppRadii.md),
                  border: Border.all(
                    color: AppColors.primary.withValues(alpha: 0.14),
                  ),
                ),
                child: Text(
                  rangeSummary,
                  style: const TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w700,
                    color: AppColors.primary,
                  ),
                ),
              ),
            ),
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 6, 16, 2),
            child: Text(
              tripFilterCountLabel(
                visible: visibleTrips.length,
                total: _trips.length,
                filter: _tripFilter,
              ),
              style: TextStyle(
                fontSize: 12,
                fontWeight: FontWeight.w600,
                color: context.sg.textSecondary,
              ),
            ),
          ),
        ],
        Expanded(
          child: _loading
              ? Center(
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      const SizedBox(
                        width: 16,
                        height: 16,
                        child: CircularProgressIndicator(strokeWidth: 2),
                      ),
                      const SizedBox(width: 10),
                      Text(context.l10n.loadingTrips),
                    ],
                  ),
                )
              : visibleTrips.isEmpty
                  ? Center(
                      child: Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 24),
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Text(
                              _trips.isEmpty
                                  ? context.l10n.noTripsFound
                                  : _tripFilter == TripListFilter.moving
                                      ? context.l10n.noMotionTripsInThisRange
                                      : _tripFilter == TripListFilter.stops
                                          ? context.l10n.noStopsInThisRange
                                          : context.l10n.noTripsInThisRange,
                              textAlign: TextAlign.center,
                              style: const TextStyle(
                                fontWeight: FontWeight.w700,
                                fontSize: 16,
                              ),
                            ),
                            const SizedBox(height: 8),
                            Text(
                              _trips.isEmpty
                                  ? context.l10n.thereAreNoTripsForSelected
                                  : context.l10n.tryAllOrChooseWiderDate,
                              textAlign: TextAlign.center,
                              style: TextStyle(
                                color: context.sg.textSecondary,
                                fontSize: 13,
                              ),
                            ),
                            const SizedBox(height: 16),
                            if (_trips.isEmpty)
                              OutlinedButton.icon(
                                onPressed: _loading ? null : _loadFullRange,
                                icon: const Icon(Icons.timeline_rounded),
                                label: Text(context.l10n.playFullRange),
                              )
                            else
                              OutlinedButton(
                                onPressed: () => setState(
                                  () => _tripFilter = TripListFilter.all,
                                ),
                                child: Text(context.l10n.showAllTrips),
                              ),
                          ],
                        ),
                      ),
                    )
                  : RefreshIndicator(
                      onRefresh: _load,
                      child: Builder(
                        builder: (context) {
                          // Day headers (Today / Yesterday / date) so a long
                          // range reads as days, not one endless list.
                          final groups = groupTripsByDay(
                            visibleTrips,
                            TenantTime.inZone,
                          );
                          final rows = <Widget>[];
                          for (final g in groups) {
                            rows.add(_TripDayHeader(group: g));
                            for (final t in g.trips) {
                              rows.add(
                                Padding(
                                  padding: const EdgeInsets.only(bottom: 6),
                                  child: _TripListCard(
                                    trip: t,
                                    vehicleName: t.vehicleName ?? vehicleName,
                                    plate: t.plateNumber ?? plate,
                                    // Single-vehicle history — hide redundant
                                    // header chrome.
                                    showVehicleHeader: false,
                                    overspeedKmh: _overspeedKmh,
                                    onTap: () => unawaited(_selectTrip(t)),
                                  ),
                                ),
                              );
                            }
                          }
                          return ListView(
                            // Extra top padding so the first card is not
                            // clipped under the filters.
                            padding: const EdgeInsets.fromLTRB(16, 12, 16, 28),
                            children: rows,
                          );
                        },
                      ),
                    ),
        ),
      ],
    );
  }

  @override
  Widget build(BuildContext context) {
    final canView = ref.watch(fleetSessionProvider)?.hasPermission(
              FleetPermissions.gpsView,
            ) ??
        false;
    if (!canView) {
      return Scaffold(
        backgroundColor: context.sg.surface,
        appBar: AppBar(title: Text(context.l10n.tripHistory)),
        body: SgEmptyState(
          icon: Icons.lock_outline_rounded,
          title: context.l10n.gpsAccessRequired,
          subtitle: context.l10n.youDoNotHavePermissionTo,
        ),
      );
    }

    final b = _bundle;
    final points = _playbackPoints;
    final current =
        points.isEmpty ? null : points[_index.clamp(0, points.length - 1)];
    final distSoFar = _distSoFar;

    final showContent = !_loading && _error == null && points.isNotEmpty;
    final inList = _inTripList;
    final palette = context.sg;
    return Scaffold(
      backgroundColor: inList ? palette.surface : Colors.black,
      appBar: inList
          ? AppBar(
              title: Text(context.l10n.tripHistory),
              actions: [
                PopupMenuButton<String>(
                  icon: const Icon(Icons.more_vert),
                  onSelected: (selected) {
                    switch (selected) {
                      case 'full':
                        unawaited(_loadFullRange());
                    }
                  },
                  itemBuilder: (_) => [
                    PopupMenuItem(
                      value: 'full',
                      child: Text(context.l10n.playFullRange),
                    ),
                  ],
                ),
                IconButton(
                  tooltip: context.l10n.refresh,
                  icon: RotationTransition(
                    turns: _refreshSpinController,
                    child: const Icon(Icons.refresh_rounded),
                  ),
                  onPressed: _loading ? null : () => unawaited(_load()),
                ),
              ],
            )
          : null,
      body: _error != null
          ? (_error!.toLowerCase().contains('permission')
              ? SgEmptyState(
                  icon: Icons.lock_outline_rounded,
                  title: context.l10n.accessDenied,
                  subtitle: _error,
                  actionLabel: _loading ? null : context.l10n.retry,
                  onAction: _loading
                      ? null
                      : () => unawaited(inList ? _load() : _backToTripList()),
                )
              : Center(
                  child: Padding(
                    padding: const EdgeInsets.all(20),
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Text(_error!, textAlign: TextAlign.center),
                        const SizedBox(height: 12),
                        FilledButton.icon(
                          onPressed: _loading
                              ? null
                              : () => unawaited(
                                    inList ? _load() : _backToTripList(),
                                  ),
                          icon: const Icon(Icons.refresh_rounded),
                          label: Text(context.l10n.retry),
                        ),
                      ],
                    ),
                  ),
                ))
          : inList
              ? _buildTripListBody()
              : points.isEmpty && _loading
                  ? Center(
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          const SizedBox(
                            width: 16,
                            height: 16,
                            child: CircularProgressIndicator(strokeWidth: 2),
                          ),
                          const SizedBox(width: 10),
                          Text(context.l10n.loadingTrip),
                        ],
                      ),
                    )
                  : points.isEmpty && !_loading
                      ? Center(
                          child: Padding(
                            padding: const EdgeInsets.symmetric(horizontal: 20),
                            child: Column(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                Text(
                                  context.l10n.noGpsPointsForThisTrip,
                                  textAlign: TextAlign.center,
                                ),
                                const SizedBox(height: 12),
                                FilledButton(
                                  onPressed: () => unawaited(_backToTripList()),
                                  child: Text(context.l10n.backToTrips),
                                ),
                              ],
                            ),
                          ),
                        )
                      : LayoutBuilder(
                          builder: (context, outer) {
                            // Tablet, or a phone on its side: map and panel
                            // side by side instead of a bottom sheet.
                            final side = outer.maxWidth >= 900 ||
                                (outer.maxWidth >= 640 &&
                                    outer.maxWidth > outer.maxHeight);
                            final panelWidth = side
                                ? (outer.maxWidth * 0.36).clamp(340.0, 420.0)
                                : 0.0;
                            final map = LayoutBuilder(
                              builder: (context, constraints) =>
                                  _buildPlaybackMapStack(
                                constraints: constraints,
                                side: side,
                                points: points,
                                current: current,
                                b: b,
                                distSoFar: distSoFar,
                                showContent: showContent,
                                palette: palette,
                              ),
                            );
                            if (!side) return map;
                            return Row(
                              children: [
                                Expanded(child: map),
                                SizedBox(
                                  width: panelWidth,
                                  child: Material(
                                    color: palette.card,
                                    elevation: 8,
                                    child: SafeArea(
                                      left: false,
                                      child: ListView(
                                        padding: const EdgeInsets.fromLTRB(
                                            16, 12, 16, 16),
                                        children: _bottomPanelChildren(
                                          points: points,
                                          current: current,
                                          bundle: b,
                                          distSoFar: distSoFar,
                                          sidePanel: true,
                                        ),
                                      ),
                                    ),
                                  ),
                                ),
                              ],
                            );
                          },
                        ),
    );
  }

  Widget _buildPlaybackMapStack({
    required BoxConstraints constraints,
    required bool side,
    required List<HistoryReplayPoint> points,
    required HistoryReplayPoint? current,
    required HistoryReplayBundle? b,
    required double distSoFar,
    required bool showContent,
    required SgPalette palette,
  }) {
    // Resting sheet: tall enough for KPIs, chart,
    // scrubber and controls (chart hidden < 700 px).
    final restPx = MediaQuery.sizeOf(context).height >= 700 ? 318.0 : 236.0;
    final bottomInset = MediaQuery.paddingOf(context).bottom;
    _sheetCollapsed =
        ((restPx + bottomInset) / constraints.maxHeight).clamp(0.26, 0.6);
    final fabBottom = side
        ? 16.0
        : constraints.maxHeight *
                (_sheetExtent > _sheetCollapsed
                    ? _sheetExtent
                    : _sheetCollapsed) +
            12;
    final pos = _pulseScreenPos;
    return Stack(
      key: _mapStackKey,
      children: [
        Positioned.fill(
          child: GoogleMap(
            key: ValueKey(
              '${widget.vehicleId}_${_selectedTrip?.tripKey ?? _from.millisecondsSinceEpoch}_$_playingFullRange',
            ),
            mapType: _mapType,
            initialCameraPosition: CameraPosition(
              target: LatLng(
                points.first.latitude,
                points.first.longitude,
              ),
              zoom: 13,
            ),
            polylines: _polylines,
            markers: _markers,
            myLocationButtonEnabled: false,
            zoomControlsEnabled: false,
            zoomGesturesEnabled: true,
            scrollGesturesEnabled: true,
            rotateGesturesEnabled: true,
            tiltGesturesEnabled: true,
            mapToolbarEnabled: false,
            onMapCreated: (c) {
              _map = c;
              _pulseScreenPos = null;
              _didInitialCameraFocus = false;
              _maybeFocusPlaybackStart();
              _schedulePulseSync();
            },
            onCameraMove: (_) => _schedulePulseSync(),
            onCameraIdle: () {
              _schedulePulseSync();
            },
            onTap: _onMapTap,
          ),
        ),
        if (_displayPosition != null && current != null)
          Positioned.fill(
            child: PulseVehicleOverlay(
              screenPosition: _pulseScreenPos,
              status: _statusForPoint(current),
              headingDegrees: _displayHeading ?? current.heading ?? 0,
              visible: true,
              showDisc: false,
            ),
          ),
        if (b != null)
          Positioned(
            left: 10,
            right: 10,
            top: 0,
            child: _buildPlaybackChromeHeader(b),
          ),
        if (b != null && current != null)
          Positioned(
            // Above-right of the vehicle; corner until
            // the marker's screen position is known.
            left: pos == null
                ? null
                : (pos.dx + 22).clamp(8.0, constraints.maxWidth - 228),
            right: pos == null ? 12 : null,
            // Below the legend row at the top.
            top: pos == null
                ? MediaQuery.paddingOf(context).top + 100
                : (pos.dy - 70).clamp(MediaQuery.paddingOf(context).top + 100,
                    constraints.maxHeight - 80),
            child: AnimatedOpacity(
              opacity: _playing && !_chromeVisible ? 0.85 : 1,
              duration: const Duration(milliseconds: 220),
              child: IgnorePointer(
                child: PlaybackPointCard(
                  point: current,
                  time: _virtualTime ?? current.timestamp,
                  overspeedKmh: _overspeedKmh,
                ),
              ),
            ),
          ),
        if (b != null)
          Positioned(
            left: 12,
            right: 120,
            top: MediaQuery.paddingOf(context).top + 64,
            child: AnimatedOpacity(
              opacity: _chromeVisible ? 1 : 0,
              duration: const Duration(milliseconds: 220),
              child: IgnorePointer(
                child: _buildActivityLegend(),
              ),
            ),
          ),
        if (showContent && !side)
          DraggableScrollableSheet(
            controller: _sheetController,
            initialChildSize: _sheetCollapsed,
            minChildSize: _sheetCollapsed,
            maxChildSize: 0.86,
            snap: true,
            snapSizes: const [0.74],
            builder: (context, scrollController) {
              return _buildBottomSheetContent(
                scrollController: scrollController,
                points: points,
                current: current,
                bundle: b,
                distSoFar: distSoFar,
              );
            },
          ),
        // FABs sit above the sheet so controls receive taps.
        PlaybackMapFabs(
          bottom: fabBottom,
          visible: _chromeVisible || !_playing,
          mapType: _mapType,
          onZoomIn: () => unawaited(_zoomBy(1)),
          onZoomOut: () => unawaited(_zoomBy(-1)),
          onCenter: () => unawaited(_centerOnVehicle()),
          onMapType: (t) {
            _bumpChromeInteraction();
            setState(() => _mapType = t);
          },
          onFitRoute: () {
            _bumpChromeInteraction();
            unawaited(_fitRoute());
          },
        ),
        if (_loading)
          Center(
            child: Container(
              padding: const EdgeInsets.symmetric(
                horizontal: 14,
                vertical: 10,
              ),
              decoration: BoxDecoration(
                color: palette.card.withValues(alpha: 0.94),
                borderRadius: BorderRadius.circular(12),
                border: Border.all(color: palette.border),
              ),
              child: Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  const SizedBox(
                    width: 16,
                    height: 16,
                    child: CircularProgressIndicator(
                      strokeWidth: 2,
                    ),
                  ),
                  const SizedBox(width: 10),
                  Text(
                    context.l10n.loading,
                    style: TextStyle(
                      color: palette.textPrimary,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ],
              ),
            ),
          ),
      ],
    );
  }

  /// Route colour key (matches the speed-coloured polyline and activity bar).
  Widget _buildActivityLegend() {
    final p = context.sg;
    Widget chip(PlaybackActivity a) => Container(
          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 5),
          decoration: BoxDecoration(
            color: p.card.withValues(alpha: 0.96),
            borderRadius: BorderRadius.circular(999),
            boxShadow: const [
              BoxShadow(
                  color: Color(0x1F0F172A),
                  blurRadius: 8,
                  offset: Offset(0, 2)),
            ],
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Container(
                width: 8,
                height: 8,
                decoration: BoxDecoration(
                  color: playbackActivityColor(a),
                  shape: BoxShape.circle,
                ),
              ),
              const SizedBox(width: 5),
              Text(
                playbackActivityLabel(a),
                style: TextStyle(
                  fontSize: 10,
                  fontWeight: FontWeight.w600,
                  color: p.textSecondary,
                ),
              ),
            ],
          ),
        );
    return Wrap(
      spacing: 6,
      runSpacing: 6,
      children: [
        chip(PlaybackActivity.moving),
        chip(PlaybackActivity.slow),
        chip(PlaybackActivity.overspeed),
        if (_idleSpans.isNotEmpty) chip(PlaybackActivity.idle),
      ],
    );
  }
}

class _DateBar extends StatelessWidget {
  const _DateBar({
    required this.from,
    required this.to,
    required this.preset,
    required this.presetLabel,
    required this.onPreset,
  });

  final DateTime from;
  final DateTime to;
  final _HistoryPreset preset;
  final String presetLabel;
  final ValueChanged<_HistoryPreset> onPreset;

  @override
  Widget build(BuildContext context) {
    // Compact 12h strings reduce AM/PM wrap on narrow phones.
    final rangeFmt = DateFormat('dd MMM, h:mma');
    return Material(
      color: context.sg.card,
      borderRadius: BorderRadius.circular(AppRadii.md),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(8, 4, 4, 4),
        child: Row(
          children: [
            PopupMenuButton<_HistoryPreset>(
              onSelected: onPreset,
              itemBuilder: (_) => [
                PopupMenuItem(
                    value: _HistoryPreset.today,
                    child: Text(context.l10n.today2)),
                PopupMenuItem(
                  value: _HistoryPreset.yesterday,
                  child: Text(context.l10n.yesterday),
                ),
                PopupMenuItem(
                  value: _HistoryPreset.hours24,
                  child: Text(context.l10n.last24Hours),
                ),
                PopupMenuItem(
                  value: _HistoryPreset.days3,
                  child: Text(context.l10n.last3Days),
                ),
                PopupMenuItem(
                  value: _HistoryPreset.days7,
                  child: Text(context.l10n.last7Days),
                ),
                PopupMenuItem(
                  value: _HistoryPreset.hours6,
                  child: Text(context.l10n.last6Hours),
                ),
                PopupMenuItem(
                  value: _HistoryPreset.custom,
                  child: Text(context.l10n.customRange),
                ),
              ],
              child: Container(
                padding:
                    const EdgeInsets.symmetric(horizontal: 10, vertical: 10),
                decoration: BoxDecoration(
                  color: context.sg.surface,
                  borderRadius: BorderRadius.circular(AppRadii.md),
                  border: Border.all(color: context.sg.border),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(Icons.calendar_today_outlined, size: 16),
                    const SizedBox(width: 6),
                    Text(
                      presetLabel,
                      style: const TextStyle(
                        fontWeight: FontWeight.w700,
                        fontSize: 13,
                      ),
                    ),
                    const SizedBox(width: 2),
                    const Icon(Icons.expand_more, size: 18),
                  ],
                ),
              ),
            ),
            const SizedBox(width: 8),
            Expanded(
              child: Text(
                '${rangeFmt.format(TenantTime.inZone(from))} → ${rangeFmt.format(TenantTime.inZone(to))}',
                textAlign: TextAlign.end,
                maxLines: 1,
                softWrap: false,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  color: context.sg.textSecondary,
                  fontSize: 11,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Day separator above each day's trips: Today / Yesterday / date, with that
/// day's trip count and distance.
class _TripDayHeader extends StatelessWidget {
  const _TripDayHeader({required this.group});

  final TripDayGroup group;

  @override
  Widget build(BuildContext context) {
    final p = context.sg;
    final moving = group.movingCount;
    final stops = group.trips.length - moving;
    final parts = [
      if (moving > 0) '$moving ${moving == 1 ? 'trip' : 'trips'}',
      if (stops > 0) '$stops ${stops == 1 ? 'stop' : 'stops'}',
      if (group.distanceKm > 0) '${group.distanceKm.toStringAsFixed(1)} km',
    ];
    return Padding(
      padding: const EdgeInsets.only(top: 6, bottom: 8),
      child: Row(
        children: [
          Text(
            tripDayLabel(group.day),
            style: TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w800,
              color: p.textPrimary,
            ),
          ),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              parts.join(' · '),
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontSize: 11,
                fontWeight: FontWeight.w600,
                color: p.textMuted,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _TripListCard extends StatelessWidget {
  const _TripListCard({
    required this.trip,
    required this.vehicleName,
    required this.plate,
    required this.onTap,
    this.showVehicleHeader = true,
    this.overspeedKmh = defaultOverspeedKmh,
  });

  final GpsTrip trip;
  final String vehicleName;
  final String plate;
  final VoidCallback onTap;

  /// Threshold that turns the Max stat red — the vehicle's own rule when known.
  final double overspeedKmh;

  /// When false (single-vehicle history), skip redundant plate/name header.
  final bool showVehicleHeader;

  @override
  Widget build(BuildContext context) {
    final start = TenantTime.inZone(trip.startTime);
    final end = TenantTime.inZone(trip.endTime);
    final sameDay = start.year == end.year &&
        start.month == end.month &&
        start.day == end.day;
    final dayFmt = DateFormat('dd MMM');
    // Compact AM/PM (no space) to avoid wrap on small phones.
    final timeFmt = DateFormat('h:mma');
    final timeLabel = sameDay
        ? '${dayFmt.format(start)} · ${timeFmt.format(start)}–${timeFmt.format(end)}'
        : '${dayFmt.format(start)} ${timeFmt.format(start)} → ${dayFmt.format(end)} ${timeFmt.format(end)}';

    final route = formatTripRoute(trip);
    final stop = isStopTrip(trip);
    final status = tripStatusLabel(trip);
    final statusColor = tripStatusColor(trip);
    final over = !stop && trip.maxSpeedKmh >= overspeedKmh;
    final idLabel = tripIdLabel(trip);
    final plateText = plate.trim();
    final nameText = vehicleName.trim();

    return SgCard(
      onTap: onTap,
      padding: const EdgeInsets.fromLTRB(12, 10, 10, 10),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: showVehicleHeader
                    ? Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          const Icon(Icons.directions_car_filled_rounded,
                              size: 20, color: AppColors.primary),
                          const SizedBox(width: 8),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  plateText.isNotEmpty ? plateText : nameText,
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w800,
                                    fontSize: 15,
                                  ),
                                ),
                                if (plateText.isNotEmpty &&
                                    nameText.isNotEmpty &&
                                    nameText.toLowerCase() !=
                                        plateText.toLowerCase())
                                  Text(
                                    nameText,
                                    maxLines: 1,
                                    overflow: TextOverflow.ellipsis,
                                    style: TextStyle(
                                      fontSize: 12,
                                      color: context.sg.textSecondary,
                                      fontWeight: FontWeight.w600,
                                    ),
                                  ),
                              ],
                            ),
                          ),
                        ],
                      )
                    : Text(
                        timeLabel,
                        maxLines: 1,
                        softWrap: false,
                        overflow: TextOverflow.ellipsis,
                        style: const TextStyle(
                          fontWeight: FontWeight.w800,
                          fontSize: 14,
                        ),
                      ),
              ),
              const SizedBox(width: 8),
              StatusBadge(
                status,
                color: statusColor,
                radius: AppRadii.md,
              ),
              const SizedBox(width: 2),
              Icon(
                Icons.chevron_right,
                color: context.sg.textMuted,
                size: 20,
              ),
            ],
          ),
          if (idLabel.isNotEmpty) ...[
            const SizedBox(height: 2),
            Text(
              idLabel,
              style: TextStyle(
                fontSize: 11,
                color: context.sg.textMuted,
                fontWeight: FontWeight.w600,
              ),
            ),
          ],
          if (showVehicleHeader) ...[
            const SizedBox(height: 8),
            Text(
              timeLabel,
              maxLines: 1,
              softWrap: false,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(
                fontWeight: FontWeight.w700,
                fontSize: 13,
              ),
            ),
          ],
          const SizedBox(height: 4),
          Text(
            route.primary,
            maxLines: 2,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 13,
              color: context.sg.textSecondary,
              fontWeight: FontWeight.w600,
            ),
          ),
          if ((route.secondary ?? '').isNotEmpty) ...[
            const SizedBox(height: 2),
            Text(
              route.secondary!,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontSize: 11,
                fontWeight: FontWeight.w600,
                color: route.addressMissing
                    ? const Color(0xFFB45309)
                    : context.sg.textMuted,
              ),
            ),
          ],
          const SizedBox(height: 8),
          Row(
            children: [
              Expanded(
                child: _TripStat(
                  label: context.l10n.distance,
                  value: '${trip.distanceKm.toStringAsFixed(1)} km',
                ),
              ),
              Expanded(
                child: _TripStat(
                  label: context.l10n.duration,
                  value: '${trip.durationMinutes} min',
                ),
              ),
              Expanded(
                child: _TripStat(
                  label: context.l10n.avg,
                  value: formatTripAvgSpeed(trip),
                ),
              ),
              Expanded(
                child: _TripStat(
                  label: context.l10n.max,
                  value: formatTripMaxSpeed(trip),
                  // Over the speed rule — same red as the playback graph.
                  color: over ? const Color(0xFFDC2626) : null,
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _TripStat extends StatelessWidget {
  const _TripStat({required this.label, required this.value, this.color});

  final String label;
  final String value;
  final Color? color;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.center,
      children: [
        Text(
          label,
          textAlign: TextAlign.center,
          style: TextStyle(
            fontSize: 11,
            color: context.sg.textMuted,
            fontWeight: FontWeight.w600,
          ),
        ),
        const SizedBox(height: 2),
        Text(
          value,
          textAlign: TextAlign.center,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
          style: TextStyle(
            fontWeight: FontWeight.w800,
            fontSize: 13,
            color: color,
          ),
        ),
      ],
    );
  }
}
