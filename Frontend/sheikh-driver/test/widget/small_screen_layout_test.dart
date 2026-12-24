import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/core/providers/theme_provider.dart';
import 'package:sheikh_go_driver/features/ai/presentation/ai_assistant_home_screen.dart';
import 'package:sheikh_go_driver/features/ai/presentation/widgets/ai_assistant_fab.dart';
import 'package:sheikh_go_driver/features/alerts/domain/gps_alert_models.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/alerts_notifier.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/widgets/incident_detail_sheet.dart';
import 'package:sheikh_go_driver/features/attendance/presentation/attendance_notifier.dart';
import 'package:sheikh_go_driver/features/attendance/domain/attendance_model.dart';
import 'package:sheikh_go_driver/features/attendance/presentation/attendance_screen.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/earnings/domain/earnings_models.dart';
import 'package:sheikh_go_driver/features/earnings/presentation/earnings_screen.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_display.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_vehicle_filters.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/fleet_hub_status_row.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/fleet_vehicle_tile.dart';
import 'package:sheikh_go_driver/features/more/presentation/more_screen.dart';
import 'package:sheikh_go_driver/features/notifications/presentation/notifications_notifier.dart';
import 'package:sheikh_go_driver/features/settlements/presentation/settlements_screen.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';
import 'package:sheikh_go_driver/shared/widgets/sg_fit_text.dart';

/// Screens on a Vivo Y17-class phone: 360×772 dp, at the normal system font
/// and at the largest the app follows.
///
/// Uses the app's own font: the default test font is far wider than the real
/// one and would report breaks no phone shows.

const _phone = Size(360, 772);

class _MemoryBox implements Box<dynamic> {
  final store = <dynamic, dynamic>{};
  @override
  dynamic get(dynamic key, {dynamic defaultValue}) =>
      store.containsKey(key) ? store[key] : defaultValue;
  @override
  Future<void> put(dynamic key, dynamic value) async => store[key] = value;
  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

class _NoAttendance extends AttendanceNotifier {
  @override
  Future<List<AttendanceRecord>> build() async => const [];
}

FleetSession _session(String role, List<String> permissions, {int? driverId}) =>
    FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: 1,
      tenantId: 1,
      displayName: 'Test',
      roles: [role],
      permissions: permissions,
      authMode: driverId == null ? AuthMode.staff : AuthMode.driver,
      driverId: driverId,
    );

const _staffPermissions = [
  'Platform.Dashboard.View',
  'Booking.View',
  'Trip.View',
  'Vehicle.View',
  'Driver.View',
  'GPS.View',
  'Fuel.View',
  'Maintenance.View',
  'Report.View',
  'Invoice.View',
  'Payment.View',
  'Settlement.View',
  'Notification.View',
];

/// Words that wrapped in the middle ("Notification/s"), anywhere on screen.
List<String> _brokenWords(WidgetTester tester) {
  final broken = <String>[];
  for (final p in tester.renderObjectList<RenderParagraph>(
    find.byType(RichText, skipOffstage: false),
  )) {
    final text = p.text.toPlainText();
    // Emails, plates with slashes and the like may wrap anywhere; plain words
    // may not.
    for (final m in RegExp(r'[A-Za-z]{2,}').allMatches(text)) {
      final lines = p
          .getBoxesForSelection(
            TextSelection(baseOffset: m.start, extentOffset: m.end),
          )
          .map((b) => b.top.round())
          .toSet();
      if (lines.length > 1) broken.add(m.group(0)!);
    }
  }
  return broken;
}

/// Labels cut with "…", among [texts].
List<String> _cut(WidgetTester tester, List<String> texts) => [
      for (final t in texts)
        for (final e in find.text(t).evaluate())
          if ((e.findRenderObject()! as RenderParagraph).didExceedMaxLines) t,
    ];

