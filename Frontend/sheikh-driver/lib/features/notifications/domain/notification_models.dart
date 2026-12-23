class AppNotification {
  const AppNotification({
    required this.id,
    required this.title,
    required this.message,
    required this.type,
    required this.isRead,
    required this.createdAt,
    this.module,
    this.referenceId,
    this.priority = 2,
    this.isArchived = false,
    this.channel = 'InApp',
    this.groupIds = const [],
  });

  final int id;
  final String title;
  final String message;
  final String type;
  final bool isRead;
  final DateTime createdAt;
  final String? module;
  final int? referenceId;
  final int priority;
  final bool isArchived;
  final String channel;

  /// The inbox shows (and the unread badge counts) only these channels.
  /// Email / SMS / WhatsApp are delivery records, not inbox items.
  static const inboxChannels = {'InApp', 'Browser', 'Push'};

  bool get isInboxChannel => inboxChannels.contains(channel);

  /// Ids of every notification collapsed into this row by de-duplication.
  /// Marking the row read must mark all of them, or the unread badge (which
  /// counts the hidden duplicates) stays ahead of the visible list.
  final List<int> groupIds;

  List<int> get allIds => groupIds.isEmpty ? [id] : groupIds;

  AppNotification withGroup(List<int> ids) => AppNotification(
        id: id,
        title: title,
        message: message,
        type: type,
        isRead: isRead,
        createdAt: createdAt,
        module: module,
        referenceId: referenceId,
        priority: priority,
        isArchived: isArchived,
        channel: channel,
        groupIds: ids,
      );

  String get category {
    final m = (module ?? '').trim();
    if (m.isNotEmpty) return m;
    final t = type.toLowerCase();
    if (t.contains('trip') || t.contains('booking')) return 'Trips';
    if (t.contains('payment') || t.contains('earning')) return 'Earnings';
    if (t.contains('fuel')) return 'Fuel';
    if (t.contains('sos')) return 'SOS';
    if (t.contains('vehicle') || t.contains('gps')) return 'Fleet';
    return 'System';
  }

  /// Alert-type rows mirror an incident the Alerts module tracks (SOS,
  /// vehicle offline, escalations, fleet anomalies). They need someone to act,
  /// not just to read, so the Notification Center keeps them apart from
  /// plain informational notifications.
  bool get isAlertType {
    final t = type.toLowerCase();
    final m = (module ?? '').toLowerCase();
    // The reliable signal is a backend tag. Until GPS alerts carry
    // module == 'Alerts' (or a referenceId pointing at the alert), match the
    // event wording too, so a new driving-safety or security event (harsh
    // braking, overspeed, geofence, tamper, power cut, crash, ...) does not
    // leak into the notifications inbox as it did before.
    if (t.contains('sos') || t == 'vehicleoffline') return true;
    if (m.contains('sos') || m.contains('alert')) return true;
    final text = '$title $message'.toLowerCase();
    return kAlertEventPhrases.any(text.contains);
  }

  /// How urgent an alert-type row is. Plain notifications are [info].
  NotificationSeverity get severity {
    if (!isAlertType) return NotificationSeverity.info;
    final text = '$title $message ${type.toLowerCase()}'.toLowerCase();
    return kCriticalAlertPhrases.any(text.contains)
        ? NotificationSeverity.critical
        : NotificationSeverity.warning;
  }

  /// Ignition / ACC ON or OFF event — routine, high volume, so the feed
  /// groups consecutive ones per vehicle.
  bool get isIgnitionEvent {
    if (isAlertType) return false;
    return '$title $message'.toLowerCase().contains('ignition');
  }

  /// true = ignition ON, false = OFF, null when the row does not say.
  bool? get ignitionOn {
    if (!isIgnitionEvent) return null;
    final s = '$title $message'.toLowerCase();
    if (RegExp(r'ignition\s+on\b|turned\s+on\b').hasMatch(s)) return true;
    if (RegExp(r'ignition\s+off\b|turned\s+off\b').hasMatch(s)) return false;
    return null;
  }

  /// Plate / vehicle label named in the text ("Vehicle BWY 217: ..."), used
  /// to group ignition events of the same vehicle.
  String? get vehicleLabel {
    final m = RegExp(r'Vehicle\s+([^:.]+?)\s*:').firstMatch(message) ??
        RegExp(r'Vehicle\s+([^:.]+?)\s*:').firstMatch(title);
    final v = m?.group(1)?.trim();
    return (v == null || v.isEmpty) ? null : v;
  }

  factory AppNotification.fromJson(Map<String, dynamic> json) {
    final typeRaw = json['type'];
    String typeName;
    if (typeRaw is int) {
      typeName = _typeName(typeRaw);
    } else {
      typeName = typeRaw?.toString() ?? 'System';
    }

    return AppNotification(
      id: json['id'] as int? ?? 0,
      title: json['title'] as String? ?? '',
      message: json['message'] as String? ?? '',
      type: typeName,
      isRead: json['isRead'] as bool? ?? false,
      createdAt: parseApiDateTime(json['createdAt']?.toString()),
      module: json['module'] as String?,
      referenceId: json['referenceId'] as int?,
      priority: (json['priority'] as num?)?.toInt() ?? 2,
      isArchived: json['isArchived'] as bool? ?? false,
      channel: (json['channel'] as String?)?.trim().isNotEmpty == true
          ? (json['channel'] as String).trim()
          : 'InApp',
    );
  }

  /// API stores UTC; values often arrive without a `Z` suffix. Treat bare timestamps as UTC.
  static DateTime parseApiDateTime(String? raw) {
    if (raw == null || raw.isEmpty) return DateTime.now().toUtc();
    final parsed = DateTime.tryParse(raw);
    if (parsed == null) return DateTime.now().toUtc();
    if (parsed.isUtc) return parsed;
    final hasZone = raw.endsWith('Z') ||
        raw.contains('+') ||
        RegExp(r'-\d{2}:\d{2}$').hasMatch(raw);
    if (hasZone) return parsed.toUtc();
    return DateTime.utc(
      parsed.year,
      parsed.month,
      parsed.day,
      parsed.hour,
      parsed.minute,
      parsed.second,
      parsed.millisecond,
      parsed.microsecond,
    );
  }

  static String _typeName(int value) => switch (value) {
        1 => 'BookingCreated',
        2 => 'TripDelayed',
        3 => 'VehicleOffline',
        4 => 'PaymentReceived',
        5 => 'EngineCommandSent',
        6 => 'Sos',
        7 => 'TripDriverAssigned',
        8 => 'TripStarted',
        9 => 'TripCompleted',
        10 => 'TripCancelled',
        11 => 'TripUpdated',
        12 => 'TripDriverArriving',
        13 => 'TripCreated',
        14 => 'DriverFatigue',
        15 => 'TravelReminder',
        16 => 'CargoNotification',
        17 => 'DrivingAnomaly',
        18 => 'MaintenanceScheduled',
        19 => 'MaintenanceDue',
        20 => 'VehicleDocumentExpiring',
        21 => 'DriverLicenceExpiring',
        22 => 'AccidentRisk',
        23 => 'PowerCut',
        24 => 'LowBattery',
        _ => 'System',
      };
}

