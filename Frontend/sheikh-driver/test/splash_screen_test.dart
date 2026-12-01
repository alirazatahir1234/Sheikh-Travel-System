import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/auth/presentation/splash_screen.dart';
import 'package:sheikh_go_driver/shared/widgets/sg_brand_loader.dart';

void main() {
  group('resolveSplashRoute', () {
    test('logged in goes to dashboard', () {
      expect(
        resolveSplashRoute(
          isLoggedIn: true,
          sessionExpired: false,
          onboardingComplete: false,
        ),
        '/dashboard',
      );
    });

    test('session expired goes to session-expired', () {
      expect(
        resolveSplashRoute(
          isLoggedIn: false,
          sessionExpired: true,
          onboardingComplete: true,
        ),
        '/session-expired',
      );
    });

    test('logged out goes to login', () {
      expect(
        resolveSplashRoute(
          isLoggedIn: false,
          sessionExpired: false,
          onboardingComplete: true,
        ),
        '/login',
      );
    });

    test('incomplete onboarding goes to onboarding', () {
      expect(
        resolveSplashRoute(
          isLoggedIn: false,
          sessionExpired: false,
          onboardingComplete: false,
        ),
        '/onboarding',
      );
    });
  });

  testWidgets('SplashBrandPanel shows branding and animated loader',
      (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        theme: ThemeData.dark(),
        home: const SplashBrandPanel(
          isDark: true,
          logoFade: AlwaysStoppedAnimation(1),
          logoScale: AlwaysStoppedAnimation(1),
        ),
      ),
    );

    expect(find.text('SheikhGo'), findsOneWidget);
    expect(find.text(kSplashTagline), findsOneWidget);
    expect(find.byType(SgProgressLoader), findsOneWidget);
  });
}
