import 'dart:async';
import 'dart:io';
import 'package:connectivity_plus/connectivity_plus.dart';
import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:geolocator/geolocator.dart';
import 'package:permission_handler/permission_handler.dart';
import '../../../core/api/api_endpoints.dart';
import 'gps_session_store.dart';
import 'location_queue.dart';
import 'gps_upload_result.dart';
import 'tracker_liveness.dart';

/// Continuous GPS tracking with:
/// - Android foreground service notification (GeolocatorLocationService)
/// - iOS background location updates
/// - Offline Hive queue + batch drain
/// - Mobile presence heartbeat
/// - Battery-aware distance / interval adaptation
class BackgroundGpsTracker extends ChangeNotifier {
  BackgroundGpsTracker._();
  static final instance = BackgroundGpsTracker._();

  Dio? _dio;
  StreamSubscription<Position>? _posSub;
  StreamSubscription<List<ConnectivityResult>>? _connectivitySub;
  Timer? _heartbeatTimer;
  Timer? _adaptTimer;

  bool _tracking = false;
  bool _online = true;
  bool _powerSave = false;
  Position? _lastPosition;
  int _queuedCount = 0;
  String? _lastError;
  DateTime? _lastHeartbeatAt;
  DateTime? _lastPostedAt;
  DateTime? _lastSentAt;
  String? _streamError;
  bool _foregroundOnly = false;
  final _positions = StreamController<Position>.broadcast();
  DateTime? _lastFixAt;
  DateTime? _trackingStartedAt;

  /// Serialises fix handling so two stream events never post/drain at once.
  Future<void> _fixChain = Future<void>.value();
  bool _draining = false;

  /// Fixes worse than this are ignored (indoor / cold-start jumps draw
  /// spikes on the map and inflate mileage).
  static const double maxAcceptedAccuracyMeters = 50;

  bool get isTracking => _tracking;
  bool get isOnline => _online;
  bool get powerSave => _powerSave;
  Position? get lastPosition => _lastPosition;
  int get queuedCount => _queuedCount;
  String? get lastError => _lastError;
  DateTime? get lastHeartbeatAt => _lastHeartbeatAt;
  DateTime? get lastFixAt => _lastFixAt;

  /// How long tracking may go without a fix before it is treated as stale.
  /// Covers the slow (power-save) interval with margin.
  static const Duration _staleAfter = Duration(seconds: 90);

  /// True when we believe tracking is running but no fix has arrived within
  /// [_staleAfter] — e.g. the OS killed the stream, or "Always" permission was
  /// revoked and a silent resume produced nothing. The UI shows an honest
  /// "interrupted" state instead of a green "Active" in this case. Foreground-
  /// only sessions ("Always" refused, see [foregroundOnly]) are expected to
  /// pause with the screen off, so they are not counted as stale here. A fresh
  /// start gets a grace window before the first fix, measured from
  /// [_trackingStartedAt].
  bool get trackingStale => isTrackingStale(
        tracking: _tracking,
        backgroundOnly: _foregroundOnly,
        reference: _lastFixAt ?? _trackingStartedAt,
        now: DateTime.now(),
        staleAfter: _staleAfter,
      );

  /// Pure staleness decision, extracted so it can be unit-tested without the
  /// platform-driven tracking flow. See [trackingStale].
  @visibleForTesting
  static bool isTrackingStale({
    required bool tracking,
    required bool backgroundOnly,
    required DateTime? reference,
    required DateTime now,
    required Duration staleAfter,
  }) {
    if (!tracking || backgroundOnly) return false;
    if (reference == null) return false;
    return now.difference(reference) > staleAfter;
  }

  /// When the server last accepted a point (live post or backlog batch).
  DateTime? get lastSentAt => _lastSentAt;

  /// Last error from the GPS stream itself; cleared by the next fix.
  String? get streamError => _streamError;

  /// True when "Always" location was refused: tracking runs, but may stop
  /// when the app is in the background. The UI offers a Settings link.
  bool get foregroundOnly => _foregroundOnly;

