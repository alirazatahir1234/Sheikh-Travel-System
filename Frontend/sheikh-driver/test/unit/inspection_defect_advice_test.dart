import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/inspection/domain/inspection_defect_advice.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/report_issue_models.dart';

void main() {
  test('a defect gets fixed safety advice from the item words', () {
    expect(inspectionDefectAdvice('Brakes feel', 'Fail'), contains('Do not drive'));
    expect(inspectionDefectAdvice('Tyres & tread', 'Warning'), contains('80 km/h'));
    expect(inspectionDefectAdvice('Warning lights on dashboard', 'Fail'), contains('red warning light'));
    expect(inspectionDefectAdvice('Lights & indicators', 'Fail'), contains('after dark'));
    expect(inspectionDefectAdvice('Brakes feel', 'Pass'), isNull);
    expect(inspectionDefectAdvice('Cleanliness', 'Warning'), isNull);
    expect(inspectionDefectCount(['Pass', 'Fail', 'Warning', 'Pass']), 2);
  });

  test('a report answer is read from the API', () {
    final r = ReportIssueResult.fromJson({
      'requestId': 12,
      'requestNumber': 'MR-00012',
      'plate': 'LES-4410',
      'severity': 'Critical',
      'adviceTitle': 'Pull over safely and switch off the engine',
      'adviceEnglish': 'Pull over safely…',
      'adviceUrdu': 'Gaari side pe roken…',
      'facts': ['Coolant 108 °C and high (normal 85–95 °C)'],
      'managerNotified': true,
    });
    expect(r.isUrgent, isTrue);
    expect(r.facts, hasLength(1));
    expect(r.requestNumber, 'MR-00012');
  });
}
