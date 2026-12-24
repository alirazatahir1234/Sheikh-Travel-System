import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/features/alerts/domain/gps_alert_models.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/alerts_notifier.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/notifications/domain/notification_models.dart';
import 'package:sheikh_go_driver/features/notifications/presentation/notifications_notifier.dart';
import 'package:sheikh_go_driver/features/notifications/presentation/notifications_screen.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';

import '../helpers/owner_fakes.dart';

const _company = CompanyContext(
  companyId: 7,
  tenantId: 7,
  companyName: 'Sheikh Transport',
);

const _manager = FleetSession(
  accessToken: 'token',
  refreshToken: 'refresh',
  userId: 1,
  tenantId: 7,
  displayName: 'Ops Manager',
  roles: [FleetRole.fleetManager],
  permissions: [FleetPermissions.gpsView, FleetPermissions.vehicleView],
  authMode: AuthMode.staff,
  companyContext: _company,
);

final _driver = FleetSession(
  accessToken: 'token',
  refreshToken: 'refresh',
  userId: 2,
  tenantId: 7,
  displayName: 'Driver One',
  roles: const [FleetRole.driver],
  permissions: FleetPermissions.driverDefaults,
  authMode: AuthMode.driver,
  driverId: 99,
  companyContext: _company,
);

GpsAlertEvent _openAlert(int id, int vehicleId) => GpsAlertEvent(
      id: id,
      vehicleId: vehicleId,
      eventType: 'offline',
      latitude: 0,
      longitude: 0,
      speed: 0,
      message: 'open',
      timestamp: DateTime.utc(2026, 12, 13, 9),
      isAcknowledged: false,
      severity: 'critical',
      status: '',
    );

class _FakeAlerts extends AlertsNotifier {
  static int loads = 0;

  @override
  Future<AlertsState> build() async {
    loads++;
    return AlertsState(events: [_openAlert(101, 1), _openAlert(102, 2)]);
  }
}

List<AppNotification> _inbox() {
  final now = DateTime.now().toUtc();
  AppNotification n(
          int id, String title, String message, String type, int secondsAgo) =>
      AppNotification(
        id: id,
        title: title,
        message: message,
        type: type,
        isRead: false,
        createdAt: now.subtract(Duration(seconds: secondsAgo)),
      );
  return [
    n(1, 'Escalation L2: vehicle_offline',
        'No acknowledgement for vehicle_offline (ref #50).', 'Sos', 5),
    n(
        2,
        'Vehicle offline alert',
        'Vehicle #50 has not reported GPS for 30+ minutes.',
        'VehicleOffline',
        10),
    n(3, 'Ignition ON', 'Vehicle BWY 217: ignition / ACC turned ON.', 'System',
        40),
    n(4, 'Ignition OFF', 'Vehicle BWY 217: ignition / ACC turned OFF.',
        'System', 20),
    n(5, 'Trip #1042 completed', 'Driver Imran · 46 km', 'TripCompleted', 30),
    n(6, 'Harsh braking',
        'Vehicle BWY 217: harsh braking / hard stop detected.', 'System', 50),
  ];
}

Widget _app(FleetSession session, {OwnerInboxState? inbox}) {
  final router = GoRouter(
    initialLocation: '/notifications',
    routes: [
      GoRoute(
        path: '/notifications',
        builder: (_, __) => const NotificationsScreen(),
      ),
      GoRoute(
        path: '/alerts',
        builder: (_, __) => const Scaffold(body: Text('ALERTS SCREEN')),
      ),
    ],
  );
  return ProviderScope(
    overrides: [
      fleetSessionProvider.overrideWithValue(session),
      notificationsListProvider.overrideWith((ref) async => _inbox()),
      unreadNotificationsCountProvider.overrideWith((ref) async => 5),
      alertsProvider.overrideWith(_FakeAlerts.new),
      if (inbox != null)
        ownerInboxProvider.overrideWith(() => FakeInbox(inbox)),
    ],
    child: MaterialApp.router(
      routerConfig: router,
      locale: const Locale('en'),
      supportedLocales: AppLocalizations.supportedLocales,
      localizationsDelegates: const [
        AppLocalizations.delegate,
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
      ],
    ),
  );
}

