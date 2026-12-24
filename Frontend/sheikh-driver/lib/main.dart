import 'dart:async';
import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_crashlytics/firebase_crashlytics.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:hive_flutter/hive_flutter.dart';
import 'core/config/app_config.dart';
import 'core/constants/app_theme.dart';
import 'core/providers/locale_provider.dart';
import 'core/providers/theme_provider.dart';
import 'core/router/app_router.dart';
import 'core/startup/store_recovery.dart';
import 'core/security/app_lock.dart';
import 'features/auth/data/auth_repository.dart';
import 'features/gps/services/location_queue.dart';
import 'features/gps/services/gps_background_service.dart';
import 'features/gps/services/gps_session_store.dart';
import 'features/gps/services/background_gps_tracker.dart';
import 'features/dashboard/presentation/dashboard_notifier.dart';
import 'features/auth/domain/auth_models.dart';
import 'features/notifications/presentation/foreground_banner.dart';
import 'features/notifications/presentation/notifications_notifier.dart';
import 'features/notifications/services/fcm_service.dart';
import 'features/notifications/services/notification_deep_link.dart';
import 'features/notifications/services/push_registration_service.dart';
import 'core/offline/offline_outbox.dart';
import 'core/offline/attendance_cache.dart';
import 'core/offline/trips_cache.dart';
import 'core/api/dio_client.dart';
import 'core/security/security_block_screen.dart';
import 'core/analytics/analytics_service.dart';
import 'shared/widgets/sg_brand_loader.dart';
import 'core/l10n/l10n.dart';
import 'shared/widgets/sg_fit_text.dart';

/// Store open failures seen during startup, reported once Crashlytics is up.
final List<(Object, StackTrace)> _startupStoreErrors = [];

Future<void> _openStore(String boxName, Future<void> Function() open) =>
    openStoreWithRecovery(
      boxName,
      open,
      onError: (e, st) => _startupStoreErrors.add((e, st)),
    );

/// Opens the Hive boxes the first frame needs. Runs alongside Firebase init.
/// Box names match the private constants in each store.
Future<Box<dynamic>> _openLocalStores() async {
  await Hive.initFlutter();
  await _openStore('prefs', () => Hive.openBox<dynamic>('prefs'));
  await Future.wait([
    _openStore('gps_queue', LocationQueue.init),
    _openStore('offline_outbox', OfflineOutbox.init),
    _openStore('trips_cache', TripsCache.init),
    _openStore('attendance_cache', AttendanceCache.init),
    _openStore('gps_session', GpsSessionStore.init),
  ]);
  // Opened above (or recreated); an in-memory box is the last resort.
  if (Hive.isBoxOpen('prefs')) return Hive.box('prefs');
  return Hive.openBox('prefs', bytes: Uint8List(0));
}

/// Firebase core must be ready before Crashlytics handlers are installed;
/// collection flags and analytics are not needed for the first frame, so
/// they no longer hold the native splash (worst case was ~7 s before).
/// A slow init no longer turns crash reporting off for the whole run: the
/// handlers are installed whenever the init does complete.
Future<void> _initFirebase() async {
  final init = Firebase.initializeApp();
  try {
    await init.timeout(const Duration(seconds: 3));
  } on TimeoutException catch (e) {
    debugPrint('[Firebase] Init slow, finishing in the background: $e');
    FcmService.instance.recordFirebaseInitFailure(e);
    unawaited(init.then((_) => _onFirebaseReady()).catchError((Object e) {
      debugPrint('[Firebase] Init skipped: $e');
      FcmService.instance.recordFirebaseInitFailure(e);
    }));
    return;
  } catch (e) {
    debugPrint('[Firebase] Init skipped: $e');
    FcmService.instance.recordFirebaseInitFailure(e);
    return;
  }
  _onFirebaseReady();
}

void _onFirebaseReady() {
  FcmService.instance.recordFirebaseInitSuccess();
  final crashlytics = FirebaseCrashlytics.instance;
  // Framework errors (layout, build) are non-fatal; uncaught async errors
  // stay fatal.
  FlutterError.onError = crashlytics.recordFlutterError;
  PlatformDispatcher.instance.onError = (error, stack) {
    unawaited(crashlytics.recordError(error, stack, fatal: true));
    return true;
  };
  for (final (error, stack) in _startupStoreErrors) {
    unawaited(crashlytics.recordError(
      error,
      stack,
      reason: 'Local store could not be opened at startup',
    ));
  }
  _startupStoreErrors.clear();
  unawaited(() async {
    try {
      await crashlytics
          .setCrashlyticsCollectionEnabled(!kDebugMode)
          .timeout(const Duration(seconds: 5));
      await AnalyticsService.instance
          .init()
          .timeout(const Duration(seconds: 5));
    } catch (e) {
      debugPrint('[Firebase] Deferred init skipped: $e');
    }
  }());
}

