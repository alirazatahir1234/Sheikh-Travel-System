import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/shared/widgets/sg_ui.dart';

Widget _wrap(Widget child) =>
    MaterialApp(home: Scaffold(body: Center(child: child)));

void main() {
  testWidgets('bell icon announces the unread count', (tester) async {
    final handle = tester.ensureSemantics();
    await tester
        .pumpWidget(_wrap(const SgNotificationBellIcon(unreadCount: 3)));
    expect(find.bySemanticsLabel('3 unread notifications'), findsOneWidget);
    // The bare badge number is not read on its own.
    expect(find.bySemanticsLabel('3'), findsNothing);
    handle.dispose();
  });

  testWidgets('bell icon over 99 and with nothing unread', (tester) async {
    final handle = tester.ensureSemantics();
    await tester
        .pumpWidget(_wrap(const SgNotificationBellIcon(unreadCount: 142)));
    expect(find.bySemanticsLabel('More than 99 unread notifications'),
        findsOneWidget);

    await tester
        .pumpWidget(_wrap(const SgNotificationBellIcon(unreadCount: 0)));
    expect(find.bySemanticsLabel(RegExp('unread')), findsNothing);
    handle.dispose();
  });

  testWidgets('status badge reads as words, not only colour', (tester) async {
    final handle = tester.ensureSemantics();
    await tester.pumpWidget(_wrap(const StatusBadge('Completed')));
    expect(find.bySemanticsLabel('Status: Completed'), findsOneWidget);
    handle.dispose();
  });
}
