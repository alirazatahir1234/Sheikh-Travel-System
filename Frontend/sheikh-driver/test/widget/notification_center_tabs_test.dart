import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/notifications/presentation/widgets/notification_center_tabs.dart';
import 'package:sheikh_go_driver/l10n/generated/app_localizations.dart';

void main() {
  Future<void> pump(
    WidgetTester tester, {
    required NotificationCenterTab selected,
  }) {
    return tester.pumpWidget(
      MaterialApp(
        localizationsDelegates: const [
          AppLocalizations.delegate,
          GlobalMaterialLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
        ],
        supportedLocales: AppLocalizations.supportedLocales,
        home: Scaffold(
          body: NotificationCenterTabs(
            onDark: false,
            selected: selected,
            alertsCount: 3,
            notificationsCount: 120,
            onSelected: (_) {},
          ),
        ),
      ),
    );
  }

  testWidgets('the side you are on carries no badge — its list counts itself',
      (tester) async {
    await pump(tester, selected: NotificationCenterTab.alerts);

    expect(find.text('3'), findsNothing);
    expect(find.text('99+'), findsOneWidget); // notifications, the other side
  });

  testWidgets('switching sides moves the badge', (tester) async {
    await pump(tester, selected: NotificationCenterTab.notifications);

    expect(find.text('3'), findsOneWidget); // alerts, now the other side
    expect(find.text('99+'), findsNothing);
  });
}
