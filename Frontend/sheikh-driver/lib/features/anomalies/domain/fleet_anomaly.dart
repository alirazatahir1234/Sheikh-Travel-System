import '../../../core/time/api_date_parser.dart';

/// One unusual-driving event found by the server (`/fleet/anomalies`).
class FleetAnomaly {
  const FleetAnomaly({
    required this.id,
    required this.vehicleId,
    required this.type,
    required this.severity,
    required this.createdAt,
    this.vehicleName,
    this.driverName,
    this.latitude,
    this.longitude,
    this.speedKmh,
    this.details,
    this.isReviewed = false,
  });

  final int id;
  final int vehicleId;
  final String type;
  final String severity;
  final DateTime createdAt;
  final String? vehicleName;
  final String? driverName;
  final double? latitude;
  final double? longitude;
  final double? speedKmh;
  final String? details;
  final bool isReviewed;

  factory FleetAnomaly.fromJson(Map<String, dynamic> json) => FleetAnomaly(
        id: (json['id'] as num?)?.toInt() ?? 0,
        vehicleId: (json['vehicleId'] as num?)?.toInt() ?? 0,
        vehicleName: json['vehicleName'] as String?,
        driverName: json['driverName'] as String?,
        type: json['anomalyType'] as String? ?? '',
        severity: json['severity'] as String? ?? '',
        latitude: (json['latitude'] as num?)?.toDouble(),
        longitude: (json['longitude'] as num?)?.toDouble(),
        speedKmh: (json['speedKmh'] as num?)?.toDouble(),
        details: json['details'] as String?,
        isReviewed: json['isReviewed'] as bool? ?? false,
        // Missing time reads as very old, never as "just now".
        createdAt: parseApiUtcDate(json['createdAtUtc']) ??
            DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
      );
}
