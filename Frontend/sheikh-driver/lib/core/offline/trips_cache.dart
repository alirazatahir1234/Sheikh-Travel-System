import 'package:flutter/foundation.dart';
import 'package:hive_flutter/hive_flutter.dart';

const _tripsCacheBox = 'trips_cache';

/// Last-known trip list for offline viewing.
class TripsCache {
  static Box<dynamic>? _box;

  static Future<void> init() async {
    _box = await Hive.openBox(_tripsCacheBox);
    // Re-write caches saved by older builds with exact coordinates.
    final existing = load();
    if (existing.isNotEmpty) {
      await _box?.put('items', existing.map(sanitizeForDisk).toList());
    }
  }

  static Future<void> save(List<Map<String, dynamic>> trips) async {
    await _box?.put('items', trips.map(sanitizeForDisk).toList());
    await _box?.put('savedAt', DateTime.now().toUtc().toIso8601String());
  }

  static List<Map<String, dynamic>> load() {
    final raw = _box?.get('items');
    if (raw is! List) return [];
    return raw
        .whereType<Map<dynamic, dynamic>>()
        .map((e) => Map<String, dynamic>.from(e))
        .toList();
  }

  /// CLAUDE.md: never cache CNIC or exact customer coordinates to disk.
  /// Coordinates are rounded to 3 decimals (~110 m) — enough to show the
  /// area offline, not a doorstep — and any CNIC-like field is dropped.
  @visibleForTesting
  static Map<String, dynamic> sanitizeForDisk(Map<String, dynamic> trip) {
    final out = <String, dynamic>{};
    trip.forEach((key, value) {
      final k = key.toLowerCase();
      if (k.contains('cnic') || k.contains('nationalid')) return;
      // Maps / directions URLs embed the exact lat,lng, which would defeat the
      // coordinate rounding below — drop them rather than cache a doorstep.
      if (k.contains('mapsurl') || k.contains('directionsurl')) return;
      if ((k.endsWith('latitude') ||
              k.endsWith('longitude') ||
              k.endsWith('lat') ||
              k.endsWith('lng')) &&
          value is num) {
        out[key] = double.parse(value.toDouble().toStringAsFixed(3));
        return;
      }
      if (value is Map) {
        out[key] = sanitizeForDisk(
          value.map((k2, v2) => MapEntry(k2.toString(), v2)),
        );
        return;
      }
      out[key] = value;
    });
    return out;
  }

  static Future<void> clear() async {
    await _box?.clear();
  }

  static DateTime? get savedAt {
    final s = _box?.get('savedAt')?.toString();
    return s == null ? null : DateTime.tryParse(s);
  }
}