/// Event wording that marks a notification as an Alert (someone must act),
/// kept separate from plain notifications. A stop-gap until the backend tags
/// GPS alerts with module/referenceId; keep it broad but specific.
const kAlertEventPhrases = <String>[
  'escalation',
  'fleet anomaly',
  'offline',
  'vehicle_offline',
  'not reported gps',
  'harsh brak',
  'hard stop',
  'harsh accel',
  'rapid accel',
  'harsh corner',
  'overspeed',
  'over speed',
  'speeding',
  'geofence',
  'geo-fence',
  'geo fence',
  'tamper',
  'device removed',
  'gps unplug',
  'power cut',
  'power disconnect',
  'main power',
  'battery disconnect',
  'unplug',
  'crash',
  'impact',
  'collision',
  'unauthorized',
  'unauthorised',
  'towing',
  'tow detected',
  'panic',
  'sos',
  'fatigue',
  'drowsi',
];

/// Alert phrases that are immediate (critical). Everything else is a warning.
const kCriticalAlertPhrases = <String>[
  'sos',
  'panic',
  'crash',
  'impact',
  'collision',
  'offline',
  'vehicle_offline',
  'not reported gps',
  'escalation',
  'tamper',
  'power cut',
  'power disconnect',
  'battery disconnect',
  'unplug',
  'unauthorized',
  'unauthorised',
  'towing',
  'tow detected',
];

/// Urgency of a Notification Center row.
enum NotificationSeverity { critical, warning, info }

class ForegroundBannerEvent {
  const ForegroundBannerEvent({
    required this.title,
    required this.body,
    this.route,
    this.notificationId,
  });

  final String title;
  final String body;
  final String? route;
  final int? notificationId;
}
