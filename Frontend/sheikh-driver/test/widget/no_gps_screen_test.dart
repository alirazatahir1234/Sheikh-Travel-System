import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/subscription/presentation/no_gps_screen.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';

/// Answers the module check without storage or network.
class _FakeAuthRepository extends ChangeNotifier implements AuthRepository {
  _FakeAuthRepository({this.answers = true});

  final bool answers;
  int checks = 0;

  @override
  Future<bool> refreshCompanyContext() async {
    checks++;
    return answers;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

FleetSession _session() => const FleetSession(
      accessToken: 'token',
      refreshToken: 'refresh',
      userId: 1,
      tenantId: 1,
      displayName: 'Owner',
      roles: ['TENANT_ADMIN'],
      permissions: [],
      authMode: AuthMode.staff,
      companyContext: CompanyContext(
        companyId: 1,
        tenantId: 1,
        companyName: 'Nexus Travels',
        enabledModuleKeys: ['dashboard', 'travel-agency', 'cargo-clearance'],
      ),
    );

Widget _app(_FakeAuthRepository auth, {Locale locale = const Locale('en')}) =>
    ProviderScope(
      overrides: [
        fleetSessionProvider.overrideWithValue(_session()),
        authRepositoryProvider.overrideWith((_) => auth),
      ],
      child: MaterialApp(
        locale: locale,
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        supportedLocales: AppLocalizations.supportedLocales,
        home: const NoGpsScreen(),
      ),
    );

void main() {
  testWidgets('names what the company has and where to open it',
      (tester) async {
    await tester.pumpWidget(_app(_FakeAuthRepository()));
    await tester.pumpAndSettle();

    expect(
        find.text('Your company does not have GPS tracking'), findsOneWidget);
    expect(
        find.textContaining('TravelNexus + Cargo & Customs'), findsOneWidget);
    expect(find.byKey(const Key('no-gps-sign-out')), findsOneWidget);
  });

  testWidgets('asks the API again and says when nothing changed',
      (tester) async {
    final auth = _FakeAuthRepository();
    await tester.pumpWidget(_app(auth));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('no-gps-check-again')));
    await tester.pumpAndSettle();

    expect(auth.checks, 1);
    expect(find.textContaining('Still no GPS tracking'), findsOneWidget);
  });

  testWidgets('does not claim an answer when the server was not reached',
      (tester) async {
    await tester.pumpWidget(_app(_FakeAuthRepository(answers: false)));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('no-gps-check-again')));
    await tester.pumpAndSettle();

    expect(find.textContaining('Still no GPS tracking'), findsNothing);
    expect(find.textContaining('Could not reach the server'), findsOneWidget);
  });

  testWidgets('fits a small phone with large text in Urdu', (tester) async {
    tester.view.physicalSize = const Size(320, 480);
    tester.view.devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = 1.8;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

    await tester
        .pumpWidget(_app(_FakeAuthRepository(), locale: const Locale('ur')));
    await tester.pumpAndSettle();

    expect(tester.takeException(), isNull);
    expect(find.textContaining('TravelNexus'), findsOneWidget);
  });
}
