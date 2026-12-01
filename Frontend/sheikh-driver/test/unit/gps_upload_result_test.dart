import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/gps/services/gps_upload_result.dart';

void main() {
  test('a batch the server stored may be deleted, refusals included', () {
    final body = {
      'success': true,
      'data': {
        'accepted': 199,
        'rejected': [
          {'index': 4, 'code': 'GPS_NO_TRIP', 'message': 'No trip'},
        ],
      },
    };
    expect(locationBatchStored(body), isTrue);
    expect(locationBatchRefusedCount(body), 1);
  });

  test('a whole-batch failure keeps the points on the phone', () {
    expect(
      locationBatchStored(
          {'success': false, 'message': 'Driver identity required.'}),
      isFalse,
    );
  });

  test('older servers answering data:true still count as stored', () {
    expect(locationBatchStored({'success': true, 'data': true}), isTrue);
    expect(locationBatchRefusedCount({'success': true, 'data': true}), 0);
  });
}
