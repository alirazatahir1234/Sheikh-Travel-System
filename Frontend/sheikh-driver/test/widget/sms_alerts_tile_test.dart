import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/notifications/data/sms_alerts_api.dart';
import 'package:sheikh_go_driver/features/notifications/domain/sms_alert_models.dart';
import 'package:sheikh_go_driver/features/settings/presentation/sms_alerts_tile.dart';

import '../helpers/test_fixtures.dart';

class _FakeSmsAlertsApi extends SmsAlertsApi {
  _FakeSmsAlertsApi(this.current, {this.failStatus = false, this.testResult})
      : super(Dio());

  SmsAlertStatus current;
  final bool failStatus;
  final SmsTestResult? testResult;
  final List<bool> saved = [];
  int testsSent = 0;

  @override
  Future<SmsAlertStatus> status() async {
    if (failStatus) throw Exception('403');
    return current;
  }

  @override
  Future<void> setSmsEnabled(bool enabled) async {
    saved.add(enabled);
    current = current.withUserSwitch(enabled);
  }

  @override
  Future<SmsTestResult> sendTest() async {
    testsSent++;
    return testResult ?? const SmsTestResult(sent: true, message: 'Test SMS sent');
  }
}

Future<void> _pump(
  WidgetTester tester,
  _FakeSmsAlertsApi api, {
  bool canSendTest = true,
}) async {
  await tester.pumpWidget(
    wrapWithRouter(
      child: Scaffold(body: SmsAlertsTile(canSendTest: canSendTest)),
      overrides: [smsAlertsApiProvider.overrideWithValue(api)],
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  const working = SmsAlertStatus(userSmsEnabled: true, phoneMasked: '***567');

  testWidgets('says which number alert SMS goes to, last digits only',
      (tester) async {
    await _pump(tester, _FakeSmsAlertsApi(working));

    expect(find.text('SMS alerts'), findsOneWidget);
    expect(
      find.text('Vehicle alerts are sent to the number ending 567'),
      findsOneWidget,
    );
    expect(tester.widget<SwitchListTile>(find.byType(SwitchListTile)).value,
        isTrue);
  });

  testWidgets('turning the switch off saves it and says SMS is off',
      (tester) async {
    final api = _FakeSmsAlertsApi(working);
    await _pump(tester, api);

    await tester.tap(find.byType(Switch));
    await tester.pumpAndSettle();

    expect(api.saved, [false]);
    expect(find.text('Off — you will not receive alert SMS'), findsOneWidget);
  });

  testWidgets('gives the reason when the company switch is off, and no test',
      (tester) async {
    final api = _FakeSmsAlertsApi(const SmsAlertStatus(
      userSmsEnabled: true,
      companySmsEnabled: false,
      phoneMasked: '***567',
      blockedReason: SmsBlockedReason.companyOff,
    ));
    await _pump(tester, api);

    expect(find.textContaining('switched off for your company'),
        findsOneWidget);
    final button = tester.widget<TextButton>(find.byType(TextButton));
    expect(button.onPressed, isNull,
        reason: 'a test SMS cannot go out while SMS is blocked');
  });

  testWidgets('Send test SMS calls the API once and confirms', (tester) async {
    final api = _FakeSmsAlertsApi(working);
    await _pump(tester, api);

    await tester.tap(find.text('Send test SMS'));
    await tester.pumpAndSettle();

    expect(api.testsSent, 1);
    expect(find.text('Test SMS sent'), findsOneWidget);
  });

  testWidgets('shows the server reason when the test SMS was not sent',
      (tester) async {
    final api = _FakeSmsAlertsApi(
      working,
      testResult: const SmsTestResult(
          sent: false, message: 'Only 3 test SMS an hour.'),
    );
    await _pump(tester, api);

    await tester.tap(find.text('Send test SMS'));
    await tester.pumpAndSettle();

    expect(find.text('Only 3 test SMS an hour.'), findsOneWidget);
  });

  testWidgets('hides the test button without the manage permission',
      (tester) async {
    await _pump(tester, _FakeSmsAlertsApi(working), canSendTest: false);

    expect(find.text('SMS alerts'), findsOneWidget);
    expect(find.text('Send test SMS'), findsNothing);
  });

  testWidgets('shows nothing when the status cannot be read', (tester) async {
    await _pump(tester, _FakeSmsAlertsApi(working, failStatus: true));

    expect(find.text('SMS alerts'), findsNothing);
    expect(find.byType(SwitchListTile), findsNothing);
  });

  test('an unknown reason from a newer server is kept as "other"', () {
    final status = SmsAlertStatus.fromJson(const {
      'gatewayReady': true,
      'companySmsEnabled': true,
      'userSmsEnabled': true,
      'phoneMasked': '***567',
      'blockedReason': 'something_new',
      'blockedMessage': 'A new reason.',
    });

    expect(status.blockedReason, SmsBlockedReason.other);
    expect(status.blockedByOthers, isTrue);
    expect(status.phoneEnding, '567');
    expect(smsBlockedReasonFromApi(null), isNull);
    expect(smsBlockedReasonFromApi('user_off'), SmsBlockedReason.userOff);
  });
}
