import 'dart:async';
import 'package:hive_flutter/hive_flutter.dart';

const _boxName = 'gps_queue';

/// Hard cap so a phone that stays offline for days cannot grow the box
/// without bound. At one fix every ~8 s this is roughly 44 hours of driving.
const kLocationQueueMaxEntries = 20000;

/// Max positions per `/location/batch` request (keeps payloads small on
/// cellular and lets a long offline backlog drain in steps).
const kLocationBatchSize = 200;

class QueuedLocation {
  QueuedLocation({
    required this.vehicleId,
    required this.lat,
    required this.lng,
    required this.speed,
    required this.ts,
    this.bookingId,
    this.heading,
    this.accuracy,
    this.isMocked = false,
  });

  final int vehicleId;
  final double lat;
  final double lng;
  final double speed;
  final int ts; // epoch millis (device clock, UTC)
  final int? bookingId;
  final double? heading;
  final double? accuracy;

  /// The OS flagged this fix as a mock location (fake-GPS app). Sent so the
  /// server can flag or reject spoofed trails rather than trust them.
  final bool isMocked;

  Map<String, dynamic> toMap() => {
        'vehicleId': vehicleId,
        'lat': lat,
        'lng': lng,
        'speed': speed,
        'ts': ts,
        if (bookingId != null) 'bookingId': bookingId,
        if (heading != null) 'heading': heading,
        if (accuracy != null) 'accuracy': accuracy,
        if (isMocked) 'isMocked': true,
      };

  /// Body for `POST /driver-app/location` and one item of `/location/batch`.
  /// `recordedAtUtc` carries the real fix time so offline stretches keep
  /// their timeline instead of collapsing onto the upload second (SG-04).
  Map<String, dynamic> toApiJson() => {
        'vehicleId': vehicleId,
        'latitude': lat,
        'longitude': lng,
        'speed': speed,
        if (bookingId != null) 'bookingId': bookingId,
        'recordedAtUtc':
            DateTime.fromMillisecondsSinceEpoch(ts, isUtc: true)
                .toIso8601String(),
        if (hasReliableHeading) 'heading': heading,
        if (accuracy != null) 'accuracy': accuracy,
        if (isMocked) 'isMocked': true,
      };

  /// Minimum speed (km/h, = 1 m/s) for the bearing to mean anything.
  static const kMinHeadingSpeedKmh = 3.6;

  /// Android reports no bearing as 0.0 ("north"), and a stopped or crawling
  /// vehicle has no real direction, so heading is only sent while moving.
  bool get hasReliableHeading =>
      heading != null && heading! >= 0 && speed >= kMinHeadingSpeedKmh;

  factory QueuedLocation.fromMap(Map<dynamic, dynamic> map) => QueuedLocation(
        vehicleId: map['vehicleId'] as int,
        lat: (map['lat'] as num).toDouble(),
        lng: (map['lng'] as num).toDouble(),
        speed: (map['speed'] as num).toDouble(),
        ts: map['ts'] as int,
        bookingId: map['bookingId'] as int?,
        heading: (map['heading'] as num?)?.toDouble(),
        accuracy: (map['accuracy'] as num?)?.toDouble(),
        isMocked: map['isMocked'] as bool? ?? false,
      );
}

/// A queued fix together with its Hive key, so a drain deletes exactly the
/// rows it uploaded (fixes added while the request is in flight survive).
class QueuedLocationEntry {
  const QueuedLocationEntry(this.key, this.location);
  final dynamic key;
  final QueuedLocation location;
}

class LocationQueue {
  static Box<Map<dynamic, dynamic>>? _box;

  static Future<void> init() async {
    if (_box?.isOpen == true) return;
    _box = await Hive.openBox<Map<dynamic, dynamic>>(_boxName);
  }

  static Future<void> enqueue(QueuedLocation loc) async {
    final box = _box;
    if (box == null) return;
    await box.add(loc.toMap());
    final overflow = box.length - kLocationQueueMaxEntries;
    if (overflow > 0) {
      // Drop the oldest fixes first; newest positions matter most to dispatch.
      await box.deleteAll(box.keys.take(overflow).toList());
    }
  }

  /// Oldest-first slice of the queue, at most [max] entries.
  static List<QueuedLocationEntry> peek([int max = kLocationBatchSize]) {
    final box = _box;
    if (box == null) return const [];
    final out = <QueuedLocationEntry>[];
    for (final key in box.keys) {
      if (out.length >= max) break;
      final raw = box.get(key);
      if (raw == null) continue;
      try {
        out.add(QueuedLocationEntry(key, QueuedLocation.fromMap(raw)));
      } catch (_) {
        // Corrupt row (older app version / partial write) — drop it so it
        // never blocks the head of the queue.
        unawaited(box.delete(key));
      }
    }
    return out;
  }

  /// Remove only the given rows (never the whole box).
  static Future<void> removeKeys(Iterable<dynamic> keys) async {
    final list = keys.toList();
    if (list.isEmpty) return;
    await _box?.deleteAll(list);
  }

  static List<QueuedLocation> getAll() =>
      peek(1 << 30).map((e) => e.location).toList();

  static Future<void> clear() async {
    await _box?.clear();
  }

  static int get length => _box?.length ?? 0;
  static bool get isEmpty => (_box?.length ?? 0) == 0;
}
