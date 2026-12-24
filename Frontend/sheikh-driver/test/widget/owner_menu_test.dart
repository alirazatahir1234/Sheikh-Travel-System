import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/core/l10n/l10n.dart';
import 'package:sheikh_go_driver/core/navigation/fleet_nav_config.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/more/domain/owner_menu_groups.dart';
import 'package:sheikh_go_driver/features/more/presentation/owner_menu_screen.dart';
import 'package:sheikh_go_driver/features/notifications/presentation/notifications_notifier.dart';
import 'package:sheikh_go_driver/shared/widgets/owner_ui.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

const _all = [
  ...ownerPermissions,
  FleetPermissions.bookingView,
  FleetPermissions.reportView,
  FleetPermissions.fuelView,
];

FleetSession _session(
  String role, {
  List<String> permissions = _all,
  bool ai = false,
}) =>
    ownerSession(roles: [role], permissions: permissions).copyWith(
      companyContext: CompanyContext(
        companyId: 1,
        tenantId: 1,
        companyName: 'Example Transport',
        enabledModuleKeys: [if (ai) 'ai'],
      ),
    );

List<Override> _overrides(FleetSession session, {int unread = 0}) => [
      fleetSessionProvider.overrideWithValue(session),
      unreadNotificationsCountProvider.overrideWith((ref) async => unread),
    ];

List<OwnerMenuRow> _rows(FleetSession session) => [
      for (final g in ownerMenuGroups(
          lookupAppLocalizations(const Locale('en')), session))
        ...g.rows,
    ];

Set<String> _routes(FleetSession session) => {
      for (final row in _rows(session))
        for (final link in row.links) link.route,
    };

/// The menu with a real page behind every route, to see where Back goes.
Future<GoRouter> _pumpWithPages(
  WidgetTester tester,
  FleetSession session,
) async {
  final router = GoRouter(
    initialLocation: '/more',
    routes: [
      GoRoute(path: '/more', builder: (_, __) => const OwnerMenuScreen()),
      for (final route in _routes(session))
        GoRoute(path: route, builder: (_, __) => Text('at $route')),
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: _overrides(session),
      child: MaterialApp.router(
        theme: AppTheme.light,
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        routerConfig: router,
      ),
    ),
  );
  await tester.pumpAndSettle();
  return router;
}

