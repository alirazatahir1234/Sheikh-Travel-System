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
    this.channel,
    this.templateKey,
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
  final String? channel;
  final String? templateKey;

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
      title: collapseDuplicateTitlePrefix(json['title'] as String? ?? ''),
      message: json['message'] as String? ?? '',
      type: typeName,
      isRead: json['isRead'] as bool? ?? false,
      createdAt: parseApiDateTime(json['createdAt']?.toString()),
      module: json['module'] as String?,
      referenceId: json['referenceId'] as int?,
      priority: (json['priority'] as num?)?.toInt() ?? 2,
      isArchived: json['isArchived'] as bool? ?? false,
      channel: json['channel'] as String?,
      templateKey: json['templateKey'] as String?,
    );
  }

  static String collapseDuplicateTitlePrefix(String raw) {
    final trimmed = raw.trim();
    final colon = trimmed.indexOf(':');
    if (colon <= 0 || colon >= trimmed.length - 1) return trimmed;
    final prefix = trimmed.substring(0, colon).trim();
    final rest = trimmed.substring(colon + 1).trimLeft();
    if (prefix.isNotEmpty && rest.toLowerCase().startsWith(prefix.toLowerCase())) {
      final after = rest.substring(prefix.length);
      if (after.isEmpty || !RegExp(r'^[a-zA-Z0-9]').hasMatch(after)) {
        return rest;
      }
    }
    return trimmed;
  }

  static List<AppNotification> dedupeChannelSiblings(List<AppNotification> items) {
    final result = <AppNotification>[];
    for (final candidate in items) {
      final candidateChannel = (candidate.channel ?? 'InApp').trim().toLowerCase();
      final candidateKey = _siblingKey(candidate);
      final idx = result.indexWhere((existing) {
        if (existing.id == candidate.id) return true;
        final existingChannel = (existing.channel ?? 'InApp').trim().toLowerCase();
        if (existingChannel == candidateChannel) return false;
        if (_siblingKey(existing) != candidateKey) return false;
        return existing.createdAt.difference(candidate.createdAt).inSeconds.abs() <= 60;
      });
      if (idx == -1) {
        result.add(candidate);
      } else if (_channelRank(candidate.channel) < _channelRank(result[idx].channel)) {
        result[idx] = candidate;
      }
    }
    return result;
  }

  static String _siblingKey(AppNotification item) {
    final tk = (item.templateKey ?? '').trim();
    final keyPart = (tk.isNotEmpty ? tk : item.title.trim()).toLowerCase();
    return '${item.type}|${item.referenceId ?? 0}|$keyPart';
  }

  static int _channelRank(String? channel) =>
      switch ((channel ?? 'InApp').trim().toLowerCase()) {
        'inapp' => 0,
        'browser' => 1,
        'push' => 2,
        'email' => 3,
        'sms' => 4,
        'whatsapp' => 5,
        _ => 6,
      };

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
        _ => 'System',
      };
}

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
