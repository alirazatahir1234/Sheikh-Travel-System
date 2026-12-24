import 'dart:math' as math;
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/features/alerts/domain/alert_display.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/widgets/alert_severity_filters.dart';
import 'package:sheikh_go_driver/features/attendance/domain/attendance_model.dart';
import 'package:sheikh_go_driver/features/attendance/presentation/attendance_notifier.dart';
import 'package:sheikh_go_driver/features/attendance/presentation/attendance_screen.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_display.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/fleet_vehicle_filters.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/fleet_hub_status_row.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/widgets/fleet_vehicle_tile.dart';
import 'package:sheikh_go_driver/features/more/presentation/more_screen.dart';
import 'package:sheikh_go_driver/features/notifications/presentation/widgets/notification_center_tabs.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';
import 'package:sheikh_go_driver/shared/widgets/sg_ui.dart';

/// Dark mode: every text and icon must stand out from what is painted behind
/// it (WCAG AA: 4.5 for text, 3 for icons and large text). Light mode must keep
/// the colours it always had.

double _contrast(Color a, Color b) {
  final x = a.computeLuminance(), y = b.computeLuminance();
  return (math.max(x, y) + 0.05) / (math.min(x, y) + 0.05);
}

class _NoAttendance extends AttendanceNotifier {
  @override
  Future<List<AttendanceRecord>> build() async => const [];
}

FleetSession _session(String role, {int? driverId}) => FleetSession(
      accessToken: 't',
      refreshToken: 'r',
      userId: 1,
      tenantId: 1,
      displayName: 'Test',
      roles: [role],
      permissions: const [
        'Booking.View',
        'Trip.View',
        'Vehicle.View',
        'Driver.View',
        'GPS.View',
        'Fuel.View',
        'Maintenance.View',
        'Notification.View',
      ],
      authMode: driverId == null ? AuthMode.staff : AuthMode.driver,
      driverId: driverId,
    );

const _page = Key('page');

/// Texts and icons that are too weak against the pixels around them.
Future<List<String>> _weak(WidgetTester tester) async {
  final boundary = tester.renderObject<RenderRepaintBoundary>(
    find.byKey(_page),
  );
  final (w, h, px) = (await tester.runAsync(() async {
    final image = await boundary.toImage();
    final data = await image.toByteData(format: ui.ImageByteFormat.rawRgba);
    return (image.width, image.height, data!);
  }))!;

  final weak = <String>[];
  for (final p in tester.renderObjectList<RenderParagraph>(
    find.byType(RichText),
  )) {
    final rect = p.localToGlobal(Offset.zero) & p.size;
    if (rect.isEmpty ||
        rect.top < 2 ||
        rect.left < 3 ||
        rect.bottom > h - 3 ||
        rect.right > w - 4) {
      continue;
    }
    // Most common colour on a thin frame around the text.
    final seen = <int, int>{};
    void look(int x, int y) => seen.update(
          px.getUint32((y * w + x) * 4),
          (n) => n + 1,
          ifAbsent: () => 1,
        );
    final box = rect.inflate(2);
    for (var x = box.left.floor(); x <= box.right.floor(); x++) {
      look(x, box.top.floor());
      look(x, box.bottom.floor());
    }
    for (var y = box.top.floor(); y <= box.bottom.floor(); y++) {
      look(box.left.floor(), y);
      look(box.right.floor(), y);
    }
    final rgba = seen.entries.reduce((a, b) => a.value >= b.value ? a : b).key;
    final back = Color(0xFF000000 | (rgba >> 8));

    final style = p.text.style;
    if (style?.color == null) continue;
    final icon = style!.fontFamily == 'MaterialIcons';
    final size = style.fontSize ?? 14;
    final large =
        size >= 24 || (size >= 18.6 && (style.fontWeight?.value ?? 400) >= 700);
    final ink = Color.alphaBlend(style.color!, back);
    final ratio = _contrast(ink, back);
    if (ratio < (icon || large ? 3 : 4.5) - 0.05) {
      weak.add('${icon ? 'icon' : '"${p.text.toPlainText()}"'} '
          '$ink on $back = ${ratio.toStringAsFixed(2)}');
    }
  }
  return weak;
}