void main() {
  setUpAll(() async {
    final loader = FontLoader('PlusJakartaSans')
      ..addFont(rootBundle.load('assets/fonts/PlusJakartaSans-Variable.ttf'));
    await loader.load();
  });

  Future<void> pump(
    WidgetTester tester,
    Widget screen, {
    required double textScale,
    Locale locale = const Locale('en'),
    List<Override> overrides = const [],
  }) async {
    tester.view.physicalSize = _phone;
    tester.view.devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = textScale;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          prefsBoxProvider.overrideWithValue(_MemoryBox()),
          ...overrides,
        ],
        child: MaterialApp.router(
          theme: AppTheme.light,
          locale: locale,
          supportedLocales: AppLocalizations.supportedLocales,
          localizationsDelegates: AppLocalizations.localizationsDelegates,
          builder: (_, child) => SgTextScaleLimit(child: child!),
          routerConfig: GoRouter(
            routes: [GoRoute(path: '/', builder: (_, __) => screen)],
          ),
        ),
      ),
    );
    // Not pumpAndSettle: live dots and loaders animate forever.
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 300));
  }

  final now = DateTime.now();
  FleetVehicleLocation vehicle({bool stale = false}) => FleetVehicleLocation(
        vehicleId: 7,
        vehicleName: 'Toyota Hiace',
        registrationNumber: 'TST-100',
        companyName: 'Test Travel',
        status: FleetTrackStatus.moving,
        latitude: 32.2,
        longitude: 74.6,
        lastUpdated: now.subtract(Duration(seconds: stale ? 400 : 20)),
        speed: 42,
        ignition: true,
        driverName: 'Test Driver Name',
        driverPhone: '03000000000',
        hasGps: true,
      );

  final screens = <String, (Widget, List<Override>, List<String>)>{
    'vehicle card': (
      Scaffold(
        body: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            FleetVehicleTile(vehicle: vehicle()),
            FleetVehicleTile(vehicle: vehicle(stale: true)),
          ],
        ),
      ),
      [fleetClockProvider.overrideWith((ref) => Stream.value(now))],
      [
        'Toyota Hiace',
        'Test Travel · TST-100',
        'Driver: Test Driver Name',
        'Track live',
      ],
    ),
    'vehicle counters': (
      Scaffold(
        body: FleetHubStatusRow(
          kpis: const GpsFleetStatusKpis(
            totalVehicles: 120,
            online: 100,
            offline: 20,
            moving: 60,
            idle: 40,
            parked: 0,
            neverSeen: 0,
            sos: 0,
            alertsToday: 0,
          ),
          selected: FleetStatusFilterOption.all,
          onSelect: (_) {},
        ),
      ),
      const [],
      ['Online', 'Moving', 'Idle', 'Offline'],
    ),
    'More menu, staff': (
      const MoreScreen(),
      [
        fleetSessionProvider.overrideWithValue(
          _session(FleetRole.tenantAdmin, _staffPermissions),
        ),
      ],
      ['Notifications', 'Settlements'],
    ),
    'More menu, driver': (
      const MoreScreen(),
      [
        fleetSessionProvider.overrideWithValue(
            _session(FleetRole.driver, const [], driverId: 4)),
      ],
      ['My performance', 'Notifications'],
    ),
    'attendance': (
      const AttendanceScreen(),
      [
        fleetSessionProvider.overrideWithValue(
            _session(FleetRole.driver, const [], driverId: 4)),
        attendanceHistoryProvider.overrideWith(_NoAttendance.new),
      ],
      ['Not checked in'],
    ),
    'driver earnings': (
      const EarningsScreen(),
      [
        fleetSessionProvider.overrideWithValue(
            _session(FleetRole.driver, const [], driverId: 4)),
        settlementsProvider.overrideWith((ref) async => const []),
        earningsProvider.overrideWith(
          (ref) async => EarningsSummary(
            tripAllowances: 125000,
            completedTripCount: 14,
            fromDate: DateTime(2026, 12),
            toDate: DateTime(2026, 12, 24),
            today: 12500,
            thisWeek: 86400,
            thisMonth: 1245600,
            pending: 125000,
            paid: 1120600,
            fuelCost: 90000,
            distanceKm: 1800,
            hoursWorked: 120,
            daily: const [],
          ),
        ),
      ],
      ['Today', 'This week', 'This month', '1,245,600', 'PKR 1,120,600'],
    ),
    'alert detail': (
      const Scaffold(body: IncidentDetailSheet(alertId: 5)),
      [
        alertDetailProvider.overrideWith(
          (ref, id) async => GpsAlertEvent(
            id: 5,
            vehicleId: 7,
            vehicleName: 'Test Hiace',
            eventType: 'Overspeed',
            latitude: 31.5204,
            longitude: 74.3587,
            speed: 96,
            message: 'Speed 96 km/h over limit 80 km/h',
            timestamp: DateTime(2026, 12, 24, 11, 35),
            isAcknowledged: false,
            severity: 'High',
            status: 'Open',
          ),
        ),
      ],
      ['31.5204, 74.3587', '96 km/h'],
    ),
    'AI home': (
      const AiAssistantHomeScreen(),
      [unreadNotificationsCountProvider.overrideWith((ref) async => 3)],
      const [],
    ),
  };

  for (final MapEntry(key: name, value: (screen, overrides, labels))
      in screens.entries) {
    for (final scale in const [1.0, 1.3]) {
      testWidgets('$name fits a 360 dp phone at font ×$scale', (tester) async {
        await pump(tester, screen, textScale: scale, overrides: overrides);
        expect(tester.takeException(), isNull);
        for (final l in labels) {
          expect(find.text(l), findsWidgets, reason: 'shows "$l"');
        }
        expect(_brokenWords(tester), isEmpty);
        expect(_cut(tester, labels), isEmpty);
      });
    }

    testWidgets('$name does not overflow in Urdu at font ×1.3', (tester) async {
      await pump(
        tester,
        screen,
        textScale: 1.3,
        locale: const Locale('ur'),
        overrides: overrides,
      );
      expect(tester.takeException(), isNull);
    });
  }

  group('font size limit', () {
    for (final (phone, app) in const [(1.0, 1.0), (1.2, 1.2), (2.0, 1.3)]) {
      testWidgets('phone at ×$phone → app at ×$app', (tester) async {
        late double seen;
        await pump(
          tester,
          Builder(builder: (context) {
            seen = MediaQuery.textScalerOf(context).scale(10) / 10;
            return const SizedBox();
          }),
          textScale: phone,
        );
        expect(seen, closeTo(app, 0.001));
      });
    }
  });

  group('SgFitText', () {
    Future<Size> fit(WidgetTester tester, double width, Text text) async {
      await pump(
        tester,
        Material(
          child: Center(
            child: SizedBox(
              width: width,
              child: Center(heightFactor: 1, child: SgFitText(child: text)),
            ),
          ),
        ),
        textScale: 1,
      );
      return tester.getSize(find.byType(SgFitText));
    }

    testWidgets('leaves text alone when it fits', (tester) async {
      await fit(tester, 200, const Text('Notifications'));
      final natural = tester.getSize(find.text('Notifications'));
      expect(tester.getSize(find.byType(SgFitText)), natural);
    });

    testWidgets('shrinks a long word instead of splitting it', (tester) async {
      await fit(tester, 200, const Text('Notifications'));
      final natural = tester.getSize(find.text('Notifications')).width;
      final s = await fit(tester, natural * 0.85, const Text('Notifications'));
      expect(s.width, lessThanOrEqualTo(natural * 0.85 + 0.01));
      expect(_brokenWords(tester), isEmpty);
    });

    testWidgets('still wraps between words', (tester) async {
      await fit(tester, 400, const Text('My performance', maxLines: 2));
      final one = tester.getSize(find.byType(SgFitText));
      final two = await fit(
        tester,
        one.width * 0.8,
        const Text('My performance', maxLines: 2),
      );
      expect(two.height, greaterThan(one.height * 1.5));
      expect(_brokenWords(tester), isEmpty);
    });

    testWidgets('stops at the minimum and works in IntrinsicHeight',
        (tester) async {
      await pump(
        tester,
        const Material(
          child: Center(
            child: SizedBox(
              width: 40,
              child: IntrinsicHeight(
                child: SgFitText(
                  child: Text(
                    'Notifications',
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
              ),
            ),
          ),
        ),
        textScale: 1,
      );
      expect(tester.takeException(), isNull);
      expect(_cut(tester, ['Notifications']), ['Notifications']);
      expect(
        tester.getSize(find.byType(SgFitText)).width,
        lessThanOrEqualTo(40),
      );
    });
  });

  group('AI bubble', () {
    Future<void> pumpBubble(WidgetTester tester, {VoidCallback? onNew}) => pump(
          tester,
          Scaffold(
            body: Stack(
              children: [
                Positioned.fill(
                  child: Scaffold(
                    floatingActionButton: FloatingActionButton.extended(
                      onPressed: onNew ?? () {},
                      icon: const Icon(Icons.add),
                      label: const Text('New zone'),
                    ),
                  ),
                ),
                const Positioned.fill(child: DraggableAiAssistantBubble()),
              ],
            ),
          ),
          textScale: 1.3,
        );

    testWidgets('rests clear of the page\'s own floating button',
        (tester) async {
      var taps = 0;
      await pumpBubble(tester, onNew: () => taps++);
      final bubble = tester.getRect(find.byType(AiAssistantFab));
      final button = tester.getRect(find.byType(FloatingActionButton));
      expect(bubble.overlaps(button), isFalse);
      await tester.tap(find.byType(FloatingActionButton));
      expect(taps, 1);
    });

    testWidgets('is smaller on a narrow phone', (tester) async {
      await pumpBubble(tester);
      expect(tester.getSize(find.byType(AiAssistantFab)).width, 48);
    });
  });
}
