import 'dart:convert';

/// A theft report queued locally while the device has no network connectivity.
class PendingTheftReport {
  const PendingTheftReport({
    required this.vehicleId,
    required this.plateNumber,
    required this.queuedAtUtc,
    this.notes,
  });

  final int vehicleId;
  final String plateNumber;
  final DateTime queuedAtUtc;
  final String? notes;

  Map<String, dynamic> toJson() => {
        'vehicleId': vehicleId,
        'plateNumber': plateNumber,
        'queuedAtUtc': queuedAtUtc.toUtc().toIso8601String(),
        if (notes != null && notes!.isNotEmpty) 'notes': notes,
      };

  static PendingTheftReport? fromJson(dynamic raw) {
    if (raw is! Map) return null;
    final vid = (raw['vehicleId'] as num?)?.toInt();
    final plate = raw['plateNumber']?.toString() ?? '';
    final ts = DateTime.tryParse(raw['queuedAtUtc']?.toString() ?? '');
    if (vid == null || vid <= 0 || ts == null) return null;
    return PendingTheftReport(
      vehicleId: vid,
      plateNumber: plate,
      queuedAtUtc: ts.toUtc(),
      notes: raw['notes']?.toString(),
    );
  }
}

/// Pure-Dart serializable queue for offline theft reports (deduplicated by vehicleId).
class GuardianOfflineTheftQueue {
  static const String storageKey = 'guardian_ai_pending_theft_reports_v1';

  static List<PendingTheftReport> decode(String? encoded) {
    if (encoded == null || encoded.trim().isEmpty) return const [];
    try {
      final list = jsonDecode(encoded);
      if (list is! List) return const [];
      return list
          .map(PendingTheftReport.fromJson)
          .whereType<PendingTheftReport>()
          .toList();
    } catch (_) {
      return const [];
    }
  }

  static String encode(List<PendingTheftReport> items) =>
      jsonEncode(items.map((e) => e.toJson()).toList());

  static List<PendingTheftReport> enqueue(
    List<PendingTheftReport> existing,
    PendingTheftReport report,
  ) {
    final next = existing.where((e) => e.vehicleId != report.vehicleId).toList()
      ..add(report);
    return next;
  }

  static List<PendingTheftReport> removeVehicle(
    List<PendingTheftReport> existing,
    int vehicleId,
  ) =>
      existing.where((e) => e.vehicleId != vehicleId).toList();
}