  /// Every fix the tracker receives. Other screens (navigation) listen here
  /// instead of opening their own geolocator stream, which on Android would
  /// replace the tracker's settings and its foreground-service notification.
  Stream<Position> get positions => _positions.stream;

  void bindDio(Dio dio) => _dio = dio;

  /// [onBackgroundLocationDisclosure] must show a prominent in-app explanation
  /// and return `true` before we request “Always” location (Play policy).
  /// Pass `null` only when Always is already granted or no UI is available
  /// (e.g. silent resume) — in that case Always is not requested.
  Future<String?> ensurePermissions({
    Future<bool> Function()? onBackgroundLocationDisclosure,
  }) async {
    var whenInUse = await Permission.locationWhenInUse.request();
    if (!whenInUse.isGranted) {
      return 'Location permission is required for live tracking.';
    }

    // Background / always — required for tracking with screen off.
    if (Platform.isAndroid || Platform.isIOS) {
      var always = await Permission.locationAlways.status;
      if (!always.isGranted) {
        if (onBackgroundLocationDisclosure == null) {
          return 'Allow “Always” location so tracking continues in the background.';
        }
        final accepted = await onBackgroundLocationDisclosure();
        if (accepted) {
          always = await Permission.locationAlways.request();
        }
        // Fall back to while-in-use tracking instead of none at all; the
        // screens show a warning with a link to Settings.
        _foregroundOnly = !always.isGranted;
      } else {
        _foregroundOnly = false;
      }
    }

    if (Platform.isAndroid) {
      final notif = await Permission.notification.request();
      if (!notif.isGranted) {
        debugPrint('[GPS] Notification permission denied — FGS may be limited');
      }
      // Do not request REQUEST_IGNORE_BATTERY_OPTIMIZATIONS (Play-restricted).
      // Drivers can exempt the app via system battery settings if OS kills tracking.
    }

    final service = await Geolocator.isLocationServiceEnabled();
    if (!service) return 'Turn on device location services.';
    return null;
  }

  /// Start background-capable tracking for an assigned vehicle/trip.
  Future<String?> start({
    required int vehicleId,
    int? bookingId,
    Dio? dio,
    Future<bool> Function()? onBackgroundLocationDisclosure,
  }) async {
    if (dio != null) _dio = dio;
    final err = await ensurePermissions(
      onBackgroundLocationDisclosure: onBackgroundLocationDisclosure,
    );
    if (err != null) return err;

    await stop(clearSession: false);
    await GpsSessionStore.save(vehicleId: vehicleId, bookingId: bookingId);

    _watchConnectivity();
    await _startPositionStream();
    _startHeartbeat();
    _startAdaptLoop();

    _tracking = true;
    _trackingStartedAt = DateTime.now();
    _lastError = null;
    _queuedCount = LocationQueue.length;
    notifyListeners();
    await _sendHeartbeat();
    return null;
  }

  Future<void> stop({bool clearSession = true}) async {
    await _posSub?.cancel();
    _posSub = null;
    await _connectivitySub?.cancel();
    _connectivitySub = null;
    _heartbeatTimer?.cancel();
    _heartbeatTimer = null;
    _adaptTimer?.cancel();
    _adaptTimer = null;

    if (clearSession) await GpsSessionStore.clear();
    // Release queue ownership so the background isolate can drain any backlog.
    await TrackerLiveness.clear();

    _tracking = false;
    _lastPosition = null;
    _lastSentAt = null;
    _streamError = null;
    _lastFixAt = null;
    _trackingStartedAt = null;
    notifyListeners();
  }

  /// Resume from Hive session after app restart / login.
  Future<void> resumeIfNeeded({Dio? dio}) async {
    if (!GpsSessionStore.isActive) return;
    final vehicleId = GpsSessionStore.vehicleId;
    if (vehicleId == null) {
      await GpsSessionStore.clear();
      return;
    }
    if (dio != null) _dio = dio;
    if (_tracking) return;
    await start(
      vehicleId: vehicleId,
      bookingId: GpsSessionStore.bookingId,
      dio: _dio,
    );
  }

