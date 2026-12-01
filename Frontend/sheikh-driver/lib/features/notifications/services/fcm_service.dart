import 'dart:async';
import 'dart:io';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:permission_handler/permission_handler.dart';
import '../domain/notification_models.dart';
import 'notification_deep_link.dart';
import 'push_setup_issue.dart';

@pragma('vm:entry-point')
Future<void> firebaseMessagingBackgroundHandler(RemoteMessage message) async {
  debugPrint('FCM background: ${message.messageId}');
}

typedef NotificationTapCallback = void Function(String? route);

class FcmService {
  FcmService._();
  static final instance = FcmService._();

  String? _token;
  String? get token => _token;

  /// Last Firebase.initializeApp failure (null when init succeeded or not attempted).
  Object? _firebaseInitError;
  Object? get firebaseInitError => _firebaseInitError;

  /// True when [Firebase.initializeApp] succeeded (needs `google-services.json` on Android).
  bool get isFirebaseReady {
    try {
      return Firebase.apps.isNotEmpty;
    } catch (_) {
      // Firebase plugin unavailable (tests / init skipped).
      return false;
    }
  }

  bool _listenersBound = false;
  bool _tapHandlersBound = false;
  bool _backgroundHandlerBound = false;
  StreamSubscription<String>? _tokenRefreshSub;
  StreamSubscription<RemoteMessage>? _onMessageSub;

  final _foregroundController =
      StreamController<ForegroundBannerEvent>.broadcast();
  final _refreshController = StreamController<void>.broadcast();

  Stream<ForegroundBannerEvent> get foregroundBanners =>
      _foregroundController.stream;
  Stream<void> get inboxRefresh => _refreshController.stream;

  /// Record startup [Firebase.initializeApp] outcome from `main()`.
  void recordFirebaseInitSuccess() {
    _firebaseInitError = null;
  }

  void recordFirebaseInitFailure(Object error) {
    _firebaseInitError = error;
    debugPrint('[FCM] Firebase init failure recorded: $error');
  }

  /// User-facing issue when Firebase never came up (missing google-services.json).
  PushSetupIssue? firebaseNotReadyIssue({required bool showSnackBar}) {
    if (isFirebaseReady) return null;
    return PushSetupIssue(
      message:
          'Push needs Firebase config: add android/app/google-services.json '
          'for package com.sheikhgo.fleet, then rebuild the app. '
          'See android/app/GOOGLE_SERVICES.md.',
      reason: PushSetupReason.firebaseNotInitialized,
      showSnackBar: showSnackBar,
    );
  }

  /// OS + FCM authorization currently granted.
  Future<bool> hasPermission() async {
    try {
      if (Platform.isAndroid) {
        final status = await Permission.notification.status;
        if (status.isGranted || status.isLimited) return true;
      }
      final settings =
          await FirebaseMessaging.instance.getNotificationSettings();
      return settings.authorizationStatus == AuthorizationStatus.authorized ||
          settings.authorizationStatus == AuthorizationStatus.provisional;
    } catch (e) {
      debugPrint('[FCM] hasPermission failed: $e');
      if (Platform.isAndroid) {
        try {
          return await Permission.notification.isGranted;
        } catch (_) {
          return false;
        }
      }
      return false;
    }
  }

  /// Requests Android POST_NOTIFICATIONS + APNs/FCM alert permission.
  Future<bool> requestPermission() async {
    try {
      if (Platform.isAndroid) {
        final status = await Permission.notification.request();
        if (status.isPermanentlyDenied) {
          debugPrint('[FCM] Notification permission permanently denied');
          return false;
        }
        if (!status.isGranted && !status.isLimited) {
          // On API < 33 permission_handler may return denied; still try FCM.
          if (status.isDenied) {
            debugPrint(
                '[FCM] Android notification status=$status — trying FCM');
          }
        }
      }

      final settings = await FirebaseMessaging.instance.requestPermission(
        alert: true,
        badge: true,
        sound: true,
      );
      final ok =
          settings.authorizationStatus == AuthorizationStatus.authorized ||
              settings.authorizationStatus == AuthorizationStatus.provisional;
      if (!ok && Platform.isAndroid) {
        // Android 13+: OS grant is enough even if FCM reports denied before init.
        return await Permission.notification.isGranted;
      }
      return ok;
    } catch (e) {
      debugPrint('[FCM] requestPermission failed: $e');
      if (Platform.isAndroid) {
        try {
          return await Permission.notification.isGranted;
        } catch (_) {
          return false;
        }
      }
      return false;
    }
  }

