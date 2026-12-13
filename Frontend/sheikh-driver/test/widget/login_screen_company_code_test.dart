import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:hive/hive.dart';
import 'package:sheikh_go_driver/core/errors/app_exception.dart';
import 'package:sheikh_go_driver/core/providers/locale_provider.dart';
import 'package:sheikh_go_driver/core/providers/theme_provider.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/auth/presentation/login_screen.dart';

/// Records every login request; answers from [outcomes] in order
/// (an exception is thrown, anything else counts as success).
class _FakeAuthRepository extends ChangeNotifier implements AuthRepository {
  _FakeAuthRepository(this.outcomes);

  final List<Object?> outcomes;
  final List<LoginRequest> requests = [];

  @override
  Future<void> login(LoginRequest request) async {
    requests.add(request);
    final outcome = outcomes.isEmpty ? null : outcomes.removeAt(0);
    if (outcome is Exception) throw outcome;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

/// In-memory stand-in for the Hive prefs box, so no test waits on disk I/O.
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

Widget _app(_FakeAuthRepository repo, _MemoryBox prefs) {
  final router = GoRouter(
    initialLocation: '/login',
    routes: [
      GoRoute(path: '/login', builder: (_, __) => const LoginScreen()),
      GoRoute(
        path: '/dashboard',
        builder: (_, __) => const Scaffold(body: Text('Dashboard screen')),
      ),
    ],
  );
  return ProviderScope(
    overrides: [
      authRepositoryProvider.overrideWith((_) => repo),
      prefsBoxProvider.overrideWithValue(prefs),
    ],
    child: MaterialApp.router(routerConfig: router),
  );
}

/// Finds a login field by its key; the label text also shows as the hint,
/// so finding by text would match twice.
Finder _field(String label) => find.byKey(switch (label) {
      'Email or phone' => LoginScreen.identifierFieldKey,
      'Password' => LoginScreen.passwordFieldKey,
      'Company code' => LoginScreen.companyCodeFieldKey,
      _ => throw ArgumentError('Unknown login field: $label'),
    });

Future<void> _tapContinue(WidgetTester tester) async {
  final button = find.byKey(LoginScreen.continueButtonKey);
  await tester.ensureVisible(button);
  await tester.pumpAndSettle();
  await tester.tap(button);
  await tester.pumpAndSettle();
}

void main() {
  late _MemoryBox prefs;

  setUp(() => prefs = _MemoryBox());

  testWidgets('company code field is hidden until the server asks',
      (tester) async {
    prefs.store[lastDriverCompanyCodePrefsKey] = 'acme';
    final repo = _FakeAuthRepository([]);
    await tester.pumpWidget(_app(repo, prefs));
    await tester.pumpAndSettle();

    expect(_field('Company code'), findsNothing);
  });

  testWidgets(
      'COMPANY_CODE_REQUIRED shows the field pre-filled from the last code; '
      'the saved code is not sent before the server asks', (tester) async {
    prefs.store[lastDriverCompanyCodePrefsKey] = 'acme';
    final repo = _FakeAuthRepository([
      const CompanyCodeRequiredException('Enter your company code.'),
    ]);
    await tester.pumpWidget(_app(repo, prefs));
    await tester.pumpAndSettle();

    await tester.enterText(_field('Email or phone'), '03001234567');
    await tester.enterText(_field('Password'), 'secret');
    await _tapContinue(tester);

    expect(repo.requests, hasLength(1));
    expect(repo.requests.single.companyCode, isNull);
    expect(_field('Company code'), findsOneWidget);
    expect(find.text('Enter your company code.'), findsOneWidget);
    final codeField = tester.widget<TextFormField>(_field('Company code'));
    expect(codeField.controller!.text, 'acme');
  });

  testWidgets('retry sends the company code and saves it after success',
      (tester) async {
    final repo = _FakeAuthRepository([
      const CompanyCodeRequiredException(),
      null,
    ]);
    await tester.pumpWidget(_app(repo, prefs));
    await tester.pumpAndSettle();

    await tester.enterText(_field('Email or phone'), '03001234567');
    await tester.enterText(_field('Password'), 'secret');
    await _tapContinue(tester);

    expect(_field('Company code'), findsOneWidget);
    await tester.enterText(_field('Company code'), ' Beta-Fleet ');
    await _tapContinue(tester);

    expect(repo.requests, hasLength(2));
    expect(repo.requests[0].companyCode, isNull);
    expect(repo.requests[1].companyCode, 'beta-fleet');
    expect(repo.requests[1].identifier, '03001234567');
    expect(find.text('Dashboard screen'), findsOneWidget);
    expect(prefs.store[lastDriverCompanyCodePrefsKey], 'beta-fleet');
  });

  testWidgets('changing the phone hides the company code field again',
      (tester) async {
    final repo = _FakeAuthRepository([
      const CompanyCodeRequiredException(),
      null,
    ]);
    await tester.pumpWidget(_app(repo, prefs));
    await tester.pumpAndSettle();

    await tester.enterText(_field('Email or phone'), '03001234567');
    await tester.enterText(_field('Password'), 'secret');
    await _tapContinue(tester);
    expect(_field('Company code'), findsOneWidget);

    await tester.enterText(_field('Email or phone'), '03009999999');
    await tester.pump();
    expect(_field('Company code'), findsNothing);

    await _tapContinue(tester);
    expect(repo.requests, hasLength(2));
    expect(repo.requests[1].companyCode, isNull);
    expect(prefs.store[lastDriverCompanyCodePrefsKey], isNull);
  });
}