  void _watchConnectivity() {
    _connectivitySub?.cancel();
    _connectivitySub = Connectivity().onConnectivityChanged.listen((results) {
      final online = results.isNotEmpty &&
          !results.every((r) => r == ConnectivityResult.none);
      _online = online;
      notifyListeners();
      if (online && LocationQueue.length > 0) {
        unawaited(_drainQueue());
      }
    });
  }

  Future<void> _startPositionStream() async {
    await _posSub?.cancel();
    _posSub = Geolocator.getPositionStream(
      locationSettings: _buildSettings(powerSave: _powerSave),
    ).listen(
      (pos) {
        _lastPosition = pos;
        _streamError = null;
        _positions.add(pos);
        _lastFixAt = DateTime.now();
        // The foreground stream is alive and owns the queue: keep the
        // cross-isolate liveness beat fresh so the Workmanager task stays out.
        unawaited(TrackerLiveness.touch());
        notifyListeners();
        _fixChain = _fixChain
            .then((_) => _postOrQueue(pos))
            .catchError((Object e) => debugPrint('[GPS] fix failed: $e'));
      },
      onError: (e) {
        _lastError = e.toString();
        _streamError = e.toString();
        notifyListeners();
        debugPrint('[GPS] stream error: $e');
      },
    );
  }

  LocationSettings _buildSettings({required bool powerSave}) {
    final distance = powerSave ? 40 : 10;
    final interval = Duration(seconds: powerSave ? 25 : 8);

    if (Platform.isAndroid) {
      return AndroidSettings(
        accuracy: powerSave ? LocationAccuracy.medium : LocationAccuracy.high,
        distanceFilter: distance,
        intervalDuration: interval,
        foregroundNotificationConfig: const ForegroundNotificationConfig(
          notificationTitle: 'SheikhGo Tracking',
          notificationText: 'Sharing live trip location with dispatch',
          notificationChannelName: 'Live Tracking',
          notificationIcon:
              AndroidResource(name: 'ic_launcher', defType: 'mipmap'),
          enableWakeLock: true,
          enableWifiLock: true,
          setOngoing: true,
        ),
      );
    }

    if (Platform.isIOS) {
      return AppleSettings(
        accuracy: powerSave
            ? LocationAccuracy.medium
            : LocationAccuracy.bestForNavigation,
        distanceFilter: distance,
        activityType: ActivityType.automotiveNavigation,
        allowBackgroundLocationUpdates: true,
        showBackgroundLocationIndicator: true,
        // Never auto-pause during an active trip: iOS does not resume a
        // paused app in the background, so tracking would silently stop.
        pauseLocationUpdatesAutomatically: false,
      );
    }

    return LocationSettings(
      accuracy: LocationAccuracy.high,
      distanceFilter: distance,
    );
  }

  void _startHeartbeat() {
    _heartbeatTimer?.cancel();
    _heartbeatTimer = Timer.periodic(const Duration(seconds: 60), (_) {
      unawaited(_sendHeartbeat());
    });
  }

  void _startAdaptLoop() {
    _adaptTimer?.cancel();
    _adaptTimer = Timer.periodic(const Duration(seconds: 45), (_) async {
      final pos = _lastPosition;
      if (pos == null || !_tracking) return;
      final speedKmh = pos.speed * 3.6;
      // Stationary / slow → power save; moving → high fidelity.
      final wantSave = speedKmh < 3;
      if (wantSave != _powerSave) {
        _powerSave = wantSave;
        // notifyListeners updates the UI badge and the _minGap throttle (line ~299)
        // that already gates how often points are posted. Restarting the position
        // stream from a background timer triggers a foreground-service restart which
        // Android 12+ restricts and which causes missed fixes, so we skip it.
        notifyListeners();
        debugPrint(
            '[GPS] powerSave=$_powerSave (speed=${speedKmh.toStringAsFixed(1)} km/h)');
      }
    });
  }

