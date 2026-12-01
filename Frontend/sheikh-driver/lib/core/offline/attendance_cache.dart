import 'package:flutter/foundation.dart';
import 'package:hive_flutter/hive_flutter.dart';

const _attendanceCacheBox = 'attendance_cache';

/// Last-known personal attendance history, so the clock card still works
/// offline. Wiped on sign-out with the other per-user caches.
class AttendanceCache {
  static Box? _box;

  static Future<void> init() async {
    _box = await Hive.openBox(_attendanceCacheBox);
  }

  static Future<void> save(List<Map<String, dynamic>> records) async {
    await _box?.put('items', records.map(sanitizeForDisk).toList());
    await _box?.put('savedAt', DateTime.now().toUtc().toIso8601String());
  }

  static List<Map<String, dynamic>> load() {
    final raw = _box?.get('items');
    if (raw is! List) return [];
    return raw
        .whereType<Map>()
        .map((e) => Map<String, dynamic>.from(e))
        .toList();
  }

  /// Where the driver clocked in is not needed offline: coordinates are
  /// dropped before anything is written to disk.
  @visibleForTesting
  static Map<String, dynamic> sanitizeForDisk(Map<String, dynamic> record) {
    final out = <String, dynamic>{};
    record.forEach((key, value) {
      final k = key.toLowerCase();
      if (k == 'latitude' || k == 'longitude' || k == 'lat' || k == 'lng') {
        return;
      }
      out[key] = value;
    });
    return out;
  }

  static Future<void> clear() async {
    await _box?.clear();
  }
}
