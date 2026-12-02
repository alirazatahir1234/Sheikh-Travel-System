import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/maintenance_models.dart';
import 'package:sheikh_go_driver/features/maintenance/domain/work_order_stages.dart';

void main() {
  test('stages run in order and Closed / Cancelled are final', () {
    expect(nextWorkOrderStage('Requested'), 'Approved');
    expect(nextWorkOrderStage('InShop'), 'QaCheck');
    expect(nextWorkOrderStage('QaCheck'), 'Closed');
    expect(nextWorkOrderStage('Closed'), isNull);
    expect(nextWorkOrderStage('Cancelled'), isNull);
    expect(isWorkOrderOpen('InShop'), isTrue);
    expect(isWorkOrderOpen('Closed'), isFalse);
    expect(isWorkOrderOpen('Cancelled'), isFalse);
    expect(workOrderStageLabel('QaCheck'), 'QA check');
  });

  test('a gate refusal carries what is missing', () {
    final r = StageGateRefusal.fromEnvelope({
      'success': false,
      'message': 'To move to In shop: …',
      'errors': ['Assign a technician.', 'Add at least one check-in photo.'],
      'code': 'STAGE_GATE',
    });
    expect(r, isNotNull);
    expect(r!.missing, hasLength(2));
    expect(StageGateRefusal.fromEnvelope({'success': true, 'data': <String, dynamic>{}}), isNull);
  });

  test('only an approved request can become a work order', () {
    MaintenanceRequestItem req(String status) => MaintenanceRequestItem.fromJson({
          'id': 1,
          'requestNumber': 'MR-00001',
          'vehicleId': 2,
          'requestDate': '2026-11-30T09:00:00Z',
          'requestType': 'Corrective',
          'priority': 'High',
          'issueCategory': 'Brake',
          'description': 'Brake squeal',
          'status': status,
          'createdAt': '2026-11-30T09:00:00Z',
        });
    expect(req('Open').canConvert, isFalse);
    expect(req('PendingApproval').canConvert, isFalse);
    expect(req('Approved').canConvert, isTrue);
  });
}
