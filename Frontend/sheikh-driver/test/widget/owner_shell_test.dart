import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/core/l10n/l10n.dart';
import 'package:sheikh_go_driver/core/offline/connectivity_provider.dart';
import 'package:sheikh_go_driver/core/router/owner_entry.dart';
import 'package:sheikh_go_driver/features/ai/presentation/widgets/ai_assistant_fab.dart';
import 'package:sheikh_go_driver/features/alerts/domain/owner_inbox.dart';
import 'package:sheikh_go_driver/features/alerts/presentation/owner_inbox_notifier.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/shared/widgets/app_shell.dart';

import '../helpers/owner_fakes.dart';
import '../helpers/small_phone.dart';

const _tabs = ['/dashboard', '/fleet', '/alerts', '/more/drivers', '/more'];

Future<GoRouter> _pump(
  WidgetTester tester, {
  FleetSession? session,
  int cards = 0,
  bool online = true,
  PhoneCase phone = const PhoneCase('360', Size(360, 640), 1, Locale('en')),
}) async {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = phone.size;
  tester.view.viewPadding = const FakeViewPadding(top: 24, bottom: 48);
  tester.view.padding = const FakeViewPadding(top: 24, bottom: 48);
  tester.platformDispatcher.textScaleFactorTestValue = phone.scale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

  final router = GoRouter(
    initialLocation: '/dashboard',
    routes: [
      GoRoute(path: '/full', builder: (_, __) => const Text('full')),
      ShellRoute(
        builder: (_, __, child) => AppShell(child: child),
        routes: [
          for (final path in _tabs)
            GoRoute(
              path: path,
              builder: (_, __) => OwnerEntry(
                owner: SafeArea(child: Text('new $path')),
                others: Text('old $path'),
              ),
            ),
          GoRoute(
            path: '/documents',
            builder: (_, __) => const Text('papers'),
          ),
        ],
      ),
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        fleetSessionProvider.overrideWithValue(session ?? ownerSession()),
        isOnlineProvider.overrideWithValue(online),
        ownerInboxProvider.overrideWith(
          () => FakeInbox(
            OwnerInboxState(
              cards: [
                for (var i = 0; i < cards; i++)
                  InboxCard(
                    key: 'k$i',
                    kind: InboxKind.tooFast,
                    done: InboxDone.acknowledge,
                    vehicleIds: {i},
                  ),
              ],
              loading: false,
            ),
          ),
        ),
      ],
      child: MaterialApp.router(
        theme: AppTheme.light,
        locale: phone.locale,
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        routerConfig: router,
      ),
    ),
  );
  await tester.pumpAndSettle();
  return router;
}

/// Android's Back button; false means the app closes.
Future<bool> _back(WidgetTester tester) async {
  final handled = await tester.binding.handlePopRoute();
  await tester.pumpAndSettle();
  return handled;
}

