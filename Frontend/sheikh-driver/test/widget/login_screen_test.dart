import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/auth/presentation/login_screen.dart';

void main() {
  testWidgets('Login screen shows brand and form fields', (tester) async {
    await tester.pumpWidget(
      const ProviderScope(
        child: MaterialApp(home: LoginScreen()),
      ),
    );

    expect(find.text('SheikhGo'), findsOneWidget);
    expect(find.byKey(LoginScreen.continueButtonKey), findsOneWidget);
    expect(find.byKey(LoginScreen.identifierFieldKey), findsOneWidget);
    expect(find.byKey(LoginScreen.passwordFieldKey), findsOneWidget);
    // Each label appears above its field and again as the field's hint.
    expect(find.text('Email or phone'), findsWidgets);
    expect(find.text('Password'), findsWidgets);
  });

  testWidgets('Login validates empty fields', (tester) async {
    await tester.pumpWidget(
      const ProviderScope(
        child: MaterialApp(home: LoginScreen()),
      ),
    );

    final button = find.byKey(LoginScreen.continueButtonKey);
    await tester.ensureVisible(button);
    await tester.tap(button);
    await tester.pump();

    expect(find.text('Email or phone is required'), findsOneWidget);
    expect(find.text('Password is required'), findsOneWidget);
  });
}
