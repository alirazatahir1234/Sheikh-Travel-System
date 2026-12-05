import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/cargo_clearance/models/cargo_clearance_models.dart';

void main() {
  group('CargoClearance models', () {
    test('CargoDashboardSummary parses JSON safely', () {
      final summary = CargoDashboardSummary.fromJson({
        'totalShipments': 125,
        'pendingClearance': 32,
        'releasedCargo': 68,
        'inTransitCount': 15,
        'openFollowUpTasks': 9,
        'activeImporters': 24,
        'windowLabel': 'All time',
      });

      expect(summary.totalShipments, 125);
      expect(summary.pendingClearance, 32);
      expect(summary.releasedCargo, 68);
      expect(summary.windowLabel, 'All time');
    });

    test('CargoShipmentItem resolves referenceNumber by mode', () {
      final air = CargoShipmentItem.fromJson({
        'id': 1,
        'shipmentNo': 'SGC-2026-000001',
        'importerName': 'Al-Noor Imports',
        'transportMode': 'Air',
        'destinationCity': 'Karachi',
        'awbNumber': '176-12345678',
        'packageCount': 10,
        'status': 'InTransit',
        'currencyCode': 'PKR',
      });
      final sea = CargoShipmentItem.fromJson({
        'id': 2,
        'shipmentNo': 'SGC-2026-000002',
        'importerName': 'Al-Noor Imports',
        'transportMode': 'Sea',
        'destinationCity': 'Karachi',
        'blNumber': 'BL-998877',
        'packageCount': 4,
        'status': 'Arrived',
        'currencyCode': 'PKR',
      });

      expect(air.referenceNumber, '176-12345678');
      expect(sea.referenceNumber, 'BL-998877');
    });

    test('CargoOfflineAction round-trips JSON for Hive queue', () {
      const action = CargoOfflineAction(
        id: 'trk_1_123',
        actionType: 'tracking',
        targetId: 1,
        payload: {'newStatus': 'Arrived', 'source': 'Mobile'},
        queuedAtUtc: '2026-12-04T07:00:00Z',
        ownerUserId: 8,
        ownerTenantId: 12,
      );

      final decoded = CargoOfflineAction.fromJson(action.toJson());
      expect(decoded.id, 'trk_1_123');
      expect(decoded.actionType, 'tracking');
      expect(decoded.targetId, 1);
      expect(decoded.payload['newStatus'], 'Arrived');
      expect(decoded.ownerUserId, 8);
      expect(decoded.ownerTenantId, 12);
      expect(decoded.belongsTo(userId: 8, tenantId: 12), isTrue);
      expect(decoded.belongsTo(userId: 8, tenantId: 13), isFalse);
    });

    test('CargoOfflineAction rejects malformed or unsupported queue records',
        () {
      expect(
        () => CargoOfflineAction.fromJson({
          'id': 'op-1',
          'actionType': 'unknown',
          'targetId': 4,
          'payload': <String, dynamic>{},
          'queuedAtUtc': '2026-12-04T07:00:00Z',
        }),
        throwsFormatException,
      );
    });
  });
}