void main() {
  setUpAll(() async {
    final loader = FontLoader('PlusJakartaSans')
      ..addFont(rootBundle.load('assets/fonts/PlusJakartaSans-Variable.ttf'));
    await loader.load();
  });

  const dark = SgPalette.dark;
  const light = SgPalette.light;

  group('palette', () {
    final inks = {
      'textPrimary': dark.textPrimary,
      'textSecondary': dark.textSecondary,
      'textMuted': dark.textMuted,
      'brand': dark.brand,
      'danger': dark.danger,
      'info': dark.info,
      'success': dark.success,
      'warning': dark.warning,
    };
    for (final MapEntry(key: name, value: c) in inks.entries) {
      test('dark $name reads on every dark surface and its own tint', () {
        for (final back in [dark.surface, dark.card, dark.chipBg]) {
          expect(_contrast(c, back), greaterThanOrEqualTo(4.5),
              reason: '$name on $back');
        }
        final tint = Color.alphaBlend(c.withValues(alpha: 0.12), dark.card);
        expect(_contrast(c, tint), greaterThanOrEqualTo(4.5));
      });
    }

    test('light mode keeps its colours', () {
      expect(light.brand, const Color(0xFF0E4B52));
      expect(light.danger, const Color(0xFFDC2626));
      expect(light.info, const Color(0xFF2563EB));
      expect(light.success, const Color(0xFF10B981));
      expect(light.warning, const Color(0xFFF59E0B));
      expect(light.textMuted, const Color(0xFF4A6B6E));
      expect(light.on(Colors.white, Colors.black), Colors.white);
      for (final c in [AppColors.primaryDark, const Color(0xFFB42318)]) {
        expect(light.ink(c), c);
      }
    });

    test('ink lifts any dark shade in dark mode', () {
      for (final c in const [
        AppColors.primary,
        AppColors.primaryDark,
        AppColors.navy,
        AppColors.textMuted,
        Color(0xFFB42318),
        Color(0xFFB45309),
        Color(0xFF1D4ED8),
        Color(0xFF9F1239),
        Color(0xFF475569),
        Color(0xFF15803D),
      ]) {
        expect(_contrast(dark.ink(c), dark.chipBg), greaterThanOrEqualTo(4.5),
            reason: '$c');
        expect(dark.ink(dark.ink(c)), dark.ink(c));
      }
    });

    for (final (name, theme) in [
      ('light', AppTheme.light),
      ('dark', AppTheme.dark),
    ]) {
      test('$name filled button label reads on the button', () {
        final s = theme.filledButtonTheme.style!;
        expect(
          _contrast(
              s.foregroundColor!.resolve({})!, s.backgroundColor!.resolve({})!),
          greaterThanOrEqualTo(4.5),
        );
      });
    }
  });

  final now = DateTime.now();
  FleetVehicleLocation vehicle(FleetTrackStatus status, {int age = 20}) =>
      FleetVehicleLocation(
        vehicleId: 7,
        vehicleName: 'Toyota Hiace',
        registrationNumber: 'TST-100',
        companyName: 'Test Travel',
        status: status,
        latitude: 32.2,
        longitude: 74.6,
        lastUpdated: now.subtract(Duration(seconds: age)),
        speed: 42,
        ignition: true,
        driverName: 'Test Driver',
        driverPhone: '03000000000',
        hasGps: true,
      );

  final screens = <String, (Widget, List<Override>)>{
    'More menu': (
      const MoreScreen(),
      [
        fleetSessionProvider
            .overrideWithValue(_session(FleetRole.driver, driverId: 4)),
      ],
    ),
    for (final (name, v) in [
      ('moving', vehicle(FleetTrackStatus.moving)),
      ('idle, stale', vehicle(FleetTrackStatus.idle, age: 400)),
      ('offline', vehicle(FleetTrackStatus.offline, age: 90000)),
    ])
      'vehicle card, $name': (
        Scaffold(
          body: Padding(
            padding: const EdgeInsets.all(16),
            child: Align(
              alignment: Alignment.topCenter,
              child: FleetVehicleTile(vehicle: v),
            ),
          ),
        ),
        [fleetClockProvider.overrideWith((ref) => Stream.value(now))],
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
    ),
    'status badges': (
      const Scaffold(
        body: Padding(
          padding: EdgeInsets.all(16),
          child: Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              StatusBadge('Confirmed'),
              StatusBadge('Pending'),
              StatusBadge('Cancelled'),
              StatusBadge('Completed'),
              StatusBadge('Started'),
              StatusBadge('Arrived'),
              StatusBadge('Accepted'),
            ],
          ),
        ),
      ),
      const [],
    ),
    'alert filters': (
      Scaffold(
        body: Column(
          children: [
            const SizedBox(height: 16),
            NotificationCenterTabs(
              onDark: false,
              selected: NotificationCenterTab.alerts,
              alertsCount: 2,
              notificationsCount: 5,
              onSelected: (_) {},
            ),
            const SizedBox(height: 16),
            AlertSeverityFilters(
              selected: const {AlertDisplaySeverity.critical},
              criticalCount: 1,
              warningCount: 2,
              infoCount: 3,
              onToggle: (_) {},
            ),
          ],
        ),
      ),
      const [],
    ),
    'attendance': (
      const AttendanceScreen(),
      [
        fleetSessionProvider
            .overrideWithValue(_session(FleetRole.driver, driverId: 4)),
        attendanceHistoryProvider.overrideWith(_NoAttendance.new),
      ],
    ),
  };

  for (final MapEntry(key: name, value: (screen, overrides))
      in screens.entries) {
    testWidgets('$name reads in dark mode', (tester) async {
      tester.view.physicalSize = const Size(360, 772);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await tester.pumpWidget(
        ProviderScope(
          overrides: overrides,
          child: RepaintBoundary(
            key: _page,
            child: MaterialApp.router(
              theme: AppTheme.dark,
              debugShowCheckedModeBanner: false,
              supportedLocales: AppLocalizations.supportedLocales,
              localizationsDelegates: AppLocalizations.localizationsDelegates,
              routerConfig: GoRouter(
                routes: [GoRoute(path: '/', builder: (_, __) => screen)],
              ),
            ),
          ),
        ),
      );
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 300));
      expect(find.byType(RichText), findsWidgets);
      expect(await _weak(tester), isEmpty);
    });
  }
}
