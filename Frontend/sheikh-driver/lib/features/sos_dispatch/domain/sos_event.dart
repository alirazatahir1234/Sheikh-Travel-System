import '../../../core/time/api_date_parser.dart';

/// A driver-app SOS as the office sees it (`/sos-dispatch/events`).
class SosEvent {
  const SosEvent({
    required this.id,
    required this.createdAt,
    required this.status,
    required this.driverName,
    this.driverId,
    this.driverPhone,
    this.vehicleId,
    this.latitude,
    this.longitude,
    this.responderName,
    this.etaMinutes,
    this.message,
  });

  final int id;
  final DateTime createdAt;
  final String status;
  final String driverName;
  final int? driverId;
  final String? driverPhone;
  final int? vehicleId;
  final double? latitude;
  final double? longitude;
  final String? responderName;
  final int? etaMinutes;
  final String? message;

  bool get isOpen => status.toLowerCase() == 'open';

  factory SosEvent.fromJson(Map<String, dynamic> json) => SosEvent(
        id: (json['id'] as num?)?.toInt() ?? 0,
        createdAt: parseApiUtcDate(json['createdAt']) ??
            DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
        status: json['status'] as String? ?? '',
        driverName: json['driverName'] as String? ?? '',
        driverId: (json['driverId'] as num?)?.toInt(),
        driverPhone: json['driverPhone'] as String?,
        vehicleId: (json['vehicleId'] as num?)?.toInt(),
        latitude: (json['latitude'] as num?)?.toDouble(),
        longitude: (json['longitude'] as num?)?.toDouble(),
        responderName: json['assignedTeamName'] as String?,
        etaMinutes: (json['etaMinutes'] as num?)?.toInt(),
        message: json['message'] as String?,
      );
}
