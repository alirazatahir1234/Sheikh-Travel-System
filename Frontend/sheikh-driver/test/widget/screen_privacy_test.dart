import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/constants/app_theme.dart';
import 'package:sheikh_go_driver/core/providers/locale_provider.dart';
import 'package:sheikh_go_driver/core/security/app_lock.dart';
import 'package:sheikh_go_driver/core/security/secure_screen.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';

final _owner = FleetSession(
  accessToken: 'a',
  refreshToken: 'r',
  userId: 7,
  tenantId: 3,
  displayName: 'Owner',
  roles: const [FleetRole.owner],
  permissions: FleetPermissions.driverDefaults,
  authMode: AuthMode.staff,
);

Finder _cover() => find.byWidgetPredicate(
      (w) => w is ColoredBox && w.color == AppColors.splashNavyTop,
    );

/// Low #5: screenshots and the app-switcher snapshot.
void main() {
  group('app-switcher cover', () {
    Future<void> pump(WidgetTester tester, FleetSession? session) =>
        tester.pumpWidget(ProviderScope(
          overrides: [
            fleetSessionProvider.overrideWithValue(session),
            biometricLockEnabledProvider.overrideWith((ref) => false),
          ],
          child: const MaterialApp(
            home: AppLockLifecycle(child: Text('live fleet data')),
          ),
        ));

    testWidgets('signed in, lock off: covered when leaving the app',
        (tester) async {
      await pump(tester, _owner);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pump();
      expect(_cover(), findsOneWidget);

      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pump();
      expect(_cover(), findsNothing);
    });

    testWidgets('signed out: nothing to hide', (tester) async {
      await pump(tester, null);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pump();
      expect(_cover(), findsNothing);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    });
  });

  group('SecureScreen (Android FLAG_SECURE)', () {
    final calls = <Object?>[];

    setUp(() {
      calls.clear();
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(SecureScreen.channel, (call) async {
        calls.add('${call.method}:${call.arguments}');
        return null;
      });
    });

    tearDown(() {
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(SecureScreen.channel, null);
    });

    testWidgets('on while a secure screen is shown, off after it closes',
        (tester) async {
      await tester.pumpWidget(const SecureScreen(
        child: SecureScreen(child: SizedBox()),
      ));
      expect(calls, ['setSecure:true']);
      expect(SecureScreen.activeCount, 2);

      await tester.pumpWidget(const SizedBox());
      expect(calls, ['setSecure:true', 'setSecure:false']);
      expect(SecureScreen.activeCount, 0);
    }, variant: TargetPlatformVariant.only(TargetPlatform.android));

    testWidgets('not called on iOS', (tester) async {
      await tester.pumpWidget(const SecureScreen(child: SizedBox()));
      await tester.pumpWidget(const SizedBox());
      expect(calls, isEmpty);
    }, variant: TargetPlatformVariant.only(TargetPlatform.iOS));
  });
}
