class AiChatMessage {
  const AiChatMessage({
    required this.role,
    required this.content,
    this.structuredPayload,
    this.toolUsed,
    this.createdAt,
  });

  final String role;
  final String content;
  final String? structuredPayload;
  final String? toolUsed;
  final DateTime? createdAt;

  bool get isUser => role.toLowerCase() == 'user';
  bool get isAssistant => role.toLowerCase() == 'assistant';

  factory AiChatMessage.fromJson(Map<String, dynamic> json) => AiChatMessage(
        role: json['role']?.toString() ?? json['Role']?.toString() ?? '',
        content:
            json['content']?.toString() ?? json['Content']?.toString() ?? '',
        structuredPayload: json['structuredPayload']?.toString() ??
            json['StructuredPayload']?.toString(),
        toolUsed:
            json['toolUsed']?.toString() ?? json['ToolUsed']?.toString(),
        createdAt: DateTime.tryParse(
          json['createdAt']?.toString() ??
              json['CreatedAt']?.toString() ??
              '',
        ),
      );
}

class AiChatSession {
  const AiChatSession({
    required this.id,
    required this.title,
    required this.createdAt,
    required this.updatedAt,
    required this.messageCount,
  });

  final String id;
  final String title;
  final DateTime? createdAt;
  final DateTime? updatedAt;
  final int messageCount;

  factory AiChatSession.fromJson(Map<String, dynamic> json) => AiChatSession(
        id: json['id']?.toString() ?? json['Id']?.toString() ?? '',
        title: json['title']?.toString() ?? json['Title']?.toString() ?? 'Chat',
        createdAt: DateTime.tryParse(
          json['createdAt']?.toString() ?? json['CreatedAt']?.toString() ?? '',
        ),
        updatedAt: DateTime.tryParse(
          json['updatedAt']?.toString() ?? json['UpdatedAt']?.toString() ?? '',
        ),
        messageCount: (json['messageCount'] as num?)?.toInt() ??
            (json['MessageCount'] as num?)?.toInt() ??
            0,
      );
}

class AiChatTurnResponse {
  const AiChatTurnResponse({
    required this.sessionId,
    required this.answer,
    required this.mode,
    required this.usedLlm,
    required this.provider,
    this.model,
    this.suggestedPrompts = const [],
    this.toolsUsed = const [],
    this.cards = const [],
  });

  final String sessionId;
  final String answer;
  final String mode;
  final bool usedLlm;
  final String provider;
  final String? model;
  final List<String> suggestedPrompts;
  final List<String> toolsUsed;

  /// Vehicles this answer looked up (API `cards`, max 3).
  final List<AiVehicleCard> cards;

  bool get pendingConfirmation =>
      toolsUsed.any((t) => t.toLowerCase() == 'pending_confirm');

  List<String> get displayTools => toolsUsed
      .where((t) => !const {'llm_chat', 'llm_fallback', 'pending_confirm'}
          .contains(t.toLowerCase()))
      .toList();

  factory AiChatTurnResponse.fromJson(Map<String, dynamic> json) {
    List<String> strings(dynamic v) {
      if (v is! List) return const [];
      return v.map((e) => e.toString()).where((s) => s.isNotEmpty).toList();
    }

    return AiChatTurnResponse(
      sessionId:
          json['sessionId']?.toString() ?? json['SessionId']?.toString() ?? '',
      answer: json['answer']?.toString() ?? json['Answer']?.toString() ?? '',
      mode: json['mode']?.toString() ?? json['Mode']?.toString() ?? 'rules',
      usedLlm: json['usedLlm'] == true || json['UsedLlm'] == true,
      provider: json['provider']?.toString() ??
          json['Provider']?.toString() ??
          'None',
      model: json['model']?.toString() ?? json['Model']?.toString(),
      suggestedPrompts: strings(
        json['suggestedPrompts'] ?? json['SuggestedPrompts'],
      ),
      toolsUsed: strings(json['toolsUsed'] ?? json['ToolsUsed']),
      cards: AiVehicleCard.listFromJson(json['cards'] ?? json['Cards']),
    );
  }
}

