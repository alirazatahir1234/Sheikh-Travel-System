import 'dart:io';
import 'package:flutter/foundation.dart';
import 'package:path_provider/path_provider.dart';

/// Cross-isolate liveness signal for GPS tracking.
///
/// The foreground tracker ([BackgroundGpsTracker]) and the Workmanager
/// background isolate ([_backgroundGpsMaintenance]) must never open the same
/// `gps_queue` Hive box at the same time — Hive does not support that and the
/// queue ends up with duplicated, overwritten or lost points.
///
/// A plain file is safe across isolates where a second Hive box is not, so the
/// foreground tracker stamps this file with the current epoch-millis on every
/// fix and heartbeat. The background isolate reads the stamp first: while it is
/// fresh the foreground app owns the queue and the background task stays out of
/// it; only once it goes stale (app swiped away / killed) does the background
/// isolate take over.
class TrackerLiveness {
  TrackerLiveness._();

  static const _fileName = 'gps_fg.lock';

  /// A beat newer than this means the foreground tracker is alive and owns the
  /// queue. Covers the 60-s foreground heartbeat with margin.
  static const Duration freshWindow = Duration(seconds: 90);

  static File? _cached;

  /// Test hook: when set, the lock file lives here instead of the app documents
  /// directory, so the touch/read/clear cycle can be exercised without the
  /// path_provider platform channel.
  @visibleForTesting
  static Directory? overrideDir;

  static Future<File> _file() async {
    if (overrideDir != null) {
      return File('${overrideDir!.path}/$_fileName');
    }
    final cached = _cached;
    if (cached != null) return cached;
    final dir = await getApplicationDocumentsDirectory();
    return _cached = File('${dir.path}/$_fileName');
  }

  /// Record that the foreground tracker is alive right now.
  static Future<void> touch() async {
    try {
      final f = await _file();
      await f.writeAsString(
        DateTime.now().toUtc().millisecondsSinceEpoch.toString(),
        flush: true,
      );
    } catch (_) {
      // Best effort: a missing beat only makes the background isolate more
      // eager to help, never corrupts anything.
    }
  }

  /// Epoch-millis of the last foreground beat, or null if never/unreadable.
  static Future<int?> lastBeatMs() async {
    try {
      final f = await _file();
      if (!await f.exists()) return null;
      return int.tryParse((await f.readAsString()).trim());
    } catch (_) {
      return null;
    }
  }

  /// True when a foreground beat is newer than [freshWindow].
  static Future<bool> foregroundAlive() async {
    final beat = await lastBeatMs();
    if (beat == null) return false;
    final age = DateTime.now().toUtc().millisecondsSinceEpoch - beat;
    return age >= 0 && age < freshWindow.inMilliseconds;
  }

  /// Clear the beat so the background isolate immediately regains ownership.
  static Future<void> clear() async {
    try {
      final f = await _file();
      if (await f.exists()) await f.delete();
    } catch (_) {}
  }
}
