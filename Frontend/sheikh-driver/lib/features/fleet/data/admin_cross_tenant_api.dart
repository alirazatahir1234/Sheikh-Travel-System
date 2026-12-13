import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../core/api/api_endpoints.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/time/api_date_parser.dart';
import '../domain/fleet_models.dart';
import '../domain/fleet_status.dart';

final adminCrossTenantApiProvider = Provider<AdminCrossTenantApi>(
  (ref) => AdminCrossTenantApi(ref.read(dioProvider)),
);

class AdminCompanyOption {
  const AdminCompanyOption({
    required this.id,
    required this.name,
    this.slug,
    this.activeVehicleCount = 0,
    this.isActive = true,
  });

  final int id;
  final String name;
  final String? slug;
  final int activeVehicleCount;
  final bool isActive;

  factory AdminCompanyOption.fromJson(Map<String, dynamic> json) {
    return AdminCompanyOption(
      id: json['id'] as int? ?? 0,
      name: json['name'] as String? ?? 'Company',
      slug: json['slug'] as String?,
      activeVehicleCount: json['activeVehicleCount'] as int? ?? 0,
      isActive: json['isActive'] as bool? ?? true,
    );
  }
}

class AdminCrossTenantApi {
  AdminCrossTenantApi(this._dio);
  final Dio _dio;

  Future<List<AdminCompanyOption>> getCompanies() async {
    final res =
        await _dio.get<Map<String, dynamic>>(ApiEndpoints.adminCompanies);
    return ApiResponseParser.dataList(res.data)
        .map(AdminCompanyOption.fromJson)
        .toList();
  }

  Future<List<FleetVehicleLocation>> getVehicles({
    int? companyId,
    int page = 1,
    int pageSize = 200,
  }) async {
    final res = await _dio.get<Map<String, dynamic>>(
      ApiEndpoints.adminVehicles,
      queryParameters: {
        if (companyId != null) 'companyId': companyId,
        'page': page,
        'pageSize': pageSize,
      },
    );
    final data = ApiResponseParser.dataMap(res.data);
    final items = data['items'];
    final list = items is List ? items : const <dynamic>[];
    return list
        .whereType<Map<dynamic, dynamic>>()
        .map((e) => _mapRow(Map<String, dynamic>.from(e)))
        .toList();
  }

  FleetVehicleLocation _mapRow(Map<String, dynamic> json) {
    final companyName = json['companyName'] as String?;
    final name = json['name'] as String? ?? 'Vehicle';
    final plate = json['registrationNumber'] as String? ?? '';
    final hasGps = json['hasGpsDevice'] as bool? ?? false;
    final lat = (json['locationLatitude'] as num?)?.toDouble();
    final lng = (json['locationLongitude'] as num?)?.toDouble();
    final hasCoords = lat != null && lng != null && (lat != 0 || lng != 0);

    final locUpdated = parseApiUtcDate(json['locationLastUpdate']);
    final lastSeen = parseApiUtcDate(json['gpsLastSeenAt']);
    final DateTime? lastUpdated;
    if (locUpdated != null && lastSeen != null) {
      lastUpdated = locUpdated.isAfter(lastSeen) ? locUpdated : lastSeen;
    } else {
      lastUpdated = locUpdated ?? lastSeen;
    }

    final speed = (json['locationSpeed'] as num? ?? json['speed'] as num? ?? 0)
        .toDouble();
    final ignition =
        json['engineIgnition'] as bool? ?? json['ignition'] as bool?;
    final heading = (json['heading'] as num?)?.toDouble();
    final batteryLevel = (json['batteryLevel'] as num?)?.toDouble();
    final gsmSignal = json['gsmSignal'] as int?;
    final address = json['address'] as String?;
    final alarmType = json['alarmType'] as String?;
    final isGpsValid = (json['isGpsValid'] as bool? ?? true) && hasCoords;
    final gpsQualityCode = json['gpsQualityCode'] as String?;

    final FleetTrackStatus status;
    if (!hasGps) {
      status = FleetTrackStatus.offline;
    } else if (hasCoords) {
      status = resolveFleetStatus(
        speed: speed,
        ignition: ignition,
        lastUpdated: lastUpdated,
        hasGps: true,
        alarmType: alarmType,
        isGpsValid: isGpsValid,
      );
    } else {
      status = FleetTrackStatus.neverSeen;
    }

    final company = companyName?.trim();

    return FleetVehicleLocation(
      vehicleId: json['id'] as int? ?? 0,
      vehicleName: name,
      companyName: company == null || company.isEmpty ? null : company,
      registrationNumber: plate,
      status: status,
      latitude: hasCoords ? lat : null,
      longitude: hasCoords ? lng : null,
      lastUpdated: lastUpdated,
      speed: speed,
      driverName: json['driverName'] as String?,
      driverPhone: json['driverPhone'] as String?,
      hasGps: hasGps && hasCoords,
      ignition: ignition,
      heading: heading,
      batteryLevel: batteryLevel,
      gsmSignal: gsmSignal,
      address: address,
      alarmType: alarmType,
      vehicleType: json['vehicleType'] as String?,
      isGpsValid: isGpsValid,
      gpsQualityCode: gpsQualityCode,
      tenantId: json['companyId'] as int?,
    );
  }
}
