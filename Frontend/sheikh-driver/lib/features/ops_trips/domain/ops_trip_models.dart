class OpsTripListItem {
  const OpsTripListItem({
    required this.id,
    required this.tripNumber,
    required this.tripDate,
    required this.plannedStart,
    required this.status,
    required this.priority,
    required this.tripType,
    this.bookingNumber,
    this.customerName,
    this.driverId,
    this.driverName,
    this.vehicleId,
    this.vehicleName,
    this.routeName,
    this.pickupAddress,
    this.destinationAddress,
    this.plannedEnd,
    this.gpsOnline = false,
  });

  final int id;
  final String tripNumber;
  final DateTime tripDate;
  final DateTime plannedStart;
  final DateTime? plannedEnd;
  final String status;
  final String priority;
  final String tripType;
  final String? bookingNumber;
  final String? customerName;
  final int? driverId;
  final String? driverName;
  final int? vehicleId;
  final String? vehicleName;
  final String? routeName;
  final String? pickupAddress;
  final String? destinationAddress;
  final bool gpsOnline;

  factory OpsTripListItem.fromJson(Map<String, dynamic> json) {
    return OpsTripListItem(
      id: _asInt(json['id']),
      tripNumber: json['tripNumber'] as String? ?? '',
      tripDate: _date(json['tripDate']) ?? DateTime.now(),
      plannedStart: _date(json['plannedStart']) ?? DateTime.now(),
      plannedEnd: _date(json['plannedEnd']),
      status: (json['status'] ?? '').toString(),
      priority: (json['priority'] ?? 'Normal').toString(),
      tripType: (json['tripType'] ?? '').toString(),
      bookingNumber: json['bookingNumber'] as String?,
      customerName: json['customerName'] as String?,
      driverId: _asIntOrNull(json['driverId']),
      driverName: json['driverName'] as String?,
      vehicleId: _asIntOrNull(json['vehicleId']),
      vehicleName: json['vehicleName'] as String?,
      routeName: json['routeName'] as String?,
      pickupAddress: json['pickupAddress'] as String?,
      destinationAddress: json['destinationAddress'] as String?,
      gpsOnline: json['gpsOnline'] as bool? ?? false,
    );
  }
}

class OpsTripDetail {
  const OpsTripDetail({
    required this.id,
    required this.tripNumber,
    required this.tripName,
    required this.status,
    required this.priority,
    required this.tripType,
    required this.tripDate,
    required this.plannedStart,
    required this.passengerCount,
    required this.openAlertCount,
    this.bookingNumber,
    this.customerName,
    this.driverId,
    this.driverName,
    this.vehicleId,
    this.vehicleName,
    this.routeName,
    this.pickupAddress,
    this.destinationAddress,
    this.plannedEnd,
    this.actualStart,
    this.actualEnd,
    this.driverNotes,
    this.gpsOnline = false,
    this.timeline = const [],
  });

  final int id;
  final String tripNumber;
  final String tripName;
  final String status;
  final String priority;
  final String tripType;
  final DateTime tripDate;
  final DateTime plannedStart;
  final DateTime? plannedEnd;
  final DateTime? actualStart;
  final DateTime? actualEnd;
  final int passengerCount;
  final int openAlertCount;
  final String? bookingNumber;
  final String? customerName;
  final int? driverId;
  final String? driverName;
  final int? vehicleId;
  final String? vehicleName;
  final String? routeName;
  final String? pickupAddress;
  final String? destinationAddress;
  final String? driverNotes;
  final bool gpsOnline;
  final List<OpsTripTimelineEvent> timeline;

