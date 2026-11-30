import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/maintenance/data/driver_issue_api.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/report_issue_models.dart';
import 'package:sheikh_go_driver/features/maintenance/presentation/report_issue_screen.dart';

class _FakeIssueApi extends DriverIssueApi {
  _FakeIssueApi() : super(Dio());
  final sent = <(String, bool, bool, bool)>[];

  @override
  Future<ReportIssueResult> report({required String text, bool vehicleStopped = false, bool passengersOnBoard = false, bool roadsideHelp = false}) async {
    sent.add((text, vehicleStopped, passengersOnBoard, roadsideHelp));
    return const ReportIssueResult(
      requestId: 12,
      requestNumber: 'MR-00012',
      plate: 'LES-4410',
      severity: 'Critical',
      adviceTitle: 'Pull over safely and switch off the engine',
      adviceEnglish: 'Pull over safely and switch off the engine. Do not open the radiator cap while it is hot.',
      adviceUrdu: 'Gaari side pe roken aur engine band karein. Radiator cap garam mein na kholein.',
      facts: ['Coolant 108 °C and high (normal 85–95 °C)'],
    );
  }
}

void main() {
  Future<_FakeIssueApi> pump(WidgetTester tester) async {
    final api = _FakeIssueApi();
    await tester.pumpWidget(ProviderScope(
      overrides: [driverIssueApiProvider.overrideWithValue(api)],
      child: const MaterialApp(home: ReportIssueScreen()),
    ));
    await tester.pump();
    return api;
  }

  testWidgets('sends the typed report with the quick answers and shows the fixed advice', (tester) async {
    final api = await pump(tester);
    await tester.enterText(find.byKey(const ValueKey('issue-text')), 'Gaari garam ho rahi hai');
    await tester.tap(find.byKey(const ValueKey('issue-stopped')));
    await tester.tap(find.byKey(const ValueKey('issue-passengers')));
    await tester.pump();
    await tester.tap(find.byKey(const ValueKey('issue-send')));
    await tester.pumpAndSettle();

    expect(api.sent.single, ('Gaari garam ho rahi hai', true, true, false));
    expect(find.byKey(const ValueKey('issue-advice')), findsOneWidget);
    expect(find.textContaining('Radiator cap garam mein na kholein'), findsOneWidget);
    expect(find.textContaining('Coolant 108'), findsOneWidget);
    expect(find.textContaining('MR-00012'), findsOneWidget);
  });

  testWidgets('an empty message is not sent, but roadside help is', (tester) async {
    final api = await pump(tester);
    await tester.tap(find.byKey(const ValueKey('issue-send')));
    await tester.pump();
    expect(api.sent, isEmpty);
    expect(find.text('Say or type what is wrong.'), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('issue-roadside')));
    await tester.pumpAndSettle();
    expect(api.sent.single.$4, isTrue);
    expect(api.sent.single.$2, isTrue, reason: 'roadside help means the vehicle is stopped');
  });
}