void main() {
  setUpAll(loadAppFont);

  for (final phone in phoneCases) {
    testWidgets('five tabs fit: $phone', (tester) async {
      await _pump(tester, cards: 120, phone: phone);
      expect(tester.takeException(), isNull);
      expect(layoutProblems(tester), isEmpty);
      final bar = tester.widget<BottomNavigationBar>(
        find.byType(BottomNavigationBar),
      );
      expect(bar.items, hasLength(5));
      expect(find.text('99+'), findsWidgets);
    });
  }

  testWidgets('the alerts badge is the number of cards', (tester) async {
    await _pump(tester, cards: 5);
    expect(find.text('5'), findsWidgets);
    expect(find.text('Home'), findsWidgets);
    expect(find.text('Menu'), findsWidgets);
    expect(find.text('Map'), findsNothing);
  });

  testWidgets('the offline strip is below the clock, the page right below it',
      (tester) async {
    await _pump(tester, online: false);
    final strip = tester.getRect(find.textContaining('offline'));
    expect(strip.top, greaterThanOrEqualTo(24));
    final page = tester.getTopLeft(find.text('new /dashboard')).dy;
    expect(page - strip.bottom, inInclusiveRange(0, 16));
  });

  testWidgets('without the strip the page itself keeps clear of the clock',
      (tester) async {
    await _pump(tester);
    expect(tester.getTopLeft(find.text('new /dashboard')).dy, 24);
  });

  testWidgets('no AI bubble over the owner screens', (tester) async {
    await _pump(
      tester,
      session: ownerSession(roles: const [FleetRole.superAdmin]),
    );
    expect(find.byType(DraggableAiAssistantBubble), findsNothing);
  });

  testWidgets('the list is checked again after a page that can settle things',
      (tester) async {
    final router = await _pump(tester);
    final inbox = ProviderScope.containerOf(
      tester.element(find.byType(AppShell)),
    ).read(ownerInboxProvider.notifier) as FakeInbox;
    router.go('/alerts');
    await tester.pumpAndSettle();
    expect(inbox.refreshes, 0);
    router.push('/documents').ignore();
    await tester.pumpAndSettle();
    expect(inbox.refreshes, 0);
    await _back(tester);
    expect(find.text('new /alerts'), findsOneWidget);
    expect(inbox.refreshes, 1);
  });

  testWidgets('other roles keep their screens', (tester) async {
    final router = await _pump(
      tester,
      session: ownerSession(roles: const [FleetRole.fleetManager]),
    );
    expect(find.text('old /dashboard'), findsOneWidget);
    router.go('/fleet');
    await tester.pumpAndSettle();
    expect(find.text('old /fleet'), findsOneWidget);
    // Back on their tabs is what it was: the app closes.
    expect(await _back(tester), isFalse);
  });

  testWidgets('Back: pushed page, then its tab, then Home, then out',
      (tester) async {
    final router = await _pump(tester);
    for (final tab in _tabs.skip(1)) {
      router.go(tab);
      await tester.pumpAndSettle();
      router.push('/documents').ignore();
      await tester.pumpAndSettle();
      expect(find.text('papers'), findsOneWidget);

      expect(await _back(tester), isTrue);
      expect(find.text('new $tab'), findsOneWidget);
      expect(await _back(tester), isTrue);
      expect(find.text('new /dashboard'), findsOneWidget);
    }
    expect(await _back(tester), isFalse);
  });

  testWidgets('a tab opened from another page goes back to that page',
      (tester) async {
    final router = await _pump(tester);
    router.go('/fleet');
    await tester.pumpAndSettle();
    router.push('/alerts').ignore();
    await tester.pumpAndSettle();
    expect(find.text('new /alerts'), findsOneWidget);
    expect(await _back(tester), isTrue);
    expect(find.text('new /fleet'), findsOneWidget);
  });

  // Android 13+ asks before the press whether the app takes Back itself; a
  // wrong "no" closes the app without asking the router.
  testWidgets('Android is told who handles Back', (tester) async {
    bool? handles;
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
      SystemChannels.platform,
      (call) async {
        if (call.method == 'SystemNavigator.setFrameworkHandlesBack') {
          handles = call.arguments as bool;
        }
        return null;
      },
    );
    addTearDown(
      () => tester.binding.defaultBinaryMessenger
          .setMockMethodCallHandler(SystemChannels.platform, null),
    );
    final router = await _pump(tester);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    router.go('/alerts');
    await tester.pumpAndSettle();
    expect(handles, isTrue);
    // A full-screen page above the tabs (live tracking) comes and goes.
    router.push('/full').ignore();
    await tester.pumpAndSettle();
    router.pop();
    await tester.pumpAndSettle();
    expect(handles, isTrue);
    router.go('/dashboard');
    await tester.pumpAndSettle();
    expect(handles, isFalse);
    router.push('/documents').ignore();
    await tester.pumpAndSettle();
    expect(handles, isTrue);
    router.push('/full').ignore();
    await tester.pumpAndSettle();
    router.pop();
    await tester.pumpAndSettle();
    expect(find.text('papers'), findsOneWidget);
    expect(handles, isTrue);
  }, variant: TargetPlatformVariant.only(TargetPlatform.android));
}