/// A vehicle the answer is about (API `AiAnswerCardDto`). The driver app shows it as a
/// small card: plate, status, address and how long ago the last fix was. No map, no buttons.
class AiVehicleCard {
  const AiVehicleCard({
    required this.vehicleId,
    required this.status,
    this.plate,
    this.name,
    this.address,
    this.lastUpdateUtc,
    this.latitude,
    this.longitude,
    this.speedKmh,
    this.model,
    this.driverName,
    this.driverPhone,
  });

  final int vehicleId;
  final String? plate;
  final String? name;

  /// Moving | Idle | Parked | Offline | SOS | Unknown
  final String status;
  final String? address;
  final DateTime? lastUpdateUtc;
  final double? latitude;
  final double? longitude;
  final double? speedKmh;

  /// "Toyota Hiace 2022"; null when the vehicle has no make, model or year.
  final String? model;
  final String? driverName;

  /// Shown on screen only (call button); never stored with the chat.
  final String? driverPhone;

  bool get hasPosition => latitude != null && longitude != null;

  /// Second line under the plate: the model, else the vehicle name.
  String? get subtitle => (model?.isNotEmpty ?? false)
      ? model
      : ((plate?.isNotEmpty ?? false) ? name : null);

  /// "32.2614°N, 74.6613°E"; empty without a position.
  String get coordinatesLabel {
    final lat = latitude, lng = longitude;
    if (lat == null || lng == null) return '';
    return '${lat.abs().toStringAsFixed(4)}°${lat < 0 ? 'S' : 'N'}, '
        '${lng.abs().toStringAsFixed(4)}°${lng < 0 ? 'W' : 'E'}';
  }

  /// First [parts] comma-separated pieces of the address ("Pasrur, Punjab").
  String place(int parts) => (address ?? '')
      .split(',')
      .map((p) => p.trim())
      .where((p) => p.isNotEmpty)
      .take(parts)
      .join(', ');

  String get speedLabel =>
      speedKmh == null ? '—' : '${speedKmh!.round()} km/h';

  /// "Ahmed Khan" → "AK".
  String get driverInitials {
    final words = (driverName ?? '')
        .trim()
        .split(RegExp(r'\s+'))
        .where((w) => w.isNotEmpty)
        .toList();
    if (words.isEmpty) return '';
    if (words.length == 1) {
      final w = words.first;
      return (w.length > 1 ? w.substring(0, 2) : w).toUpperCase();
    }
    return (words.first[0] + words.last[0]).toUpperCase();
  }

  /// tel: link with digits and a leading + only; null when nothing dialable.
  Uri? get telUri {
    final raw = (driverPhone ?? '').trim();
    final clean = raw.replaceAll(RegExp(r'(?!^\+)[^\d]'), '');
    return RegExp(r'\d{5,}').hasMatch(clean) ? Uri(scheme: 'tel', path: clean) : null;
  }

  /// Google Maps at the vehicle's position.
  String? get externalMapUrl => hasPosition
      ? 'https://www.google.com/maps/search/?api=1&query='
          '${latitude!.toStringAsFixed(6)},${longitude!.toStringAsFixed(6)}'
      : null;

  String get title => (plate?.isNotEmpty ?? false)
      ? plate!
      : ((name?.isNotEmpty ?? false) ? name! : 'Vehicle $vehicleId');

  /// Same states as the ERP: Live < 5 min, Stale 5–30 min, Offline > 30 min or unknown.
  String freshness([DateTime? nowUtc]) {
    final at = lastUpdateUtc;
    if (at == null) return 'Offline';
    final mins = (nowUtc ?? DateTime.now().toUtc()).difference(at).inSeconds / 60;
    if (mins < 5) return 'Live';
    if (mins <= 30) return 'Stale';
    return 'Offline';
  }

  static List<AiVehicleCard> listFromJson(dynamic v) {
    if (v is! List) return const [];
    return v
        .whereType<Map>()
        .map((m) => AiVehicleCard.fromJson(Map<String, dynamic>.from(m)))
        .where((c) => c.vehicleId > 0)
        .take(3)
        .toList();
  }

