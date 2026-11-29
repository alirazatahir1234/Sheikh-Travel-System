import 'package:flutter_riverpod/flutter_riverpod.dart';

/// True while the app is visible to the user (lifecycle `resumed`).
///
/// Polling timers (dashboard, fleet hub fallback) check this so an app left
/// in the background — kept alive on Android by the GPS foreground service —
/// stops making API calls. Updated by `AppLockLifecycle` in app_lock.dart.
final appForegroundProvider = StateProvider<bool>((_) => true);
