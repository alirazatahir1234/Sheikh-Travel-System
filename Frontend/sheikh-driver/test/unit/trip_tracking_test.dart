import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/gps/services/trip_tracking.dart';

void main() {
  test('starting or accepting a trip starts tracking', () {
    expect(tripActionStartsTracking('Accept'), isTrue);
    expect(tripActionStartsTracking('Start'), isTrue);
    expect(tripActionStartsTracking('Arrived'), isFalse);
  });

  test('completing or declining a trip stops tracking', () {
    expect(tripActionEndsTracking('Complete'), isTrue);
    expect(tripActionEndsTracking('Reject'), isTrue);
    expect(tripActionEndsTracking('Onboard'), isFalse);
  });
}
