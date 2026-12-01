import 'package:flutter/foundation.dart';
import 'package:hive_flutter/hive_flutter.dart';

/// Opens one Hive store at startup. A box that cannot be opened (for example
/// a corrupt file) is retried once, then deleted and recreated, so the app
/// never hangs on the native splash. Every failure goes to [onError] so it
/// can be reported once Crashlytics is ready.
Future<void> openStoreWithRecovery(
  String boxName,
  Future<void> Function() open, {
  required void Function(Object error, StackTrace stack) onError,
  Future<void> Function(String boxName)? deleteBox,
}) async {
  try {
    await open();
    return;
  } catch (e, st) {
    debugPrint('[Startup] Opening "$boxName" failed, retrying: $e');
    onError(e, st);
  }
  try {
    await open();
    return;
  } catch (e) {
    debugPrint('[Startup] "$boxName" still failing, recreating it: $e');
  }
  try {
    await (deleteBox ?? Hive.deleteBoxFromDisk)(boxName);
    await open();
  } catch (e, st) {
    debugPrint('[Startup] Recreating "$boxName" failed: $e');
    onError(e, st);
  }
}