  /// Initialize listeners + obtain token when permission is granted.
  /// Safe to call repeatedly (e.g. Settings toggle ON after a failed first boot).
  Future<void> initialize({
    required Future<void> Function(String token) onTokenRefresh,
  }) async {
    if (!isFirebaseReady) {
      throw StateError(
        'Firebase is not initialized. Add android/app/google-services.json '
        '(package com.sheikhgo.fleet) and rebuild the app.',
      );
    }
    try {
      await _ensureBackgroundHandler();
      await _bindForegroundListeners();

      final allowed = await requestPermission();
      if (!allowed) {
        debugPrint('[FCM] Permission not granted — no token');
        return;
      }

      // iOS only. No system banner while the app is open: every foreground
      // message already shows the in-app banner (onMessage below), so
      // alert: true showed each push twice.
      await FirebaseMessaging.instance
          .setForegroundNotificationPresentationOptions(
        alert: false,
        badge: true,
        sound: true,
      );

      try {
        _token = await FirebaseMessaging.instance.getToken();
      } catch (e) {
        debugPrint('[FCM] getToken failed: $e');
        // Re-throw so callers can classify GMS vs other failures accurately.
        throw StateError('FCM getToken failed: $e');
      }
      if (_token != null) await onTokenRefresh(_token!);

      await _tokenRefreshSub?.cancel();
      _tokenRefreshSub =
          FirebaseMessaging.instance.onTokenRefresh.listen((newToken) async {
        _token = newToken;
        await onTokenRefresh(newToken);
      });
    } catch (e) {
      debugPrint('[FCM] initialize failed: $e');
      rethrow;
    }
  }

  /// Re-request permission and refresh the FCM token (Settings enable path).
  Future<String?> enable({
    required Future<void> Function(String token) onTokenRefresh,
  }) async {
    await initialize(onTokenRefresh: onTokenRefresh);
    return _token;
  }

  /// Stop receiving push on this device (Settings disable path).
  Future<void> disable() async {
    try {
      if (isFirebaseReady) {
        await FirebaseMessaging.instance.deleteToken();
      }
    } catch (e) {
      debugPrint('[FCM] deleteToken failed: $e');
    }
    _token = null;
  }

  /// Sign-out: stop token-refresh re-registration and foreground banners for
  /// the old account, and invalidate this device's FCM token at Google so a
  /// later login registers a fresh one. Safe when Firebase never came up.
  Future<void> signOut() async {
    try {
      await _tokenRefreshSub?.cancel();
    } catch (_) {}
    _tokenRefreshSub = null;
    try {
      await _onMessageSub?.cancel();
    } catch (_) {}
    _onMessageSub = null;
    _listenersBound = false; // the next initialize() binds them again
    await disable();
  }

  /// This device's FCM token, for the sign-out unregister call. After a
  /// cold-start session restore [initialize] never ran, so ask Firebase.
  Future<String?> currentToken() async {
    final known = _token;
    if (known != null && known.isNotEmpty) return known;
    if (!isFirebaseReady) return null;
    try {
      return await FirebaseMessaging.instance
          .getToken()
          .timeout(const Duration(seconds: 3));
    } catch (e) {
      debugPrint('[FCM] currentToken failed: $e');
      return null;
    }
  }

  @visibleForTesting
  set debugToken(String? value) => _token = value;

  Future<void> _ensureBackgroundHandler() async {
    if (_backgroundHandlerBound) return;
    try {
      FirebaseMessaging.onBackgroundMessage(firebaseMessagingBackgroundHandler);
      _backgroundHandlerBound = true;
    } catch (e) {
      debugPrint('[FCM] background handler bind failed: $e');
    }
  }

  Future<void> _bindForegroundListeners() async {
    if (_listenersBound) return;
    try {
      _onMessageSub = FirebaseMessaging.onMessage.listen((message) {
        final title = message.notification?.title ??
            message.data['title']?.toString() ??
            'SheikhGo Tracking';
        final body = message.notification?.body ??
            message.data['body']?.toString() ??
            message.data['message']?.toString() ??
            '';
        final route = NotificationDeepLink.fromData(
          Map<String, dynamic>.from(message.data),
        );
        final notifId =
            int.tryParse(message.data['notificationId']?.toString() ?? '');
        _foregroundController.add(
          ForegroundBannerEvent(
            title: title,
            body: body,
            route: route,
            notificationId: notifId,
          ),
        );
        _refreshController.add(null);
      });
      _listenersBound = true;
    } catch (e) {
      debugPrint('[FCM] foreground listeners bind failed: $e');
    }
  }

  static void handleMessageTaps({required NotificationTapCallback onTap}) {
    if (instance._tapHandlersBound) return;
    instance._tapHandlersBound = true;

    try {
      FirebaseMessaging.onMessageOpenedApp.listen((message) {
        onTap(NotificationDeepLink.fromData(
            Map<String, dynamic>.from(message.data)));
      });

      unawaited(FirebaseMessaging.instance.getInitialMessage().then((message) {
        if (message != null) {
          onTap(NotificationDeepLink.fromData(
              Map<String, dynamic>.from(message.data)));
        }
      }));
    } catch (e) {
      // Firebase may be unavailable in tests or when init was skipped.
      debugPrint('[FCM] Tap handlers skipped: $e');
      instance._tapHandlersBound = false;
    }
  }
}
