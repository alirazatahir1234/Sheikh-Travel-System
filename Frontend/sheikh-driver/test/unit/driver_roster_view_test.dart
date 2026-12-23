import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/drivers/domain/driver_models.dart';
import 'package:sheikh_go_driver/features/drivers/domain/driver_roster_view.dart';

DriverRankItem _rank(int id, int score, String rating) => DriverRankItem(
      driverId: id,
      driverName: 'Driver $id',
      score: score,
      rating: rating,
    );

void main() {
  group('Drivers screen helpers', () {
    test('ranking is keyed by driver id; unranked drivers have no entry', () {
      final byId = rankByDriverId([
        _rank(7, 67, 'Fair'),
        _rank(0, 90, 'Good'), // invalid id is skipped
      ]);
      expect(byId.keys, [7]);
      expect(byId[7]!.score, 67);
      expect(byId[8], isNull);
    });

    test('average score is rounded, null when nobody is ranked', () {
      expect(averageDriverScore(const []), isNull);
      expect(
        averageDriverScore([_rank(1, 67, 'Fair'), _rank(2, 88, 'Good')]),
        78,
      );
    });

    test('score bands match the server rating words: 75+, 60–74, below 60', () {
      expect(scoreBand(88), DriverScoreBand.good);
      expect(scoreBand(75), DriverScoreBand.good);
      expect(scoreBand(74), DriverScoreBand.fair);
      expect(scoreBand(67), DriverScoreBand.fair);
      expect(scoreBand(59), DriverScoreBand.poor);
    });
  });
}
