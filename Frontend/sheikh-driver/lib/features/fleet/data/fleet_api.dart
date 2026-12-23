import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/config/app_config.dart';
import '../domain/fleet_models.dart';
import '../domain/fleet_status.dart';
import '../../../core/errors/app_exception.dart';
import '../../../core/l10n/l10n.dart';

final fleetApiProvider =
    Provider<FleetApi>((ref) => FleetApi(ref.read(dioProvider)));

class FleetApi {
  FleetApi(this._dio);
  final Dio _dio;

  Future<GpsFleetStatusKpis> getFleetStatusLocal() async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsFleetStatusLocal,
    );
    return GpsFleetStatusKpis.fromJson(ApiResponseParser.dataMap(res.data));
  }

  Future<FleetOpsDashboard> getOpsDashboard() async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.fleetDashboard,
    );
    return FleetOpsDashboard.fromJson(ApiResponseParser.dataMap(res.data));
  }

  Future<List<GpsPosition>> getLivePositions({int pageSize = 500}) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsLive,
      queryParameters: {'page': 1, 'pageSize': pageSize},
    );
    return ApiResponseParser.pagedItems(res.data)
        .map(GpsPosition.fromJson)
        .toList();
  }

  /// Paginates /gps/live so a fleet over `pageSize` isn't silently truncated
  /// to the first page (a 600-vehicle company would otherwise lose 100 rows
  /// on every refetch). Bounded by `maxPages` so a runaway server does not
  /// stall the live map.
  Future<List<GpsPosition>> getAllLivePositions({int pageSize = 500}) async {
    final all = <GpsPosition>[];
    var page = 1;
    const maxPages = 10;
    while (page <= maxPages) {
      final res = await _dio.get<Map<String, dynamic>>(
        ApiEndpoints.gpsLive,
        queryParameters: {'page': page, 'pageSize': pageSize},
      );
      final batch = ApiResponseParser.pagedItems(res.data)
          .map(GpsPosition.fromJson)
          .toList();
      all.addAll(batch);
      final total = ApiResponseParser.pagedTotalCount(
        res.data,
        fallback: all.length,
      );
      if (batch.isEmpty || all.length >= total || batch.length < pageSize) {
        break;
      }
      page++;
    }
    return all;
  }

  /// Prefer this for owner/staff live map — GPS.View only, data-scoped, no Vehicle.View.
  Future<List<FleetVehicleLocation>> getLiveFleet() async {
    final res = await _dio.get<Map<String, dynamic>>(ApiEndpoints.gpsLiveFleet);
    return ApiResponseParser.dataList(res.data).map(mapLiveFleetRow).toList();
  }

  Future<List<VehicleListItem>> getVehicles({
    int page = 1,
    int pageSize = 200,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.vehicles,
      queryParameters: {'page': page, 'pageSize': pageSize},
    );
    return ApiResponseParser.pagedItems(res.data)
        .map(VehicleListItem.fromJson)
        .toList();
  }

  /// Fetches all vehicle pages (raises the former pageSize-100 picker cap).
  Future<List<VehicleListItem>> getAllVehicles({int pageSize = 200}) async {
    final all = <VehicleListItem>[];
    var page = 1;
    const maxPages = 25;
    while (page <= maxPages) {
      final res = await _dio.get<Map<String, dynamic>>(
        ApiEndpoints.vehicles,
        queryParameters: {'page': page, 'pageSize': pageSize},
      );
      final batch = ApiResponseParser.pagedItems(res.data)
          .map(VehicleListItem.fromJson)
          .toList();
      all.addAll(batch);
      final total = ApiResponseParser.pagedTotalCount(
        res.data,
        fallback: all.length,
      );
      if (batch.isEmpty || all.length >= total || batch.length < pageSize) {
        break;
      }
      page++;
    }
    return all;
  }

  Future<void> assignDriver(
    int vehicleId,
    int driverId, {
    int? bookingId,
    String? assignmentType,
  }) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.vehicleAssignDriver(vehicleId),
      data: {
        'driverId': driverId,
        if (bookingId != null) 'bookingId': bookingId,
        if (assignmentType != null) 'assignmentType': assignmentType,
      },
    );
    ApiResponseParser.ensureSuccess(res.data);
  }

  Future<VehicleDetail> getVehicle(int id) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.vehicleById(id),
    );
    return VehicleDetail.fromJson(ApiResponseParser.dataMap(res.data));
  }

  Future<List<GpsPosition>> getHistory(
    int vehicleId, {
    DateTime? from,
    DateTime? to,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsHistory(vehicleId),
      queryParameters: {
        if (from != null) 'from': from.toUtc().toIso8601String(),
        if (to != null) 'to': to.toUtc().toIso8601String(),
      },
    );
    return ApiResponseParser.dataList(res.data)
        .map(GpsPosition.fromJson)
        .toList();
  }

  Future<HistoryReplayBundle> getHistoryReplay(
    int vehicleId, {
    DateTime? from,
    DateTime? to,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsHistoryReplay,
      queryParameters: {
        'vehicleId': vehicleId,
        if (from != null) 'from': from.toUtc().toIso8601String(),
        if (to != null) 'to': to.toUtc().toIso8601String(),
      },
      // Replay pulls Traccar route + enrichment — often >20s on device networks.
      options: Options(
        receiveTimeout: const Duration(seconds: 90),
        sendTimeout: const Duration(seconds: 30),
      ),
    );
    return HistoryReplayBundle.fromJson(ApiResponseParser.dataMap(res.data));
  }

  Future<List<GpsTrip>> getGpsTrips({
    required int vehicleId,
    DateTime? from,
    DateTime? to,
    int pageSize = 100,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsTrips,
      queryParameters: {
        'vehicleId': vehicleId,
        if (from != null) 'from': from.toUtc().toIso8601String(),
        if (to != null) 'to': to.toUtc().toIso8601String(),
        'page': 1,
        'pageSize': pageSize,
      },
      options: Options(receiveTimeout: const Duration(seconds: 45)),
    );
    final items = ApiResponseParser.pagedItems(res.data);
    final fallback = ApiResponseParser.dataList(res.data);
    return (items.isNotEmpty ? items : fallback).map(GpsTrip.fromJson).toList();
  }

  Future<TripDetailBundle> getTripDetail(String tripKey) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsTripByKey(tripKey),
      options: Options(
        receiveTimeout: const Duration(seconds: 90),
        sendTimeout: const Duration(seconds: 30),
      ),
    );
    return TripDetailBundle.fromJson(ApiResponseParser.dataMap(res.data));
  }

  Future<HistoryReplayBundle> getTripReplay({
    required int vehicleId,
    required DateTime from,
    required DateTime to,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsTripsReplay,
      queryParameters: {
        'vehicleId': vehicleId,
        'from': from.toUtc().toIso8601String(),
        'to': to.toUtc().toIso8601String(),
      },
      options: Options(
        receiveTimeout: const Duration(seconds: 90),
        sendTimeout: const Duration(seconds: 30),
      ),
    );
    return HistoryReplayBundle.fromJson(ApiResponseParser.dataMap(res.data));
  }

  /// Today's (or custom-range) trip analytics for a vehicle.
  Future<TripAnalyticsBundle> getTripAnalytics(
    int vehicleId, {
    DateTime? from,
    DateTime? to,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsTripsAnalytics,
      queryParameters: {
        'vehicleId': vehicleId,
        if (from != null) 'from': from.toUtc().toIso8601String(),
        if (to != null) 'to': to.toUtc().toIso8601String(),
      },
      options: Options(
        receiveTimeout: const Duration(seconds: 45),
      ),
    );
    return TripAnalyticsBundle.fromJson(ApiResponseParser.dataMap(res.data));
  }

  /// Resolves a human-readable address for map coordinates (cache-first on server).
  /// Set [forceRefresh] when the caller knows the cached line is too coarse (city-only).
  Future<ReverseGeocodeInfo?> reverseGeocodeInfo(
    double latitude,
    double longitude, {
    bool forceRefresh = false,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsLocationReverse,
      queryParameters: {
        'lat': latitude,
        'lng': longitude,
        if (forceRefresh) 'forceRefresh': true,
      },
      options: Options(
        receiveTimeout: const Duration(seconds: 20),
      ),
    );
    final data = ApiResponseParser.dataMap(res.data);
    final formatted = (data['formattedAddress'] as String?)?.trim();
    if (formatted == null || formatted.isEmpty) return null;
    final road = (data['road'] as String?)?.trim();
    final placeName = (data['placeName'] as String?)?.trim();
    final placeType = (data['placeType'] as String?)?.trim();
    final primaryAddress = (data['primaryAddress'] as String?)?.trim();
    final nearbyPlaceName = (data['nearbyPlaceName'] as String?)?.trim();
    final localityLine = (data['localityLine'] as String?)?.trim();
    final addressQuality = (data['addressQuality'] as String?)?.trim();
    final city = (data['city'] as String?)?.trim();
    final state = (data['state'] as String?)?.trim();

    var address = formatted;
    if (road != null &&
        road.isNotEmpty &&
        !_looksStreetLevel(formatted) &&
        !formatted.toLowerCase().contains(road.toLowerCase())) {
      address = [road, city, state]
          .where((s) => s != null && s.isNotEmpty)
          .join(', ');
    }
    return ReverseGeocodeInfo(
      formattedAddress: address,
      placeName: placeName?.isEmpty == true ? null : placeName,
      placeType: placeType?.isEmpty == true ? null : placeType,
      road: road,
      city: city,
      state: state,
      primaryAddress: primaryAddress?.isEmpty == true ? null : primaryAddress,
      nearbyPlaceName:
          nearbyPlaceName?.isEmpty == true ? null : nearbyPlaceName,
      localityLine: localityLine?.isEmpty == true ? null : localityLine,
      addressQuality: addressQuality?.isEmpty == true ? null : addressQuality,
    );
  }

  /// Convenience: formatted address string (with place name prefix when present).
  Future<String?> reverseGeocode(
    double latitude,
    double longitude, {
    bool forceRefresh = false,
  }) async {
    final info = await reverseGeocodeInfo(
      latitude,
      longitude,
      forceRefresh: forceRefresh,
    );
    return info?.displayLine;
  }

  static bool _looksStreetLevel(String address) {
    final parts = address
        .split(',')
        .map((e) => e.trim())
        .where((e) => e.isNotEmpty)
        .toList();
    if (parts.any((p) => RegExp(r'\d').hasMatch(p))) return true;
    return parts.length > 3;
  }

  Future<({String title, String summary, List<String> bullets})>
      getReplayInsights(
    int vehicleId, {
    DateTime? from,
    DateTime? to,
  }) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.gpsHistoryReplayInsights,
      data: {
        'vehicleId': vehicleId,
        if (from != null) 'fromDate': from.toUtc().toIso8601String(),
        if (to != null) 'toDate': to.toUtc().toIso8601String(),
      },
    );
    final map = ApiResponseParser.dataMap(res.data);
    final bullets = map['bullets'];
    return (
      title: (map['title'] ?? L10n.current.tripInsight).toString(),
      summary: (map['summary'] ?? '').toString(),
      bullets: bullets is List
          ? bullets.map((e) => e.toString()).toList()
          : const <String>[],
    );
  }

  Future<List<VehicleDocumentItem>> getVehicleDocuments(int vehicleId) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.vehicleDocuments(vehicleId),
    );
    return ApiResponseParser.dataList(res.data)
        .map(VehicleDocumentItem.fromJson)
        .toList();
  }

  Future<List<VehicleMaintenanceItem>> getVehicleMaintenance(
    int vehicleId, {
    int pageSize = 20,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.vehicleMaintenance(vehicleId),
      queryParameters: {'page': 1, 'pageSize': pageSize},
    );
    return ApiResponseParser.pagedItems(res.data)
        .map(VehicleMaintenanceItem.fromJson)
        .toList();
  }

  Future<VehicleFuelSummary> getVehicleFuel(
    int vehicleId, {
    int pageSize = 20,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.vehicleFuel(vehicleId),
      queryParameters: {'page': 1, 'pageSize': pageSize},
    );
    return VehicleFuelSummary.fromJson(ApiResponseParser.dataMap(res.data));
  }

  /// [tenantId] scopes the lookup for Platform Super Admin, whose own tenant
  /// does not own other companies' vehicles (else the API answers 404).
  Future<VehicleGpsInfo> getVehicleGps(int vehicleId, {int? tenantId}) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.vehicleGps(vehicleId),
      queryParameters: {if (tenantId != null) 'tenantId': tenantId},
    );
    return VehicleGpsInfo.fromJson(ApiResponseParser.dataMap(res.data));
  }

  /// Creates a read-only playback link for [vehicleId] over [from]..[to].
  /// Returns the absolute URL and when it stops working.
  Future<({String url, DateTime expiresAt})> createTripShareLink({
    required int vehicleId,
    required DateTime from,
    required DateTime to,
    int expiresInHours = 24,
  }) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.gpsTripShare,
      data: {
        'vehicleId': vehicleId,
        'from': from.toUtc().toIso8601String(),
        'to': to.toUtc().toIso8601String(),
        'expiresInHours': expiresInHours,
      },
    );
    final data = ApiResponseParser.dataMap(res.data);
    var url = (data['url'] as String? ?? '').trim();
    // The API answers a path when no public web origin is configured; the ERP
    // is served from the same origin as the API.
    if (url.startsWith('/')) url = '${AppConfig.apiOrigin}$url';
    return (
      url: url,
      expiresAt: DateTime.tryParse(data['expiresAt']?.toString() ?? '') ??
          DateTime.now().add(Duration(hours: expiresInHours)),
    );
  }

  Future<List<SupportedGpsCommand>> getSupportedCommands(int deviceId) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsCommandsSupported(deviceId),
    );
    return ApiResponseParser.dataList(res.data)
        .map(SupportedGpsCommand.fromJson)
        .toList();
  }

  Future<SendDeviceCommandResult> sendDeviceCommand({
    required int gpsDeviceId,
    required String commandType,
    String? reason,
  }) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.gpsCommandsSend,
      data: {
        'gpsDeviceId': gpsDeviceId,
        'commandType': commandType,
        if (reason != null) 'reason': reason,
      },
    );
    ApiResponseParser.ensureSuccess(res.data);
    final message = res.data?['message']?.toString() ?? 'Command submitted';
    int id;
    try {
      id = ApiResponseParser.dataInt(res.data);
    } on ValidationException {
      id = 0; // queued without an id
    }
    return SendDeviceCommandResult(id: id, message: message);
  }

  Future<void> approveDeviceCommand({
    required int commandId,
    bool approve = true,
    String? note,
  }) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.gpsCommandApprove(commandId),
      data: {
        'approve': approve,
        if (note != null) 'note': note,
      },
    );
    ApiResponseParser.ensureSuccess(res.data);
  }

  Future<void> cancelDeviceCommand(int commandId, {String? reason}) async {
    final res = await _dio.post<Map<String, dynamic>>(
      ApiEndpoints.gpsCommandCancel(commandId),
      queryParameters: {
        if (reason != null && reason.isNotEmpty) 'reason': reason,
      },
    );
    ApiResponseParser.ensureSuccess(res.data);
  }

  Future<List<GpsDeviceCommandItem>> getVehicleCommands(int vehicleId) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsCommandsByVehicle(vehicleId),
    );
    return ApiResponseParser.dataList(res.data)
        .map(GpsDeviceCommandItem.fromJson)
        .toList();
  }

  Future<GpsDeviceCommandDetail> getCommandById(int commandId) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.gpsCommandById(commandId),
    );
    return GpsDeviceCommandDetail.fromJson(ApiResponseParser.dataMap(res.data));
  }
}

class ReverseGeocodeInfo {
  const ReverseGeocodeInfo({
    required this.formattedAddress,
    this.placeName,
    this.placeType,
    this.road,
    this.city,
    this.state,
    this.primaryAddress,
    this.nearbyPlaceName,
    this.localityLine,
    this.addressQuality,
  });

  final String formattedAddress;
  final String? placeName;
  final String? placeType;
  final String? road;
  final String? city;
  final String? state;
  final String? primaryAddress;
  final String? nearbyPlaceName;
  final String? localityLine;
  final String? addressQuality;

  /// Street / locality first; placeName is optional secondary metadata only.
  String get displayLine {
    final primary = primaryAddress?.trim();
    final locality = localityLine?.trim();
    if (primary != null && primary.isNotEmpty) {
      if (locality != null && locality.isNotEmpty) return '$primary, $locality';
      return primary;
    }
    final addr = formattedAddress.trim();
    if (addr.isNotEmpty) return addr;
    final place = placeName?.trim();
    if (place != null && place.isNotEmpty) return place;
    return addr;
  }
}
