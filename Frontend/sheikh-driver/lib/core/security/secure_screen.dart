import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';

/// Blocks screenshots, screen recording and the recents thumbnail
/// (Android FLAG_SECURE) while this widget is on screen. Used for payment
/// and driver-document screens. iOS has no equivalent; there the app-switcher
/// cover in AppLockLifecycle hides the snapshot.
class SecureScreen extends StatefulWidget {
  const SecureScreen({super.key, required this.child});

  final Widget child;

  static const channel = MethodChannel('sheikhgo/secure_screen');

  /// Secure screens currently mounted (nested or stacked routes).
  static int _active = 0;

  @visibleForTesting
  static int get activeCount => _active;

  static Future<void> _apply(bool secure) async {
    if (defaultTargetPlatform != TargetPlatform.android) return;
    try {
      await channel.invokeMethod<void>('setSecure', secure);
    } catch (e) {
      debugPrint('[SecureScreen] setSecure($secure) failed: $e');
    }
  }

  @override
  State<SecureScreen> createState() => _SecureScreenState();
}

class _SecureScreenState extends State<SecureScreen> {
  @override
  void initState() {
    super.initState();
    if (SecureScreen._active++ == 0) unawaited(SecureScreen._apply(true));
  }

  @override
  void dispose() {
    if (--SecureScreen._active == 0) unawaited(SecureScreen._apply(false));
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => widget.child;
}
