import 'package:intl/intl.dart';

class Trip {
  const Trip({
    required this.id,
    required this.bookingNumber,
    required this.customerName,
    required this.routeName,
    required this.pickupTime,
    this.dropoffTime,
    required this.status,
    required this.statusName,
    this.vehicleId,
    this.vehicleName,
    required this.totalAmount,
    this.pickupAddress,
    this.pickupLatitude,
    this.pickupLongitude,
    this.dropoffAddress,
    this.dropLatitude,
    this.dropLongitude,
    this.googleMapsUrl,
    this.googleDirectionsUrl,
    this.tripId,
    this.bookingId,
    this.source = 'Booking',
    this.lifecycleStatus = 0,
    this.lifecycleStatusName = '',
    this.nextActions = const [],
    this.paidAmount = 0,
    this.balanceDue = 0,
    this.paymentRequired = false,
    this.paymentStatus = 'Pending',
    this.pendingAction,
  });

  /// Sentinel used when [pickupTime] is missing from the API payload.
  static final DateTime missingPickupTime =
      DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);

  final int id;
  final String bookingNumber;
  final String customerName;
  final String routeName;
  final DateTime pickupTime;
  final DateTime? dropoffTime;
  final int status;
  final String statusName;
  final int? vehicleId;
  final String? vehicleName;
  final double totalAmount;
  final String? pickupAddress;
  final double? pickupLatitude;
  final double? pickupLongitude;
  final String? dropoffAddress;
  final double? dropLatitude;
  final double? dropLongitude;
  final String? googleMapsUrl;
  final String? googleDirectionsUrl;
  final int? tripId;
  final int? bookingId;
  final String source;

  /// ERP TripStatus int.
  final int lifecycleStatus;
  final String lifecycleStatusName;
  final List<String> nextActions;
  final double paidAmount;
  final double balanceDue;
  final bool paymentRequired;
  final String paymentStatus;

  /// Driver action saved on the phone and not yet confirmed by the server
  /// (offline). The status and buttons already show the step as done.
  final String? pendingAction;

  bool get isPendingSync => pendingAction != null;

  // Legacy booking status helpers (kept for list filters)
  bool get isConfirmed =>
      status == 2 ||
      lifecycleStatus == 2 ||
      lifecycleStatus == 3 ||
      lifecycleStatus == 4;
  bool get isStarted =>
      status == 3 ||
      lifecycleStatus == 5 ||
      lifecycleStatus == 6 ||
      lifecycleStatus == 7 ||
      lifecycleStatus == 8;
  bool get isCompleted => status == 4 || lifecycleStatus == 9;
  bool get isCancelled =>
      status == 5 || lifecycleStatus == 10 || lifecycleStatus == 11;
  bool get isActionable =>
      !isCompleted &&
      !isCancelled &&
      (nextActions.isNotEmpty || isConfirmed || isStarted);

  bool get canAccept => nextActions.contains('Accept');
  bool get canArrive => nextActions.contains('Arrived');
  bool get canOnboard => nextActions.contains('Onboard');
  bool get canComplete => nextActions.contains('Complete');

  /// Reject is only valid before acceptance (Accept + Reject).
  /// Backend may still list Reject after Started; never show it once accepted.
  bool get canReject =>
      nextActions.contains('Reject') && nextActions.contains('Accept');

  bool get hasPickupCoords =>
      pickupLatitude != null &&
      pickupLongitude != null &&
      !(pickupLatitude == 0 && pickupLongitude == 0);

  bool get hasDropCoords =>
      dropLatitude != null &&
      dropLongitude != null &&
      !(dropLatitude == 0 && dropLongitude == 0);

  /// True when the trip DTO already has at least one usable lat/lng pair.
  /// Map previews must not invent or geocode coordinates client-side.
  bool get hasMapPreviewCoords => hasPickupCoords || hasDropCoords;

  bool get canNavigate =>
      hasPickupCoords ||
      hasDropCoords ||
      (googleDirectionsUrl != null && googleDirectionsUrl!.isNotEmpty);

  /// After onboard / enroute, external Navigate should target drop-off.
  bool get shouldNavigateToDropoff =>
      lifecycleStatus == 7 || // Enroute
      canComplete;

  /// Whether navigation actually heads to the drop-off: the leg the trip is
  /// on, unless that point has no coordinates and only the other one does.
  /// Labels and map targets both use this, so they can't disagree.
  bool get navigatesToDropoff => shouldNavigateToDropoff
      ? hasDropCoords || !hasPickupCoords
      : !hasPickupCoords && hasDropCoords;

  /// The driver's next lifecycle step, in the same order as the trip screen's
  /// main button (null when there is none).
  String? get nextStepAction {
    if (isCompleted || isCancelled) return null;
    if (canAccept) return 'Accept';
    if (canArrive) return 'Arrived';
    if (canOnboard) return 'Onboard';
    if (canComplete) return 'Complete';
    return null;
  }

  /// True when [pickupTime] came from the API (not the missing-date sentinel).
  bool get hasScheduledPickup =>
      pickupTime.millisecondsSinceEpoch !=
      missingPickupTime.millisecondsSinceEpoch;

  /// Pickup instant in the device local timezone (safe for UTC or local ISO).
  DateTime get pickupTimeLocal => pickupTime.toLocal();

  /// Drop-off instant in the device local timezone, if provided by the API.
  DateTime? get dropoffTimeLocal => dropoffTime?.toLocal();

  /// e.g. `Wednesday, 15 October 2026`
  String get scheduledDateLabel => hasScheduledPickup
      ? DateFormat('EEEE, d MMMM yyyy').format(pickupTimeLocal)
      : 'Date unavailable';

  /// Time-only under pickup (full date lives under booking ID).
  /// e.g. `12:36 PM` or `12:36 PM · Overdue`
  String get pickupDateTimeLabel {
    if (!hasScheduledPickup) return 'Time unavailable';
    final time = DateFormat('h:mm a').format(pickupTimeLocal);
    return isPickupOverdue ? '$time · Overdue' : time;
  }

  /// True when scheduled pickup is in the past and the trip is still active.
  bool get isPickupOverdue =>
      hasScheduledPickup &&
      !isCompleted &&
      !isCancelled &&
      pickupTimeLocal.isBefore(DateTime.now());

  /// Scheduled/estimated drop-off time only, or `ETA pending` (never invent).
  String get dropoffDateTimeLabel => dropoffTimeLocal != null
      ? DateFormat('h:mm a').format(dropoffTimeLocal!)
      : 'ETA pending';

  /// A booking the ERP has not turned into an operational trip yet. Its [id]
  /// is a booking id, never a trip id.
  bool get isBookingRow => tripId == null;

  /// Id to use for lifecycle API calls; [actionIdKind] says what it names.
  int get actionId => tripId ?? id;

  /// `trip` or `booking`: sent with every trip action so the server never
  /// confuses trip 45 with booking 45.
  String get actionIdKind => isBookingRow ? 'booking' : 'trip';

  /// Booking id for ETA / GPS endpoints that require `bookingId`.
  int get etaBookingId => bookingId ?? id;

  /// Route id for in-app navigation (list/detail/navigate/payment).
  int get routeId => id;

  /// In-app path for this trip, e.g. `/trips/12` or `/trips/45?kind=booking`.
  /// [suffix] is a sub-page such as `/navigate`.
  String routePath([String suffix = '']) =>
      '/trips/$id$suffix${isBookingRow ? '?kind=booking' : ''}';

  /// Whether this row is the one a route points at. A booking route matches
  /// the booking itself or the trip later made from it; a trip route matches
  /// only that trip.
  bool matchesRoute(int routeId, {required bool booking}) => booking
      ? (bookingId ?? (isBookingRow ? id : null)) == routeId
      : !isBookingRow && (tripId ?? id) == routeId;

  /// Started and not finished (driving to pickup, at pickup, enroute, or
  /// delayed after acceptance).
  bool get isInProgress =>
      !isCompleted &&
      !isCancelled &&
      (lifecycleStatus == 5 ||
          lifecycleStatus == 6 ||
          lifecycleStatus == 7 ||
          (lifecycleStatus == 8 && !canAccept));

  /// Copy with the step of a queued [action] applied locally.
  Trip withPendingAction(
    String action, {
    required int lifecycleStatus,
    required String lifecycleStatusName,
    required List<String> nextActions,
  }) =>
      Trip(
        id: id,
        bookingNumber: bookingNumber,
        customerName: customerName,
        routeName: routeName,
        pickupTime: pickupTime,
        dropoffTime: dropoffTime,
        status: status,
        statusName: statusName,
        vehicleId: vehicleId,
        vehicleName: vehicleName,
        totalAmount: totalAmount,
        pickupAddress: pickupAddress,
        pickupLatitude: pickupLatitude,
        pickupLongitude: pickupLongitude,
        dropoffAddress: dropoffAddress,
        dropLatitude: dropLatitude,
        dropLongitude: dropLongitude,
        googleMapsUrl: googleMapsUrl,
        googleDirectionsUrl: googleDirectionsUrl,
        tripId: tripId,
        bookingId: bookingId,
        source: source,
        lifecycleStatus: lifecycleStatus,
        lifecycleStatusName: lifecycleStatusName,
        nextActions: nextActions,
        paidAmount: paidAmount,
        balanceDue: balanceDue,
        paymentRequired: paymentRequired,
        paymentStatus: paymentStatus,
        pendingAction: action,
      );

  factory Trip.fromJson(Map<String, dynamic> json) {
    final actionsRaw = json['nextActions'];
    final actions = actionsRaw is List
        ? actionsRaw.map((e) => e.toString()).toList()
        : <String>[];

    return Trip(
      id: (json['id'] as num?)?.toInt() ?? (json['Id'] as num?)?.toInt() ?? 0,
      bookingNumber: json['bookingNumber'] as String? ?? '',
      customerName: json['customerName'] as String? ?? '',
      routeName: json['routeName'] as String? ?? '',
      pickupTime: _parseDateTime(json['pickupTime'] ?? json['PickupTime']) ??
          missingPickupTime,
      dropoffTime: _parseDateTime(json['dropoffTime'] ?? json['DropoffTime']),
      status: json['status'] as int? ?? 0,
      statusName: json['statusName'] as String? ?? '',
      vehicleId: json['vehicleId'] as int?,
      vehicleName: json['vehicleName'] as String?,
      totalAmount: (json['totalAmount'] as num?)?.toDouble() ?? 0.0,
      pickupAddress: json['pickupAddress'] as String?,
      pickupLatitude: (json['pickupLatitude'] as num?)?.toDouble(),
      pickupLongitude: (json['pickupLongitude'] as num?)?.toDouble(),
      dropoffAddress: json['dropoffAddress'] as String?,
      dropLatitude: (json['dropLatitude'] as num?)?.toDouble(),
      dropLongitude: (json['dropLongitude'] as num?)?.toDouble(),
      googleMapsUrl: json['googleMapsUrl'] as String?,
      googleDirectionsUrl: json['googleDirectionsUrl'] as String?,
      tripId: json['tripId'] as int?,
      bookingId: json['bookingId'] as int?,
      source: json['source'] as String? ?? 'Booking',
      lifecycleStatus: json['lifecycleStatus'] as int? ?? 0,
      lifecycleStatusName: json['lifecycleStatusName'] as String? ??
          (json['statusName'] as String? ?? ''),
      nextActions: actions,
      paidAmount: (json['paidAmount'] as num?)?.toDouble() ?? 0.0,
      balanceDue: (json['balanceDue'] as num?)?.toDouble() ?? 0.0,
      paymentRequired: json['paymentRequired'] as bool? ?? false,
      paymentStatus: json['paymentStatus'] as String? ?? 'Pending',
    );
  }

  /// Parses API date strings. Keeps UTC when the payload includes a zone (`Z` /
  /// offset) so [toLocal] converts once; zone-less values stay as local wall time.
  static DateTime? _parseDateTime(Object? raw) {
    if (raw == null) return null;
    if (raw is DateTime) return raw;
    final text = raw.toString().trim();
    if (text.isEmpty) return null;
    return DateTime.tryParse(text);
  }
}