void main() async {
  WidgetsFlutterBinding.ensureInitialized();
  // Phone layouts are portrait-only (landscape was enabled but never designed).
  unawaited(SystemChrome.setPreferredOrientations(
    const [DeviceOrientation.portraitUp],
  ));

  final storesReady = _openLocalStores();
  // Load runtime config before Firebase so the API URL is set before any
  // request is made. A ConfigurationException here is a misconfigured build.
  await SheikhGoConfig.load();
  await _initFirebase();
  final prefsBox = await storesReady;
  unawaited(
    GpsBackgroundService.initialize().then(
      (_) => GpsBackgroundService.registerDrainTask(),
    ),
  );
  final isDark = prefsBox.get('darkMode', defaultValue: false) as bool;
  final localeCode =
      prefsBox.get(localePrefsKey, defaultValue: 'en') as String? ?? 'en';
  final biometricLock =
      prefsBox.get(biometricLockPrefsKey, defaultValue: false) as bool? ??
          false;
  final pushNotifications = prefsBox.get(
        pushNotificationsPrefsKey,
        defaultValue: true,
      ) as bool? ??
      true;
  runApp(ProviderScope(
    overrides: [
      darkModeProvider.overrideWith((ref) => isDark),
      localeCodeProvider.overrideWith(
        (ref) => normalizeLocaleCode(localeCode),
      ),
      biometricLockEnabledProvider.overrideWith((ref) => biometricLock),
      // With biometric lock on, start locked: no fleet data may show before
      // the session restore finishes (the restored session is then locked).
      appUnlockedProvider.overrideWith((ref) => !biometricLock),
      pushNotificationsEnabledProvider.overrideWith((ref) => pushNotifications),
    ],
    child: const SheikhGoFleetApp(),
  ));
}

class SheikhGoFleetApp extends ConsumerStatefulWidget {
  const SheikhGoFleetApp({super.key});

  @override
  ConsumerState<SheikhGoFleetApp> createState() => _SheikhGoFleetAppState();
}

class _SheikhGoFleetAppState extends ConsumerState<SheikhGoFleetApp> {
  StreamSubscription<dynamic>? _bannerSub;
  StreamSubscription<dynamic>? _refreshSub;
  bool _coldLockApplied = false;

  @override
  void initState() {
    super.initState();
    _bannerSub = FcmService.instance.foregroundBanners.listen((event) {
      ref.read(foregroundBannerProvider.notifier).show(event);
    });
    _refreshSub = FcmService.instance.inboxRefresh.listen((_) {
      ref.invalidate(notificationsListProvider);
      ref.invalidate(unreadNotificationsCountProvider);
      ref.invalidate(dashboardProvider);
    });
    // Start the SignalR notifications hub for the current session so new
    // rows show up in the inbox without waiting for FCM to round-trip
    // through Google. The provider itself watches sessionScopeKey and
    // disconnects on sign-out.
    ref.read(notificationsRealtimeProvider);

    WidgetsBinding.instance.addPostFrameCallback((_) {
      PushRegistrationService.instance
          .bindContainer(ProviderScope.containerOf(context));

      final router = ref.read(routerProvider);
      FcmService.handleMessageTaps(onTap: (route) {
        if (route == null || route.isEmpty) {
          router.go('/notifications');
          return;
        }
        final session = ref.read(authRepositoryProvider).session;
        final forDriver = session != null &&
            (session.isDriverOnly || session.authMode == AuthMode.driver);
        final safe = NotificationDeepLink.adaptForSession(
              route,
              forDriver: forDriver,
            ) ??
            '/notifications';
        unawaited(router.push(safe));
      });

      final dio = ref.read(dioProvider);
      BackgroundGpsTracker.instance.bindDio(dio);
      unawaited(BackgroundGpsTracker.instance.resumeIfNeeded(dio: dio));
      _applyColdStartLock();
    });
  }