  factory OpsTripDetail.fromJson(Map<String, dynamic> json) {
    final rawTimeline = json['timeline'];
    final timeline = rawTimeline is List
        ? rawTimeline
            .whereType<Map<dynamic, dynamic>>()
            .map((e) =>
                OpsTripTimelineEvent.fromJson(Map<String, dynamic>.from(e)))
            .toList()
        : const <OpsTripTimelineEvent>[];

    return OpsTripDetail(
      id: json['id'] as int? ?? 0,
      tripNumber: json['tripNumber'] as String? ?? '',
      tripName: json['tripName'] as String? ?? '',
      status: (json['status'] ?? '').toString(),
      priority: (json['priority'] ?? 'Normal').toString(),
      tripType: (json['tripType'] ?? '').toString(),
      tripDate: _date(json['tripDate']) ?? DateTime.now(),
      plannedStart: _date(json['plannedStart']) ?? DateTime.now(),
      plannedEnd: _date(json['plannedEnd']),
      actualStart: _date(json['actualStart']),
      actualEnd: _date(json['actualEnd']),
      passengerCount: json['passengerCount'] as int? ?? 0,
      openAlertCount: json['openAlertCount'] as int? ?? 0,
      bookingNumber: json['bookingNumber'] as String?,
      customerName: json['customerName'] as String?,
      driverId: json['driverId'] as int?,
      driverName: json['driverName'] as String?,
      vehicleId: json['vehicleId'] as int?,
      vehicleName: json['vehicleName'] as String?,
      routeName: json['routeName'] as String?,
      pickupAddress: json['pickupAddress'] as String?,
      destinationAddress: json['destinationAddress'] as String?,
      driverNotes: json['driverNotes'] as String?,
      gpsOnline: json['gpsOnline'] as bool? ?? false,
      timeline: timeline,
    );
  }
}

class OpsTripTimelineEvent {
  const OpsTripTimelineEvent({
    required this.id,
    required this.toStatus,
    required this.changedAtUtc,
    this.fromStatus,
    this.changedBy,
    this.note,
  });

  final int id;
  final String? fromStatus;
  final String toStatus;
  final DateTime changedAtUtc;
  final String? changedBy;
  final String? note;

  factory OpsTripTimelineEvent.fromJson(Map<String, dynamic> json) {
    return OpsTripTimelineEvent(
      id: json['id'] as int? ?? 0,
      fromStatus:
          json['fromStatus']?.toString(),
      toStatus: (json['toStatus'] ?? '').toString(),
      changedAtUtc: _date(json['changedAtUtc']) ??
          DateTime.now().toUtc(),
      changedBy: json['changedBy'] as String?,
      note: json['note'] as String?,
    );
  }
}

class OpsTripsDashboard {
  const OpsTripsDashboard({
    this.total = 0,
    this.scheduled = 0,
    this.inProgress = 0,
    this.completed = 0,
    this.cancelled = 0,
    this.delayed = 0,
  });

  final int total;
  final int scheduled;
  final int inProgress;
  final int completed;
  final int cancelled;
  final int delayed;

  factory OpsTripsDashboard.fromJson(Map<String, dynamic> json) {
    int n(String a, [String? b]) {
      final v = json[a] ?? (b != null ? json[b] : null);
      if (v is int) return v;
      if (v is num) return v.toInt();
      if (v is String) return int.tryParse(v) ?? 0;
      return 0;
    }

    // Prefer backend TripDashboardDto keys (totalTrips / scheduledTrips / …).
    return OpsTripsDashboard(
      total: _firstNonZero([
        n('totalTrips', 'TotalTrips'),
        n('total', 'Total'),
      ]),
      scheduled: _firstNonZero([
        n('scheduledTrips', 'ScheduledTrips'),
        n('scheduled', 'Scheduled'),
      ]),
      inProgress: _firstNonZero([
        n('ongoingTrips', 'OngoingTrips'),
        n('inProgress', 'InProgress'),
        n('started', 'Started') + n('enroute', 'Enroute'),
      ]),
      completed: _firstNonZero([
        n('completedTrips', 'CompletedTrips'),
        n('completed', 'Completed'),
      ]),
      cancelled: _firstNonZero([
        n('cancelledTrips', 'CancelledTrips'),
        n('cancelled', 'Cancelled'),
      ]),
      delayed: _firstNonZero([
        n('delayedTrips', 'DelayedTrips'),
        n('delayed', 'Delayed'),
      ]),
    );
  }

  static int _firstNonZero(List<int> values) {
    for (final v in values) {
      if (v != 0) return v;
    }
    return values.isEmpty ? 0 : values.first;
  }

  static const empty = OpsTripsDashboard();
}

DateTime? _date(Object? raw) {
  if (raw == null) return null;
  if (raw is DateTime) return raw;
  return DateTime.tryParse(raw.toString());
}

int _asInt(Object? raw) => _asIntOrNull(raw) ?? 0;

int? _asIntOrNull(Object? raw) {
  if (raw == null) return null;
  if (raw is int) return raw;
  if (raw is num) return raw.toInt();
  return int.tryParse(raw.toString());
}