Future<void> _tap(WidgetTester tester, Finder what) async {
  await tester.scrollUntilVisible(
    what,
    120,
    scrollable: find.byType(Scrollable).first,
  );
  await tester.pumpAndSettle();
  await tester.tap(what);
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(loadAppFont);

  final superAdmin = _session(FleetRole.superAdmin, ai: true);

  for (final phone in phoneCases) {
    testWidgets('fits $phone', (tester) async {
      await pumpPhone(
        tester,
        const OwnerMenuScreen(),
        phone: phone,
        overrides: _overrides(superAdmin, unread: 1284),
      );
      await expectFits(tester);
    });

    testWidgets('sheets fit $phone', (tester) async {
      await pumpPhone(
        tester,
        const OwnerMenuScreen(),
        phone: phone,
        overrides: _overrides(superAdmin),
      );
      final l10n = lookupAppLocalizations(phone.locale);
      for (final title in [
        l10n.owLockTheft,
        l10n.owReports,
        l10n.owProfileSettings,
      ]) {
        await _tap(tester, find.text(title));
        expect(find.byType(BottomSheet), findsOneWidget);
        expect(tester.takeException(), isNull);
        expect(layoutProblems(tester), isEmpty, reason: title);
        await tester.tapAt(const Offset(10, 30));
        await tester.pumpAndSettle();
        expect(find.byType(BottomSheet), findsNothing);
      }
    });
  }

  testWidgets('dark mode fits', (tester) async {
    await pumpPhone(
      tester,
      const OwnerMenuScreen(),
      brightness: Brightness.dark,
      overrides: _overrides(superAdmin, unread: 3),
    );
    await expectFits(tester);
  });

  for (final role in [
    FleetRole.owner,
    FleetRole.tenantAdmin,
    FleetRole.superAdmin,
  ]) {
    for (final (name, permissions) in [
      ('all permissions', _all),
      ('tracking only', ownerPermissions),
      ('nothing', const <String>[]),
    ]) {
      test('$role, $name: same screens as the older menu', () {
        final session = _session(role, permissions: permissions);
        final routes = _routes(session);
        for (final e in FleetNavConfig.ownerMoreEntries) {
          // Alerts is a tab of its own.
          final expected = e.isVisible(session) && e.route != '/alerts';
          expect(routes.contains(e.route), expected, reason: e.route);
        }
        expect(
          routes.contains('/documents'),
          session.hasPermission(FleetPermissions.vehicleView),
        );
        expect(routes, contains('/activities'));
      });
    }
  }

  test('engine commands are for the platform admin only', () {
    expect(
        _routes(_session(FleetRole.owner)), isNot(contains('/gps/commands')));
    expect(
      _routes(_session(FleetRole.tenantAdmin)),
      isNot(contains('/gps/commands')),
    );
    expect(_routes(superAdmin), contains('/gps/commands'));
  });

  test('Ask AI only for those who already have it', () {
    expect(
        _routes(_session(FleetRole.owner, ai: true)), isNot(contains('/ai')));
    expect(_routes(_session(FleetRole.tenantAdmin)), isNot(contains('/ai')));
    expect(_routes(_session(FleetRole.tenantAdmin, ai: true)), contains('/ai'));
  });

  test('empty rows and groups are left out; one link shows its own name', () {
    final rows = _rows(_session(FleetRole.owner, permissions: const []));
    expect(rows.every((r) => r.links.isNotEmpty), isTrue);
    expect(rows.map((r) => r.title), isNot(contains('Fuel')));
    expect(rows.map((r) => r.title), isNot(contains('Zones and parking')));
    expect(rows.map((r) => r.title), contains('Recent activity'));

    final noBookings = _rows(
      _session(FleetRole.owner, permissions: ownerPermissions),
    ).map((r) => r.title);
    expect(noBookings, contains('Past trips'));
    expect(noBookings, isNot(contains('Trips and bookings')));
  });

  testWidgets('every screen opens by tapping, and Back returns to the menu',
      (tester) async {
    final router = await _pumpWithPages(tester, superAdmin);
    for (final row in _rows(superAdmin)) {
      for (final link in row.links) {
        await _tap(tester, find.text(row.title));
        if (row.links.length > 1) {
          expect(find.byType(BottomSheet), findsOneWidget, reason: row.title);
          await tester.tap(
            find.descendant(
              of: find.byType(BottomSheet),
              matching: find.widgetWithText(OwnerRow, link.title),
            ),
          );
          await tester.pumpAndSettle();
        }
        expect(find.byType(BottomSheet), findsNothing);
        expect(find.text('at ${link.route}'), findsOneWidget);
        expect(router.canPop(), isTrue, reason: link.route);
        router.pop();
        await tester.pumpAndSettle();
        expect(find.byType(OwnerMenuScreen), findsOneWidget);
      }
    }
  });

  testWidgets('closing the sheet opens nothing', (tester) async {
    final router = await _pumpWithPages(tester, superAdmin);
    await _tap(tester, find.text('Reports'));
    await tester.tapAt(const Offset(20, 20));
    await tester.pumpAndSettle();
    expect(find.byType(BottomSheet), findsNothing);
    expect(router.canPop(), isFalse);
  });

  testWidgets('unread messages are counted; none shows no number',
      (tester) async {
    Finder number(String n) => find.descendant(
          of: find.widgetWithText(OwnerRow, 'Notifications'),
          matching: find.text(n),
        );
    Future<void> pump(int unread) async {
      await pumpPhone(
        tester,
        const OwnerMenuScreen(),
        phone: const PhoneCase('tall', Size(400, 1600), 1, Locale('en')),
        overrides: _overrides(superAdmin, unread: unread),
      );
      await tester.pumpAndSettle();
    }

    await pump(12);
    expect(number('12'), findsOneWidget);
    await tester.pumpWidget(const SizedBox());
    await pump(0);
    expect(number('0'), findsNothing);
  });

  testWidgets('search opens the search the old Home had', (tester) async {
    await pumpPhone(
      tester,
      const OwnerMenuScreen(),
      overrides: _overrides(superAdmin),
    );
    await tester.tap(find.text('Find a vehicle, driver or trip'));
    await tester.pumpAndSettle();
    expect(find.byType(TextField), findsOneWidget);
  });

  testWidgets('signed out: nothing, no request', (tester) async {
    await pumpPhone(
      tester,
      const OwnerMenuScreen(),
      overrides: [fleetSessionProvider.overrideWithValue(null)],
    );
    expect(find.byType(OwnerRow), findsNothing);
  });
}
