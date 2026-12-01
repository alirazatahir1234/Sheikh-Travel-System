import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:sheikh_go_driver/core/router/not_found_screen.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';

void main() {
  testWidgets(
      'unknown route shows a localized not-found page without the URI, '
      'and Go to dashboard leaves it', (tester) async {
    final router = GoRouter(
      initialLocation: '/trips/999?token=secret',
      routes: [
        GoRoute(
          path: '/dashboard',
          builder: (_, __) => const Scaffold(body: Text('dashboard-page')),
        ),
      ],
      errorBuilder: (_, __) => const NotFoundScreen(),
    );
    await tester.pumpWidget(MaterialApp.router(
      routerConfig: router,
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      supportedLocales: AppLocalizations.supportedLocales,
    ));
    await tester.pumpAndSettle();

    expect(find.text('Page not found'), findsOneWidget);
    expect(find.textContaining('/trips/999'), findsNothing);
    expect(find.textContaining('secret'), findsNothing);

    await tester.tap(find.text('Go to dashboard'));
    await tester.pumpAndSettle();
    expect(find.text('dashboard-page'), findsOneWidget);
  });
}