  Future<void> _sendHeartbeat() async {
    final dio = _dio;
    if (dio == null || !_online) return;
    try {
      await dio.post(ApiEndpoints.mobileHeartbeat);
      _lastHeartbeatAt = DateTime.now();
      // Heartbeat also refreshes the liveness beat so a parked (slow-fix)
      // vehicle still counts as foreground-owned between position updates.
      unawaited(TrackerLiveness.touch());
      notifyListeners();
    } catch (e) {
      debugPrint('[GPS] heartbeat failed: $e');
    }
  }

  Future<void> _postOrQueue(Position pos) async {
    final vehicleId = GpsSessionStore.vehicleId;
    if (vehicleId == null) return;

    if (pos.accuracy > maxAcceptedAccuracyMeters) {
      debugPrint(
          '[GPS] skipped low-accuracy fix (${pos.accuracy.toStringAsFixed(0)} m)');
      return;
    }

    final loc = QueuedLocation(
      vehicleId: vehicleId,
      lat: pos.latitude,
      lng: pos.longitude,
      speed: pos.speed < 0 ? 0 : pos.speed * 3.6,
      ts: pos.timestamp.toUtc().millisecondsSinceEpoch,
      bookingId: GpsSessionStore.bookingId,
      heading: pos.heading,
      accuracy: pos.accuracy,
      isMocked: pos.isMocked,
    );

    // Throttle posts when power-saving (still queue every fix).
    final minGap =
        _powerSave ? const Duration(seconds: 20) : const Duration(seconds: 5);
    final canPost = _lastPostedAt == null ||
        DateTime.now().difference(_lastPostedAt!) >= minGap;

    if (_online && canPost) {
      try {
        if (LocationQueue.length > 0) await _drainQueue();
        // Backlog still waiting: queue this fix behind it so a live point
        // never reaches the server before older ones.
        if (LocationQueue.length > 0) {
          throw StateError('Backlog not drained yet');
        }
        final dio = _dio;
        if (dio == null) throw StateError('Dio not bound');
        await dio.post(ApiEndpoints.tripLocation, data: loc.toApiJson());
        _lastPostedAt = DateTime.now();
        _lastSentAt = _lastPostedAt;
        _lastError = null;
        notifyListeners();
        return;
      } catch (e) {
        _lastError = e.toString();
      }
    }

    await LocationQueue.enqueue(loc);
    _queuedCount = LocationQueue.length;
    notifyListeners();
  }

  /// Uploads the backlog oldest-first in batches of [kLocationBatchSize],
  /// deleting only the rows each successful request carried. A guard stops
  /// the stream handler and the connectivity listener draining in parallel
  /// (which used to post the same points twice).
  Future<void> _drainQueue() async {
    if (_draining) return;
    final dio = _dio;
    if (dio == null) return;
    _draining = true;
    try {
      // Bounded loop: at most ~10k points per drain call, then yield.
      for (var round = 0; round < 50; round++) {
        final batch = LocationQueue.peek(kLocationBatchSize);
        if (batch.isEmpty) break;
        final res = await dio.post(ApiEndpoints.tripLocationBatch, data: {
          'positions': batch.map((e) => e.location.toApiJson()).toList(),
        });
        if (!locationBatchStored(res.data)) {
          debugPrint('[GPS] batch refused as a whole; kept for retry');
          break;
        }
        final refused = locationBatchRefusedCount(res.data);
        if (refused > 0) {
          debugPrint('[GPS] server refused $refused point(s) for good');
        }
        await LocationQueue.removeKeys(batch.map((e) => e.key));
        _lastSentAt = DateTime.now();
        _queuedCount = LocationQueue.length;
        notifyListeners();
      }
    } catch (e) {
      debugPrint('[GPS] drain failed: $e');
    } finally {
      _draining = false;
      _queuedCount = LocationQueue.length;
    }
  }

  Future<void> drainNow() => _drainQueue();
}
