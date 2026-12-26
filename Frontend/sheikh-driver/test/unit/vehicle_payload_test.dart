import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';

void main() {
  test('the payload of a vehicle is read, and stays empty when nobody entered it', () {
    final json = <String, dynamic>{'id': 1, 'name': 'Truck', 'registrationNumber': 'TST-1', 'status': 1};

    expect(VehicleDetail.fromJson({...json, 'payloadKg': 9000}).payloadKg, 9000);
    expect(VehicleDetail.fromJson(json).payloadKg, isNull);
  });
}