  factory AiVehicleCard.fromJson(Map<String, dynamic> json) {
    final raw = (json['lastUpdateUtc'] ?? json['LastUpdateUtc'])?.toString();
    DateTime? at;
    if (raw != null && raw.isNotEmpty) {
      final hasZone =
          raw.endsWith('Z') || RegExp(r'[+-]\d{2}:\d{2}$').hasMatch(raw);
      at = DateTime.tryParse(hasZone ? raw : '${raw}Z')?.toUtc();
    }
    String? text(String a, String b) {
      final s = (json[a] ?? json[b])?.toString();
      return (s == null || s.isEmpty) ? null : s;
    }

    double? number(String a, String b) {
      final v = json[a] ?? json[b];
      return v is num ? v.toDouble() : double.tryParse(v?.toString() ?? '');
    }

    return AiVehicleCard(
      vehicleId:
          ((json['vehicleId'] ?? json['VehicleId']) as num?)?.toInt() ?? 0,
      plate: text('plate', 'Plate'),
      name: text('name', 'Name'),
      status: text('status', 'Status') ?? 'Unknown',
      address: text('address', 'Address'),
      lastUpdateUtc: at,
      latitude: number('latitude', 'Latitude'),
      longitude: number('longitude', 'Longitude'),
      speedKmh: number('speedKmh', 'SpeedKmh'),
      model: text('model', 'Model'),
      driverName: text('driverName', 'DriverName'),
      driverPhone: text('driverPhone', 'DriverPhone'),
    );
  }
}

class AiProviderHealth {
  const AiProviderHealth({
    required this.provider,
    this.model,
    this.endpoint,
    required this.configured,
    required this.reachable,
    required this.statusMessage,
  });

  final String provider;
  final String? model;
  final String? endpoint;
  final bool configured;
  final bool reachable;
  final String statusMessage;

  factory AiProviderHealth.fromJson(Map<String, dynamic> json) =>
      AiProviderHealth(
        provider: json['provider']?.toString() ??
            json['Provider']?.toString() ??
            'None',
        model: json['model']?.toString() ?? json['Model']?.toString(),
        endpoint: json['endpoint']?.toString() ?? json['Endpoint']?.toString(),
        configured: json['configured'] == true || json['Configured'] == true,
        reachable: json['reachable'] == true || json['Reachable'] == true,
        statusMessage: json['statusMessage']?.toString() ??
            json['StatusMessage']?.toString() ??
            '',
      );
}

class AiToolInfo {
  const AiToolInfo({
    required this.name,
    required this.description,
    required this.kind,
    required this.requiresConfirmation,
  });

  final String name;
  final String description;
  final String kind;
  final bool requiresConfirmation;

  factory AiToolInfo.fromJson(Map<String, dynamic> json) => AiToolInfo(
        name: json['name']?.toString() ?? json['Name']?.toString() ?? '',
        description: json['description']?.toString() ??
            json['Description']?.toString() ??
            '',
        kind: json['kind']?.toString() ?? json['Kind']?.toString() ?? 'read',
        requiresConfirmation: json['requiresConfirmation'] == true ||
            json['RequiresConfirmation'] == true,
      );
}

class AiChatBubble {
  const AiChatBubble({
    required this.role,
    required this.content,
    this.mode,
    this.usedLlm = false,
    this.tools = const [],
    this.pendingConfirmation = false,
    this.structuredPayload,
    this.toolUsed,
    this.createdAt,
    this.cards = const [],
  });

  final String role;
  final String content;
  final String? mode;
  final bool usedLlm;
  final List<String> tools;
  final bool pendingConfirmation;
  final String? structuredPayload;
  final String? toolUsed;
  final DateTime? createdAt;
  final List<AiVehicleCard> cards;

  bool get isUser => role == 'user';

  AiChatBubble copyWith({
    String? structuredPayload,
    String? toolUsed,
    DateTime? createdAt,
  }) =>
      AiChatBubble(
        role: role,
        content: content,
        mode: mode,
        usedLlm: usedLlm,
        tools: tools,
        pendingConfirmation: pendingConfirmation,
        structuredPayload: structuredPayload ?? this.structuredPayload,
        toolUsed: toolUsed ?? this.toolUsed,
        createdAt: createdAt ?? this.createdAt,
        cards: cards,
      );
}

const defaultAiSuggestions = [
  'How healthy is my fleet today?',
  'Which vehicles are offline?',
  'Show critical GPS alerts',
  'What maintenance is overdue?',
  'Summarize driver risk this week',
];
