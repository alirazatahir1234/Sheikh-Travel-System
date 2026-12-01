import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:hive_flutter/hive_flutter.dart';

import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/config/app_config.dart';
import '../domain/trip_driving_route.dart';

/// How long a pickup→drop polyline stays valid on device.
/// Long enough that a rebuild or hot restart does not call Routes again,
/// short enough that a changed road network is picked up the same day.
const tripRouteCacheTtl = Duration(hours: 6);

const _hiveBoxName = 'trip_driving_routes';

/// One Routes lookup per pickup/drop pair for the Trip Details map.
///
/// Prefers `GET /gps/maps/planned-route` (server key + server memory cache).
/// The client Routes fallback is off by default: it needs an API key that is
/// not restricted to the app, which anyone can pull from the APK and bill.
/// Enable only for local testing with `--dart-define=CLIENT_ROUTES_FALLBACK=true`.
/// Never calls Places or Geocoding.
///
/// Routes are cached in memory only. Disk caching keyed pickup/drop
/// coordinates (exact customer locations) in plain Hive, which CLAUDE.md
/// forbids; the server already caches planned routes.
class TripRouteLoader {
  static const bool clientRoutesFallbackEnabled = bool.fromEnvironment(
    'CLIENT_ROUTES_FALLBACK',
    defaultValue: false,
  );

  static bool _legacyDiskCachePurged = false;

  TripRouteLoader(
    this._dio, {
    String? mapsApiKey,
    Dio? routesClient,
    DateTime Function()? clock,
  })  : mapsApiKey = mapsApiKey ?? AppConfig.googleMapsApiKey,
        _routesClient = routesClient,
        _clock = clock ?? DateTime.now;

  final Dio _dio;
  final String mapsApiKey;
  final Dio? _routesClient;
  final DateTime Function() _clock;

  static final Map<String, TripDrivingRoute> _memory = {};
  static final Map<String, DateTime> _memoryAt = {};
  static final Map<String, Future<TripDrivingRoute?>> _inflight = {};

  static TripDrivingRoute? memoryHit(String key, {DateTime? now}) {
    final route = _memory[key];
    final at = _memoryAt[key];
    if (route == null || at == null) return null;
    if ((now ?? DateTime.now()).difference(at) > tripRouteCacheTtl) {
      _memory.remove(key);
      _memoryAt.remove(key);
      return null;
    }
    return route;
  }

  /// Drops the in-memory routes (they come from the signed-in account's
  /// trips); called when a session ends.
  static void clearSessionMemory() {
    _memory.clear();
    _memoryAt.clear();
    _inflight.clear();
  }

  @visibleForTesting
  static void clearMemory() => clearSessionMemory();

  Future<TripDrivingRoute?> load({
    required double originLat,
    required double originLng,
    required double destLat,
    required double destLng,
  }) {
    final key = tripRouteCacheKey(originLat, originLng, destLat, destLng);
    final cached = memoryHit(key, now: _clock());
    if (cached != null) return Future<TripDrivingRoute?>.value(cached);

    final pending = _inflight[key];
    if (pending != null) return pending;

    final future = _load(key, originLat, originLng, destLat, destLng);
    _inflight[key] = future;
    return future.whenComplete(() => _inflight.remove(key));
  }

  Future<TripDrivingRoute?> _load(
    String key,
    double originLat,
    double originLng,
    double destLat,
    double destLng,
  ) async {
    await _purgeLegacyDiskCache();

    final remote = await _fromBackend(originLat, originLng, destLat, destLng) ??
        await _fromClient(originLat, originLng, destLat, destLng);
    if (remote == null) return null;
    _remember(key, remote);
    return remote;
  }

  void _remember(String key, TripDrivingRoute route) {
    _memory[key] = route;
    _memoryAt[key] = _clock();
  }

  Future<TripDrivingRoute?> _fromBackend(
    double originLat,
    double originLng,
    double destLat,
    double destLng,
  ) async {
    try {
      final res = await _dio.get<Map<String, dynamic>>(
        ApiEndpoints.gpsPlannedRoute,
        queryParameters: {
          'originLat': originLat,
          'originLng': originLng,
          'destLat': destLat,
          'destLng': destLng,
        },
      );
      final data = ApiResponseParser.dataMap(res.data);
      return parsePlannedRouteData(data);
    } catch (e) {
      debugPrint('[TripRoute] planned-route unavailable: $e');
      return null;
    }
  }

  Future<TripDrivingRoute?> _fromClient(
    double originLat,
    double originLng,
    double destLat,
    double destLng,
  ) async {
    // Injected clients (tests) may still exercise the parser path.
    if (!clientRoutesFallbackEnabled && _routesClient == null) return null;
    final key = mapsApiKey.trim();
    if (key.isEmpty) return null;
    try {
      final client = _routesClient ??
          Dio(BaseOptions(
            connectTimeout: const Duration(seconds: 12),
            receiveTimeout: const Duration(seconds: 12),
          ));
      final res = await client.post<Map<String, dynamic>>(
        'https://routes.googleapis.com/directions/v2:computeRoutes',
        data: {
          'origin': {
            'location': {
              'latLng': {'latitude': originLat, 'longitude': originLng},
            },
          },
          'destination': {
            'location': {
              'latLng': {'latitude': destLat, 'longitude': destLng},
            },
          },
          'travelMode': 'DRIVE',
          'routingPreference': 'TRAFFIC_AWARE',
          'polylineEncoding': 'ENCODED_POLYLINE',
          'polylineQuality': 'OVERVIEW',
        },
        options: Options(headers: {
          'X-Goog-Api-Key': key,
          'X-Goog-FieldMask':
              'routes.duration,routes.staticDuration,routes.distanceMeters,routes.polyline.encodedPolyline',
        }),
      );
      final body = res.data;
      if (body == null) return null;
      return parseRoutesComputePayload(body);
    } catch (e) {
      debugPrint('[TripRoute] client Routes fallback failed: $e');
      return null;
    }
  }

  /// One-time removal of the old on-disk route cache (customer coordinates).
  static Future<void> _purgeLegacyDiskCache() async {
    if (_legacyDiskCachePurged) return;
    _legacyDiskCachePurged = true;
    try {
      if (Hive.isBoxOpen(_hiveBoxName)) {
        await Hive.box<dynamic>(_hiveBoxName).deleteFromDisk();
      } else {
        await Hive.deleteBoxFromDisk(_hiveBoxName);
      }
    } catch (e) {
      debugPrint('[TripRoute] legacy cache purge skipped: $e');
    }
  }
}
