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
import 'upload_backoff.dart';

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

  /// Serialises fix handling so two stream events never post/drain at once.
  Future<void> _fixChain = Future<void>.value();
  bool _draining = false;

  /// After a failed upload, fixes are queued (no network) until the backoff
  /// expires, instead of two failing requests on every fix.
  final UploadBackoff _uploadBackoff = UploadBackoff();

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
        if (!accepted) {
          return 'Background location is required for live trip tracking.';
        }
        always = await Permission.locationAlways.request();
        if (!always.isGranted) {
          return 'Allow “Always” location so tracking continues in the background.';
        }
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
    _lastError = null;
    _queuedCount = LocationQueue.length;
    notifyListeners();
    await _sendHeartbeat();
    return null;
  }

  /// [flushBacklog] (the driver's own Stop button): keep uploading the queued
  /// backlog when the phone is or comes back online, until it is empty.
  /// Sign-out never passes it, so nothing uploads after the session ends.
  Future<void> stop({bool clearSession = true, bool flushBacklog = false}) async {
    await _posSub?.cancel();
    _posSub = null;
    await _connectivitySub?.cancel();
    _connectivitySub = null;
    _heartbeatTimer?.cancel();
    _heartbeatTimer = null;
    _adaptTimer?.cancel();
    _adaptTimer = null;

    if (clearSession) await GpsSessionStore.clear();

    _tracking = false;
    _lastPosition = null;
    notifyListeners();

    if (flushBacklog && LocationQueue.length > 0) {
      _watchConnectivity();
      if (_online) unawaited(_drainQueue());
    }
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
    unawaited(_connectivitySub?.cancel());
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
        notifyListeners();
        _fixChain = _fixChain
            .then((_) => _postOrQueue(pos))
            .catchError((Object e) => debugPrint('[GPS] fix failed: $e'));
      },
      onError: (Object e) {
        _lastError = e.toString();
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
        notifyListeners();
        await _startPositionStream();
        debugPrint(
            '[GPS] powerSave=$_powerSave (speed=${speedKmh.toStringAsFixed(1)} km/h)');
      }
    });
  }

  Future<void> _sendHeartbeat() async {
    final dio = _dio;
    if (dio == null || !_online) return;
    try {
      await dio.post<dynamic>(ApiEndpoints.mobileHeartbeat);
      _lastHeartbeatAt = DateTime.now();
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
    );

    // Throttle posts when power-saving (still queue every fix).
    final minGap =
        _powerSave ? const Duration(seconds: 20) : const Duration(seconds: 5);
    final canPost = _lastPostedAt == null ||
        DateTime.now().difference(_lastPostedAt!) >= minGap;

    if (_online && canPost && !_uploadBackoff.isWaiting) {
      try {
        final drained = LocationQueue.length == 0 || await _drainQueue();
        if (drained) {
          final dio = _dio;
          if (dio == null) throw StateError('Dio not bound');
          await dio.post<dynamic>(ApiEndpoints.tripLocation, data: loc.toApiJson());
          _uploadBackoff.recordSuccess();
          _lastPostedAt = DateTime.now();
          _lastError = null;
          return;
        }
      } catch (e) {
        _lastError = e.toString();
        _uploadBackoff.recordFailure();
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
  ///
  /// Returns false when an upload failed; that starts the upload backoff.
  Future<bool> _drainQueue() async {
    if (_draining) return true;
    final dio = _dio;
    if (dio == null) return false;
    _draining = true;
    var ok = true;
    try {
      // Bounded loop: at most ~10k points per drain call, then yield.
      for (var round = 0; round < 50; round++) {
        final batch = LocationQueue.peek(kLocationBatchSize);
        if (batch.isEmpty) break;
        await dio.post<dynamic>(ApiEndpoints.tripLocationBatch, data: {
          'positions': batch.map((e) => e.location.toApiJson()).toList(),
        });
        await LocationQueue.removeKeys(batch.map((e) => e.key));
        _queuedCount = LocationQueue.length;
        notifyListeners();
      }
      _uploadBackoff.recordSuccess();
    } catch (e) {
      ok = false;
      final wait = _uploadBackoff.recordFailure();
      debugPrint('[GPS] drain failed, next try in ${wait.inSeconds}s: $e');
    } finally {
      _draining = false;
      _queuedCount = LocationQueue.length;
      notifyListeners();
      // A stopped tracker only listened to flush its backlog.
      if (!_tracking && LocationQueue.length == 0) {
        unawaited(_connectivitySub?.cancel());
        _connectivitySub = null;
      }
    }
    return ok;
  }

  /// Manual "Sync now": ignores the backoff.
  Future<void> drainNow() => _drainQueue();
}