void main() {
  testWidgets('manager: alerts and notifications are separate', (tester) async {
    await tester.pumpWidget(_app(_manager));
    await tester.pumpAndSettle();

    expect(find.text('Notification Center'), findsOneWidget);
    // Tenant chip: whose data this is.
    expect(find.text('Sheikh Transport'), findsOneWidget);
    expect(find.byKey(const ValueKey('nc-tab-alerts')), findsOneWidget);
    expect(find.byKey(const ValueKey('nc-tab-notifications')), findsOneWidget);

    // Alert rows are not in the notifications list...
    expect(find.text('Escalation L2: vehicle_offline'), findsNothing);
    expect(find.text('Vehicle offline alert'), findsNothing);
    // Harsh braking is an alert too — it must not show in notifications.
    expect(find.text('Harsh braking'), findsNothing);
    // ...but not hidden either: the banner points to Alerts.
    expect(find.byKey(const ValueKey('nc-alerts-banner')), findsOneWidget);
    expect(find.text('2 alerts need attention'), findsOneWidget);

    // Ignition ON → OFF grouped into one row.
    expect(find.text('Ignition ON → OFF · BWY 217'), findsOneWidget);
    expect(find.textContaining('2 events grouped'), findsOneWidget);
    expect(find.text('Trip #1042 completed'), findsOneWidget);
    expect(find.text('TODAY'), findsOneWidget);
  });

  testWidgets('manager: Alerts tab opens the Alerts screen', (tester) async {
    await tester.pumpWidget(_app(_manager));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('nc-tab-alerts')));
    await tester.pumpAndSettle();
    expect(find.text('ALERTS SCREEN'), findsOneWidget);
  });

  testWidgets('driver: no Alerts tab, alert rows shown inline with severity',
      (tester) async {
    await tester.pumpWidget(_app(_driver));
    await tester.pumpAndSettle();

    expect(find.byKey(const ValueKey('nc-tab-alerts')), findsNothing);
    expect(find.byKey(const ValueKey('nc-alerts-banner')), findsNothing);
    expect(find.text('Escalation L2: vehicle_offline'), findsOneWidget);
    expect(find.text('CRITICAL'), findsWidgets);
    // Harsh braking stays inline for a driver, styled as a warning.
    expect(find.text('Harsh braking'), findsOneWidget);
    expect(find.text('WARNING'), findsWidgets);
  });

  group('owner', () {
    final cards = [
      for (var i = 0; i < 3; i++)
        InboxCard(key: '$i', kind: InboxKind.powerCut, vehicleIds: {i}),
    ];
    final banner = find.byKey(const ValueKey('nc-alerts-banner'));

    Future<void> pump(WidgetTester tester, OwnerInboxState inbox) async {
      _FakeAlerts.loads = 0;
      await tester.pumpWidget(_app(ownerSession(), inbox: inbox));
      await tester.pumpAndSettle();
      expect(find.text('Trip #1042 completed'), findsOneWidget);
      expect(_FakeAlerts.loads, 0, reason: 'the other alerts list is not read');
    }

    testWidgets('the number is the one of the to-do list', (tester) async {
      await pump(tester, OwnerInboxState(cards: cards));
      expect(find.text('3 things need you'), findsOneWidget);
      // The badge on the Alerts side.
      expect(find.text('3'), findsOneWidget);
      expect(find.textContaining('Acknowledge'), findsNothing);
    });

    testWidgets('a plus when there are more', (tester) async {
      await pump(tester, OwnerInboxState(cards: cards, more: true));
      expect(find.text('3+ things need you'), findsOneWidget);
    });

    testWidgets('no card while loading or with nothing to do', (tester) async {
      await pump(tester, OwnerInboxState(cards: cards, loading: true));
      expect(banner, findsNothing);
      await tester.pumpWidget(const SizedBox());
      await pump(tester, const OwnerInboxState());
      expect(banner, findsNothing);
    });
  });
}
