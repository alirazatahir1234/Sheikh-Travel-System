/// Live fuel status for a vehicle.
class VehicleFuelStatus {
  const VehicleFuelStatus({
    required this.vehicleId,
    required this.vehicleName,
    this.vehicleRegistration,
    this.driverId,
    this.driverName,
    this.currentFuelLiters,
    this.fuelPercentage,
    required this.tankCapacityLiters,
    this.estimatedRangeKm,
    this.lastFuelUpdate,
    this.latitude,
    this.longitude,
    this.ignitionStatus,
    required this.status,
  });

  final int vehicleId;
  final String vehicleName;
  final String? vehicleRegistration;
  final int? driverId;
  final String? driverName;
  final double? currentFuelLiters;
  final double? fuelPercentage;
  final double tankCapacityLiters;
  final double? estimatedRangeKm;
  final DateTime? lastFuelUpdate;
  final double? latitude;
  final double? longitude;
  final bool? ignitionStatus;
  final String status; // Normal, LowFuel, Alert, NoSensor, NoData

  factory VehicleFuelStatus.fromJson(Map<String, dynamic> json) =>
      VehicleFuelStatus(
        vehicleId: json['vehicleId'] as int? ?? 0,
        vehicleName: json['vehicleName'] as String? ?? '',
        vehicleRegistration: json['vehicleRegistration'] as String?,
        driverId: json['driverId'] as int?,
        driverName: json['driverName'] as String?,
        currentFuelLiters: (json['currentFuelLiters'] as num?)?.toDouble(),
        fuelPercentage: (json['fuelPercentage'] as num?)?.toDouble(),
        tankCapacityLiters:
            (json['tankCapacityLiters'] as num?)?.toDouble() ?? 0,
        estimatedRangeKm: (json['estimatedRangeKm'] as num?)?.toDouble(),
        lastFuelUpdate:
            DateTime.tryParse(json['lastFuelUpdate']?.toString() ?? ''),
        latitude: (json['latitude'] as num?)?.toDouble(),
        longitude: (json['longitude'] as num?)?.toDouble(),
        ignitionStatus: json['ignitionStatus'] as bool?,
        status: json['status'] as String? ?? 'NoData',
      );
}

/// Fuel reading time-series point.
class FuelReading {
  const FuelReading({
    required this.id,
    required this.vehicleId,
    required this.rawValue,
    this.calibratedLiters,
    this.fuelPercentage,
    this.latitude,
    this.longitude,
    this.ignitionStatus,
    required this.readingSource,
    required this.deviceTimestamp,
  });

  final int id;
  final int vehicleId;
  final double rawValue;
  final double? calibratedLiters;
  final double? fuelPercentage;
  final double? latitude;
  final double? longitude;
  final bool? ignitionStatus;
  final String readingSource;
  final DateTime deviceTimestamp;

  factory FuelReading.fromJson(Map<String, dynamic> json) => FuelReading(
        id: json['id'] as int? ?? 0,
        vehicleId: json['vehicleId'] as int? ?? 0,
        rawValue: (json['rawValue'] as num?)?.toDouble() ?? 0,
        calibratedLiters: (json['calibratedLiters'] as num?)?.toDouble(),
        fuelPercentage: (json['fuelPercentage'] as num?)?.toDouble(),
        latitude: (json['latitude'] as num?)?.toDouble(),
        longitude: (json['longitude'] as num?)?.toDouble(),
        ignitionStatus: json['ignitionStatus'] as bool?,
        readingSource: json['readingSource'] as String? ?? 'Unknown',
        deviceTimestamp:
            DateTime.tryParse(json['deviceTimestamp']?.toString() ?? '') ??
                DateTime.now(),
      );
}

/// Fuel refill event detected by the system.
class FuelRefillEvent {
  const FuelRefillEvent({
    required this.id,
    required this.vehicleId,
    this.vehicleName,
    required this.previousLevelLiters,
    required this.newLevelLiters,
    required this.fuelAddedLiters,
    this.locationAddress,
    required this.detectionMethod,
    required this.verificationStatus,
    required this.eventTime,
  });

  final int id;
  final int vehicleId;
  final String? vehicleName;
  final double previousLevelLiters;
  final double newLevelLiters;
  final double fuelAddedLiters;
  final String? locationAddress;
  final String detectionMethod;
  final String verificationStatus;
  final DateTime eventTime;

  factory FuelRefillEvent.fromJson(Map<String, dynamic> json) =>
      FuelRefillEvent(
        id: json['id'] as int? ?? 0,
        vehicleId: json['vehicleId'] as int? ?? 0,
        vehicleName: json['vehicleName'] as String?,
        previousLevelLiters:
            (json['previousLevelLiters'] as num?)?.toDouble() ?? 0,
        newLevelLiters: (json['newLevelLiters'] as num?)?.toDouble() ?? 0,
        fuelAddedLiters: (json['fuelAddedLiters'] as num?)?.toDouble() ?? 0,
        locationAddress: json['locationAddress'] as String?,
        detectionMethod: json['detectionMethod'] as String? ?? '',
        verificationStatus: json['verificationStatus'] as String? ?? '',
        eventTime:
            DateTime.tryParse(json['eventTime']?.toString() ?? '') ??
                DateTime.now(),
      );
}
