class CargoDashboardSummary {
  const CargoDashboardSummary({
    required this.totalShipments,
    required this.pendingClearance,
    required this.releasedCargo,
    required this.inTransitCount,
    required this.openFollowUpTasks,
    required this.activeImporters,
    required this.windowLabel,
  });

  final int totalShipments;
  final int pendingClearance;
  final int releasedCargo;
  final int inTransitCount;
  final int openFollowUpTasks;
  final int activeImporters;
  final String windowLabel;

  factory CargoDashboardSummary.fromJson(Map<String, dynamic> json) {
    return CargoDashboardSummary(
      totalShipments: (json['totalShipments'] as num?)?.toInt() ?? 0,
      pendingClearance: (json['pendingClearance'] as num?)?.toInt() ?? 0,
      releasedCargo: (json['releasedCargo'] as num?)?.toInt() ?? 0,
      inTransitCount: (json['inTransitCount'] as num?)?.toInt() ?? 0,
      openFollowUpTasks: (json['openFollowUpTasks'] as num?)?.toInt() ?? 0,
      activeImporters: (json['activeImporters'] as num?)?.toInt() ?? 0,
      windowLabel: json['windowLabel']?.toString() ?? 'All time',
    );
  }
}

class CargoShipmentItem {
  const CargoShipmentItem({
    required this.id,
    required this.shipmentNo,
    required this.importerName,
    required this.transportMode,
    this.originCity,
    required this.destinationCity,
    this.awbNumber,
    this.blNumber,
    this.roadConsignmentNo,
    required this.packageCount,
    this.grossWeight,
    required this.status,
    required this.currencyCode,
  });

  final int id;
  final String shipmentNo;
  final String importerName;
  final String transportMode;
  final String? originCity;
  final String destinationCity;
  final String? awbNumber;
  final String? blNumber;
  final String? roadConsignmentNo;
  final int packageCount;
  final double? grossWeight;
  final String status;
  final String currencyCode;

  String get referenceNumber =>
      awbNumber ?? blNumber ?? roadConsignmentNo ?? '—';

  factory CargoShipmentItem.fromJson(Map<String, dynamic> json) {
    return CargoShipmentItem(
      id: (json['id'] as num).toInt(),
      shipmentNo: json['shipmentNo']?.toString() ?? '',
      importerName: json['importerName']?.toString() ?? '',
      transportMode: json['transportMode']?.toString() ?? 'Air',
      originCity: json['originCity']?.toString(),
      destinationCity: json['destinationCity']?.toString() ?? '',
      awbNumber: json['awbNumber']?.toString(),
      blNumber: json['blNumber']?.toString(),
      roadConsignmentNo: json['roadConsignmentNo']?.toString(),
      packageCount: (json['packageCount'] as num?)?.toInt() ?? 0,
      grossWeight: (json['grossWeight'] as num?)?.toDouble(),
      status: json['status']?.toString() ?? 'Draft',
      currencyCode: json['currencyCode']?.toString() ?? 'PKR',
    );
  }
}

class CargoTrackingEvent {
  const CargoTrackingEvent({
    required this.id,
    required this.newStatus,
    this.remarks,
    this.location,
    required this.source,
    required this.eventDate,
  });

  final int id;
  final String newStatus;
  final String? remarks;
  final String? location;
  final String source;
  final DateTime eventDate;

  factory CargoTrackingEvent.fromJson(Map<String, dynamic> json) {
    return CargoTrackingEvent(
      id: (json['id'] as num?)?.toInt() ?? 0,
      newStatus: json['newStatus']?.toString() ?? '',
      remarks: json['remarks']?.toString(),
      location: json['location']?.toString(),
      source: json['source']?.toString() ?? 'Mobile',
      eventDate: DateTime.tryParse(json['eventDate']?.toString() ?? '') ??
          DateTime.now().toUtc(),
    );
  }
}

class CargoShipmentDetail {
  const CargoShipmentDetail({
    required this.summary,
    this.cargoDescription,
    required this.trackingHistory,
  });