  void _applyColdStartLock() {
    if (_coldLockApplied) return;
    _coldLockApplied = true;
    final auth = ref.read(authRepositoryProvider);
    if (auth.isLoading) {
      // Session still restoring — try once more shortly.
      Future<void>.delayed(const Duration(milliseconds: 400), () {
        if (!mounted) return;
        _coldLockApplied = false;
        _applyColdStartLock();
      });
      return;
    }
    ref.read(appUnlockedProvider.notifier).state = coldStartUnlocked(
      biometricLock: ref.read(biometricLockEnabledProvider),
      hasSession: auth.session != null,
    );
  }

  @override
  void dispose() {
    unawaited(_bannerSub?.cancel());
    unawaited(_refreshSub?.cancel());
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final integrity = ref.watch(deviceIntegrityProvider);
    final router = ref.watch(routerProvider);
    final isDark = ref.watch(darkModeProvider);
    final locale = ref.watch(appLocaleProvider);
    L10n.setLocale(locale);

    return integrity.when(
      loading: () => MaterialApp(
        locale: locale,
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: const [
          AppLocalizations.delegate,
          GlobalMaterialLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
          GlobalCupertinoLocalizations.delegate,
        ],
        theme: AppTheme.light,
        darkTheme: AppTheme.dark,
        themeMode: isDark ? ThemeMode.dark : ThemeMode.light,
        // Same navy as the native launch screen so cold start does not
        // flash a light page between the two splashes.
        home: const Scaffold(
          backgroundColor: AppColors.splashNavyTop,
          body: Center(child: SgBrandLoader()),
        ),
        debugShowCheckedModeBanner: false,
      ),
      error: (_, __) => _buildRouterApp(router, isDark, locale),
      data: (report) {
        if (report.hasBlockingIssue) {
          return MaterialApp(
            locale: locale,
            supportedLocales: AppLocalizations.supportedLocales,
            localizationsDelegates: const [
              AppLocalizations.delegate,
              GlobalMaterialLocalizations.delegate,
              GlobalWidgetsLocalizations.delegate,
              GlobalCupertinoLocalizations.delegate,
            ],
            theme: AppTheme.light,
            darkTheme: AppTheme.dark,
            themeMode: isDark ? ThemeMode.dark : ThemeMode.light,
            home: SecurityBlockScreen(report: report),
            debugShowCheckedModeBanner: false,
          );
        }
        return _buildRouterApp(router, isDark, locale);
      },
    );
  }

  Widget _buildRouterApp(GoRouter router, bool isDark, Locale locale) {
    final session = ref.watch(fleetSessionProvider);
    final bio = ref.watch(biometricLockEnabledProvider);
    final unlocked = ref.watch(appUnlockedProvider);
    final locked = session != null && bio && !unlocked;

    return AppLockLifecycle(
      child: MaterialApp.router(
        title: L10n.current.appTitle,
        locale: locale,
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: const [
          AppLocalizations.delegate,
          GlobalMaterialLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
          GlobalCupertinoLocalizations.delegate,
        ],
        theme: AppTheme.light,
        darkTheme: AppTheme.dark,
        themeMode: isDark ? ThemeMode.dark : ThemeMode.light,
        routerConfig: router,
        debugShowCheckedModeBanner: false,
        builder: (context, child) => SgTextScaleLimit(
          child: Stack(
            children: [
              child ?? const SizedBox.shrink(),
              const ForegroundNotificationBanner(),
              const _PushRegistrationHintHost(),
              if (locked) const AppLockScreen(),
            ],
          ),
        ),
      ),
    );
  }
}

/// Shows a one-time SnackBar when FCM/token registration fails after login.
class _PushRegistrationHintHost extends ConsumerStatefulWidget {
  const _PushRegistrationHintHost();

  @override
  ConsumerState<_PushRegistrationHintHost> createState() =>
      _PushRegistrationHintHostState();
}

class _PushRegistrationHintHostState
    extends ConsumerState<_PushRegistrationHintHost> {
  String? _shownFor;

  @override
  Widget build(BuildContext context) {
    ref.listen(pushRegistrationIssueProvider, (prev, next) {
      if (next == null ||
          !next.showSnackBar ||
          next.message == _shownFor ||
          !mounted) {
        return;
      }
      _shownFor = next.message;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (!mounted) return;
        final messenger = ScaffoldMessenger.maybeOf(context);
        messenger?.showSnackBar(
          SnackBar(
            content: Text(next.message),
            duration: const Duration(seconds: 5),
            action: SnackBarAction(
              label: L10n.current.settings,
              onPressed: () {
                unawaited(ref.read(routerProvider).push('/settings'));
              },
            ),
          ),
        );
      });
    });
    return const SizedBox.shrink();
  }
}