  final CargoShipmentItem summary;
  final String? cargoDescription;
  final List<CargoTrackingEvent> trackingHistory;

  factory CargoShipmentDetail.fromJson(Map<String, dynamic> json) {
    final summaryMap =
        (json['summary'] as Map<String, dynamic>?) ?? const <String, dynamic>{};
    final historyRaw = (json['trackingHistory'] as List<dynamic>?) ?? const [];
    return CargoShipmentDetail(
      summary: CargoShipmentItem.fromJson(summaryMap),
      cargoDescription: json['cargoDescription']?.toString(),
      trackingHistory: historyRaw
          .whereType<Map<String, dynamic>>()
          .map(CargoTrackingEvent.fromJson)
          .toList(),
    );
  }
}

class CargoOfflineAction {
  const CargoOfflineAction({
    required this.id,
    required this.actionType,
    required this.targetId,
    required this.payload,
    required this.queuedAtUtc,
    this.status = 'pending',
    this.attempts = 0,
    this.lastError,
    this.ownerUserId,
    this.ownerTenantId,
  });

  final String id;
  final String actionType;
  final int targetId;
  final Map<String, dynamic> payload;
  final String queuedAtUtc;
  final String status;
  final int attempts;
  final String? lastError;
  final int? ownerUserId;
  final int? ownerTenantId;

  Map<String, dynamic> toJson() => {
        'id': id,
        'actionType': actionType,
        'targetId': targetId,
        'payload': payload,
        'queuedAtUtc': queuedAtUtc,
        'status': status,
        'attempts': attempts,
        if (lastError != null) 'lastError': lastError,
        if (ownerUserId != null) 'ownerUserId': ownerUserId,
        if (ownerTenantId != null) 'ownerTenantId': ownerTenantId,
      };

  factory CargoOfflineAction.fromJson(Map<String, dynamic> json) {
    final id = json['id']?.toString();
    final actionType = json['actionType']?.toString();
    final targetId = json['targetId'];
    final payload = json['payload'];
    final queuedAtUtc = json['queuedAtUtc']?.toString();

    if (id == null ||
        id.isEmpty ||
        (actionType != 'tracking' && actionType != 'pod') ||
        targetId is! num ||
        targetId <= 0 ||
        payload is! Map ||
        queuedAtUtc == null ||
        DateTime.tryParse(queuedAtUtc) == null) {
      throw const FormatException('Invalid Cargo offline queue record.');
    }

    final status = json['status']?.toString() ?? 'pending';
    if (!const {'pending', 'failed', 'conflict'}.contains(status)) {
      throw const FormatException('Invalid Cargo offline queue status.');
    }

    final attempts = json['attempts'];
    if (attempts != null && (attempts is! num || attempts < 0)) {
      throw const FormatException('Invalid Cargo offline queue attempt count.');
    }

    return CargoOfflineAction(
      id: id,
      actionType: actionType!,
      targetId: targetId.toInt(),
      payload: Map<String, dynamic>.from(payload),
      queuedAtUtc: queuedAtUtc,
      status: status,
      attempts: (attempts as num?)?.toInt() ?? 0,
      lastError: json['lastError']?.toString(),
      ownerUserId: (json['ownerUserId'] as num?)?.toInt(),
      ownerTenantId: (json['ownerTenantId'] as num?)?.toInt(),
    );
  }

  bool belongsTo({required int userId, required int tenantId}) =>
      ownerUserId == userId && ownerTenantId == tenantId;

  CargoOfflineAction copyWith({
    String? status,
    int? attempts,
    String? lastError,
  }) =>
      CargoOfflineAction(
        id: id,
        actionType: actionType,
        targetId: targetId,
        payload: payload,
        queuedAtUtc: queuedAtUtc,
        status: status ?? this.status,
        attempts: attempts ?? this.attempts,
        lastError: lastError ?? this.lastError,
        ownerUserId: ownerUserId,
        ownerTenantId: ownerTenantId,
      );
}
